import json
import queue
import threading
import unittest
from urllib.request import Request, urlopen
from urllib.error import HTTPError

from control import Manager, DEFAULT, target, validate
from fanman import server
from hardware import Simulator
from recovery import watch

PROFILE = dict(DEFAULT, offsets=[0, 5])


class Device(Simulator):
    temp = 50
    stalled = False

    def sample(self, offset=0):
        s = super().sample(offset)
        s['temp'] = self.temp
        if self.stalled:
            s['fans'][0][1] = 0
        return s


class ControlTests(unittest.TestCase):
    def setUp(self):
        self.d = Device()
        self.m = Manager(self.d)

    def test_monitor(self):
        self.m.tick()
        self.assertEqual(self.d.targets, [None, None])

    def test_curve_and_floor(self):
        self.assertEqual(target(DEFAULT['curve'], 45), 50)
        self.assertEqual(target([35]*5+[100], 73), 86)
        self.assertEqual(target(DEFAULT['curve'], 83), 100)

    def test_invalid_profiles(self):
        for change in [dict(delay=True), dict(offsets=[1]), dict(offsets=[-1, 2]),
                       dict(curve=[40, 50, 35, 60, 70, 100]), dict(curve=[55]*6)]:
            with self.assertRaises(ValueError):
                validate(dict(PROFILE, **change), 2)

    def test_response(self):
        self.m.apply(PROFILE)
        self.assertEqual(self.d.targets, [55, 60])
        self.d.temp = 80
        self.m.tick()
        self.assertEqual(self.d.targets, [100, 100])
        self.d.temp = 45
        self.m.tick()
        self.assertEqual(self.d.targets, [100, 100])
        self.m.down -= 5
        self.m.tick()
        self.assertEqual(self.d.targets, [97, 100])

    def test_thermal_release(self):
        for t in (None, 0, 85, 99):
            self.d.temp = 45
            self.m.apply(PROFILE)
            self.d.temp = t
            self.m.tick()
            self.assertEqual(self.d.targets, [None, None])

    def test_timeout(self):
        self.m.apply(PROFILE)
        self.m.heartbeat -= 10
        self.m.tick()
        self.assertEqual(self.d.targets, [None, None])

    def test_partial_failure(self):
        def write(i, v):
            if i == 1:
                raise OSError('denied')
            self.d.targets[i] = v
        self.d.write = write
        with self.assertRaisesRegex(ValueError, 'denied'):
            self.m.apply(PROFILE)
        self.assertEqual(self.d.targets, [None, None])

    def test_retry_failed_reset(self):
        self.m.apply(PROFILE)
        reset = self.d.reset
        def fail(i):
            if i == 0:
                raise OSError('busy')
            reset(i)
        self.d.reset = fail
        self.m.stop('quit')
        self.assertEqual(self.m.pending, {0})
        self.assertIsNone(self.d.targets[1])
        self.d.reset = reset
        self.m.tick()
        self.assertFalse(self.m.pending)

    def test_alert_and_stall(self):
        self.d.fault = True
        for _ in range(5):
            self.m.tick()
        self.assertTrue(self.m.alert)
        self.d.fault = False
        self.m.apply(PROFILE)
        self.assertFalse(self.m.alert)
        self.d.stalled = True
        for _ in range(5):
            self.m.tick()
        self.assertIsNone(self.m.profile)

    def test_guard(self):
        for commands, expected in [(['arm', ''], None), (['arm'], None), (['arm', 'off', ''], 60)]:
            self.d.write(0, 60)
            inbox = queue.Queue()
            for cmd in commands:
                inbox.put(cmd)
            watch(self.d, inbox, lambda s: None, timeout=.01)
            self.assertEqual(self.d.targets[0], expected)

    def test_server(self):
        with server(self.m) as s:
            threading.Thread(target=s.serve_forever, daemon=True).start()
            url = 'http://' + s.host
            def post(action, token=s.token, origin=url):
                req = Request(url+'/'+action, json.dumps(PROFILE).encode(),
                              {'X-FanMan': token, 'Origin': origin})
                return urlopen(req, timeout=2).read()
            try:
                for path in ['/', '/app.js', '/style.css']:
                    self.assertTrue(urlopen(url+path, timeout=2).read())
                for kw in [dict(token='bad'), dict(origin='https://example.org')]:
                    with self.assertRaises(HTTPError) as err:
                        post('apply', **kw)
                    self.assertEqual(err.exception.code, 403)
                self.assertTrue(json.loads(post('apply'))['outputs'])
                self.assertIn(b'fan2_rpm', post('csv'))
                self.assertFalse(json.loads(post('auto'))['profile'])
            finally:
                s.shutdown()
