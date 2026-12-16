"""Small NVML binding. Never load a DLL from the working directory."""
import ctypes as c
import os
from pathlib import Path
from math import sin
from time import monotonic

U = c.c_uint


class Speed(c.Structure):
    _fields_ = [('version', U), ('fan', U), ('speed', U)]


class Nvidia:
    demo = False

    def __init__(self, index=0):
        if os.name != 'nt':
            raise OSError('Live mode requires Windows')
        root = Path(os.environ['SystemRoot'])
        legacy = Path(os.environ['ProgramFiles']) / 'NVIDIA Corporation/NVSMI/nvml.dll'
        dll = root / 'System32/nvml.dll'
        self.lib = c.CDLL(str(dll if dll.exists() else legacy))
        self.call('Init_v2')
        self.gpu = c.c_void_p()
        self.call('DeviceGetHandleByIndex_v2', U(index), c.byref(self.gpu))
        self.name = self.string('Name', 96)
        self.uuid = self.string('UUID', 96)
        self.count = self.read('NumFans') or 0
        if self.count > 16:
            raise ValueError('Invalid fan count')
        lo, hi = U(), U()
        self.limits = None
        try:
            self.call('DeviceGetMinMaxFanSpeed', self.gpu, c.byref(lo), c.byref(hi))
            getattr(self.lib, 'nvmlDeviceSetDefaultFanSpeed_v2')
            getattr(self.lib, 'nvmlDeviceSetFanSpeed_v2')
            if self.count and 0 <= lo.value < hi.value == 100:
                self.limits = [max(35, lo.value), 100]
        except (AttributeError, OSError):
            pass

    def call(self, suffix, *args):
        code = getattr(self.lib, 'nvml' + suffix)(*args)
        if code:
            error = self.lib.nvmlErrorString
            error.restype = c.c_char_p
            raise OSError(f'{suffix} ({code}) {error(code).decode(errors="replace")}')

    def string(self, key, length):
        buf = c.create_string_buffer(length)
        self.call('DeviceGet' + key, self.gpu, buf, U(length))
        return buf.value.decode(errors='replace')

    def read(self, key, *args):
        value = U()
        try:
            self.call('DeviceGet' + key, self.gpu, *args, c.byref(value))
            return value.value
        except (OSError, AttributeError):
            return None

    def sample(self):
        fans = []
        for i in range(self.count):
            info = Speed((1 << 24) | c.sizeof(Speed), i, 0)
            try:
                self.call('DeviceGetFanSpeedRPM', self.gpu, c.byref(info))
                rpm = info.speed
            except (OSError, AttributeError):
                rpm = None
            fans.append([self.read('FanSpeed_v2', U(i)), rpm])
        power = self.read('PowerUsage')
        return dict(temp=self.read('Temperature', U(0)), fans=fans,
                    power=None if power is None else round(power / 1000))

    def write(self, i, speed):
        self.call('DeviceSetFanSpeed_v2', self.gpu, U(i), U(speed))

    def reset(self, i):
        self.call('DeviceSetDefaultFanSpeed_v2', self.gpu, U(i))


class Simulator:
    name = 'GeForce RTX 3080'
    count = 2
    demo = True
    limits = [35, 100]

    def __init__(self):
        self.targets = [None, None]
        self.fault = False
        self.start = monotonic()

    def sample(self, offset=0):
        t = (monotonic() - self.start + offset) / 11
        temp = round(55 + 11*sin(t) + 3*sin(t*3.4))
        duty = [v or temp-6 for v in self.targets]
        fans = [[v, round(v*(32+i)+23*sin(t*6+i))] for i, v in enumerate(duty)]
        if self.fault:
            fans[1][1] = 4550
        return dict(temp=temp, power=round(165 + 83*sin(t) + 15*sin(t*4)), fans=fans)

    def write(self, i, speed):
        self.targets[i] = speed

    def reset(self, i):
        self.targets[i] = None
