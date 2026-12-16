"""Single owner of the fan policy. All calls serialized by the server."""
from collections import deque
from time import monotonic, strftime, time

DEFAULT = dict(curve=[40, 45, 55, 68, 82, 100], delay=4, offsets=[])
TEMPS = [30, 40, 50, 60, 70, 80]


def validate(p, count):
    def numbers(a, length, low, high):
        return (type(a) is list and len(a) == length and
                all(type(i) is int and low <= i <= high for i in a))
    if not isinstance(p, dict) or not numbers(p.get('curve'), 6, 35, 100):
        raise ValueError('Expected six integer speeds from 35 to 100')
    if sorted(p['curve']) != p['curve'] or p['curve'][-1] != 100:
        raise ValueError('Curve must increase to 100%')
    if not numbers(p.get('offsets'), count, 0, 20) or not numbers([p.get('delay')], 1, 0, 30):
        raise ValueError('Invalid boost or cooldown')
    return {k: p[k] for k in DEFAULT}


def target(curve, temp):
    if temp >= 80:
        return 100
    i, x = divmod(max(0, temp - 30), 10)
    return max(round(curve[i] + (curve[i+1]-curve[i])*x/10), min(100, 2*temp-60), 35)


class Manager:
    def __init__(self, device, guard=None):
        self.d = device
        self.guard = guard
        self.profile = None
        self.pending = set()
        self.events = deque(maxlen=100)
        self.history = deque(maxlen=1800)
        self.alert = ''
        self.problem = ''
        self.gap = self.stall = 0
        self.last = self.heartbeat = monotonic()
        self.outputs = []
        if device.demo:
            for i in range(-180, 0):
                self.history.append(dict(device.sample(i), at=int(time())+i))
        self.log('Simulation started' if device.demo else 'Monitoring started')

    def log(self, message):
        self.events.appendleft([strftime('%H:%M:%S'), message])

    def stop(self, reason):
        self.profile = None
        self.outputs = []
        for i in sorted(self.pending):
            try:
                self.d.reset(i)
                self.pending.remove(i)
            except Exception as e:
                self.problem = f'Automatic reset failed on fan {i+1}. {e}. Restart the PC if this persists.'
        if self.pending:
            if not self.events or self.events[0][1] != self.problem:
                self.log(self.problem)
        else:
            if self.guard:
                self.guard.disarm()
            self.log(reason)
            self.problem = ''

    def apply(self, p):
        p = validate(p, self.d.count)
        if self.pending and not self.profile:
            raise ValueError('Automatic reset still pending')
        if not self.d.limits:
            raise ValueError('Driver control unavailable')
        if self.profile:
            self.stop('Previous curve released')
            if self.pending:
                raise ValueError(self.problem)
        self.heartbeat = monotonic()
        self.down = None
        self.profile = p
        self.log('Curve requested')
        self.tick()
        if not self.profile:
            raise ValueError(self.problem or self.events[0][1])

    def tick(self):
        now = monotonic()
        elapsed, self.last = now-self.last, now
        if self.pending and not self.profile:
            self.stop('Automatic reset succeeded')
        try:
            if self.profile and (now-self.heartbeat > 8 or elapsed > 6):
                self.stop('Control timeout. Returned to automatic.')
            s = self.d.sample()
            s['at'] = int(time())
            self.history.append(s)
            rpm = [r for _, r in s['fans'] if r is not None]
            diff = max(rpm)-min(rpm) if rpm else 0
            self.gap = self.gap+1 if diff >= 800 else 0
            self.stall = self.stall+1 if self.profile and 0 in rpm else 0
            alert = f'Fan speeds differ by {diff} RPM' if self.gap >= 5 else ''
            if alert and not self.alert:
                self.log(alert)
            self.alert = alert
            if not self.profile:
                return
            t = s['temp']
            if type(t) is not int or not 1 <= t < 85 or self.stall >= 5:
                raise ValueError('Temperature invalid, ≥85°C or possible stalled fan')
            if len(s['fans']) != self.d.count or any(v is None for v, _ in s['fans']):
                raise ValueError('Fan percentage unavailable')
            p = self.profile
            wanted = max(self.d.limits[0], target(p['curve'], t))
            if self.outputs and wanted < self.base:
                if self.down is None:
                    self.down = now
                if now-self.down < p['delay']:
                    wanted = self.base
                else:
                    wanted = max(wanted, self.base-3)
            else:
                self.down = None
            self.base = wanted
            speeds = [min(100, wanted+b) for b in p['offsets']]
            if self.guard:
                self.guard.pulse()
            for i, v in enumerate(speeds):
                if not self.outputs or self.outputs[i] != v:
                    self.pending.add(i)
                    self.d.write(i, v)
            self.outputs = speeds
        except Exception as e:
            self.stop(f'Control stopped. {e}')
            if not self.pending:
                self.problem = str(e)

    def state(self):
        return dict(name=self.d.name, demo=self.d.demo, limits=self.d.limits,
                    current=self.history[-1] if self.history else None,
                    profile=self.profile, outputs=self.outputs, alert=self.alert,
                    problem=self.problem, pending=bool(self.pending and not self.profile),
                    events=list(self.events), history=list(self.history)[-300:])
