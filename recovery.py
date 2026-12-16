"""A separate process tries to release all fans on EOF or missed pulses."""
import queue
import subprocess
import sys
import threading
import time
from hardware import Nvidia


def watch(device, inbox, reply, timeout=10):
    armed = False
    while True:
        try:
            message = inbox.get(timeout=timeout if armed else None)
        except queue.Empty:
            message = ''
        if message not in ('arm', 'off'):
            break
        armed = message == 'arm'
        try:
            reply('ok')
        except OSError:
            break
    if armed:
        for attempt in range(3):
            failed = False
            for i in range(device.count):
                try:
                    device.reset(i)
                except Exception:
                    failed = True
            if not failed:
                break
            time.sleep(1)


class Guard:
    def __init__(self, device, index):
        self.device, self.index = device, index
        self.child = None

    def pulse(self):
        if self.child is None:
            args = [sys.executable]
            if not getattr(sys, 'frozen', False):
                args.append(sys.argv[0])
            args.extend(['--watch', str(self.index), self.device.uuid, str(self.device.count)])
            self.child = subprocess.Popen(args, stdin=subprocess.PIPE, stdout=subprocess.PIPE,
                                          text=True, creationflags=subprocess.CREATE_NO_WINDOW)
        self.send('arm')

    def send(self, message):
        p = self.child
        if p.poll() is not None:
            raise RuntimeError('Recovery process exited')
        print(message, file=p.stdin, flush=True)
        if p.stdout.readline().strip() != 'ok':
            raise RuntimeError('Recovery process unavailable')

    def disarm(self):
        if self.child:
            try:
                self.send('off')
            except (OSError, RuntimeError):
                pass
            finally:
                self.child.stdin.close()
                self.child = None


def child(index, uuid, count):
    d = Nvidia(int(index))
    if d.uuid != uuid or d.count != int(count):
        raise RuntimeError('GPU identity changed')
    inbox = queue.Queue()

    def read():
        for line in sys.stdin:
            inbox.put(line.strip())
        inbox.put('')

    threading.Thread(target=read, daemon=True).start()
    watch(d, inbox, lambda s: print(s, flush=True))
