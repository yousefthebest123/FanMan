"""FanMan local desktop server. Python 3.10+, no runtime packages."""
import argparse
import csv
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
import io
import json
import os
from pathlib import Path
import secrets
import sys
import threading
import time
import webbrowser
from control import Manager
from hardware import Nvidia, Simulator
from recovery import Guard, child

UI = Path(__file__).resolve().parent / 'ui'
ASSETS = {'/': ('index.html', 'text/html'), '/style.css': ('style.css', 'text/css'),
          '/FanMan.png': ('FanMan.png', 'image/png'),
          '/favicon.ico': ('FanMan.ico', 'image/x-icon'),
          '/app.js': ('app.js', 'text/javascript')}


def export(rows):
    buf = io.StringIO()
    w = csv.writer(buf)
    count = max((len(row['fans']) for row in rows), default=0)
    w.writerow(['unix_time', 'gpu_c', 'watts'] +
               [f'fan{i+1}_{key}' for i in range(count) for key in ('percent', 'rpm')])
    for row in rows:
        w.writerow([row['at'], row['temp'], row['power']] + [x for pair in row['fans'] for x in pair])
    return buf.getvalue()


class Handler(BaseHTTPRequestHandler):
    def log_message(self, *_):
        pass

    def respond(self, body, mime='application/json', status=200):
        data = json.dumps(body).encode() if mime == 'application/json' else body
        self.send_response(status)
        self.send_header('Content-Type', mime if mime.startswith('image/') else mime+'; charset=utf-8')
        self.send_header('Cache-Control', 'no-store')
        self.send_header('X-Content-Type-Options', 'nosniff')
        self.send_header('Content-Security-Policy', "default-src 'self'; style-src 'self' 'unsafe-inline'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'")
        self.send_header('Content-Length', str(len(data)))
        self.end_headers()
        self.wfile.write(data)

    def do_GET(self):
        if self.headers.get('Host') != self.server.host or self.path not in ASSETS:
            return self.send_error(404)
        name, mime = ASSETS[self.path]
        self.respond((UI / name).read_bytes(), mime)

    def do_POST(self):
        s = self.server
        if (self.headers.get('Host') != s.host or self.headers.get('Origin') != 'http://'+s.host
                or self.headers.get('X-FanMan') != s.token):
            return self.send_error(403)
        try:
            size = int(self.headers.get('Content-Length', 0))
            if not 0 < size < 8192:
                raise ValueError('Invalid length')
            p = json.loads(self.rfile.read(size))
            m = s.manager
            with s.lock:
                if self.path == '/state':
                    m.heartbeat = time.monotonic()
                elif self.path == '/apply':
                    m.apply(p)
                elif self.path == '/auto':
                    m.stop('Released to automatic control')
                elif self.path == '/fault' and m.d.demo:
                    m.d.fault = not m.d.fault
                    m.tick()
                elif self.path == '/csv':
                    return self.respond(export(m.history).encode(), 'text/csv')
                elif self.path == '/quit':
                    m.stop('Closing FanMan')
                    if not m.pending:
                        s.done.set()
                else:
                    return self.send_error(404)
                result = m.state()
            self.respond(result)
        except (ValueError, RuntimeError, OSError) as e:
            self.respond({'error': str(e)}, status=400)


def server(manager):
    s = ThreadingHTTPServer(('127.0.0.1', 0), Handler)
    s.host = '127.0.0.1:'+str(s.server_port)
    s.token = secrets.token_urlsafe()
    s.manager, s.lock, s.done = manager, threading.Lock(), threading.Event()
    return s


def main():
    parser = argparse.ArgumentParser(description='FanMan GPU fan controller')
    parser.add_argument('--demo', action='store_true')
    parser.add_argument('--gpu', type=int, default=0)
    parser.add_argument('--no-browser', action='store_true')
    args = parser.parse_args()
    packaged = getattr(sys, 'frozen', False) and os.name == 'nt'
    if packaged:
        import ctypes
        dialog = ctypes.windll.user32.MessageBoxW
        if len(sys.argv) == 1:
            choice = dialog(None, 'Open live NVIDIA monitoring?\n\n'
                            'Yes    Monitor your GPU (fan control starts off)\n'
                            'No      Try the simulator without touching hardware\n'
                            'Cancel    Exit', 'FanMan v0.1.3', 0x23)
            if choice not in (6, 7):
                return 0
            args.demo = choice == 7
    if not args.demo:
        try:
            d = Nvidia(args.gpu)
        except (AttributeError, OSError, ValueError) as e:
            if packaged:
                dialog(None, f'Cannot open GPU. {e}\nLaunch again and choose No for demo mode.', 'FanMan', 0x30)
            print(f'Cannot open GPU. {e}\nUse --demo for simulation.')
            return 1
        import ctypes
        kernel = ctypes.WinDLL('kernel32', use_last_error=True)
        kernel.CreateMutexW.restype = ctypes.c_void_p
        handle = kernel.CreateMutexW(None, False, 'Local\\FanMan-'+d.uuid)
        if not handle or ctypes.get_last_error() == 183:
            if packaged:
                dialog(None, 'Close any other FanMan session for this GPU.', 'FanMan', 0x30)
            print('Unable to lock GPU. Close any other FanMan session.')
            return 1
        m = Manager(d, Guard(d, args.gpu))
    else:
        m = Manager(Simulator())
    with server(m) as s:
        m.tick()
        url = f'http://{s.host}/#{s.token}'
        print('Keep this console open. Press Ctrl+C to quit. Private session link:', url, flush=True)
        threading.Thread(target=s.serve_forever, daemon=True).start()
        try:
            if not args.no_browser:
                webbrowser.open(url)
            while not s.done.wait(1):
                with s.lock:
                    m.tick()
        finally:
            s.shutdown()
            with s.lock:
                m.stop('Exiting')
                if m.pending:
                    print(m.problem, file=sys.stderr)
                    return 2


if __name__ == '__main__':
    if sys.argv[1:2] == ['--watch']:
        child(*sys.argv[2:])
    else:
        sys.exit(main())
