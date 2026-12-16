"""Run the lone executable outside the project and exercise its embedded dashboard."""
import json
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import struct
import pefile
from urllib.request import Request, urlopen

# Compare every RT_ICON resource in the built executable with its ICO frame.
ico = Path('ui/FanMan.ico').read_bytes()
count = struct.unpack_from('<H', ico, 4)[0]
assert count == 10
frames = []
for i in range(count):
    length, start = struct.unpack_from('<II', ico, 6 + 16*i + 8)
    frames.append(ico[start:start+length])
with pefile.PE('dist/FanMan.exe') as pe:
    icons = next(item for item in pe.DIRECTORY_ENTRY_RESOURCE.entries if item.id == 3)
    resources = [entry.directory.entries[0].data.struct for entry in icons.directory.entries]
    assert sorted(pe.get_data(r.OffsetToData, r.Size) for r in resources) == sorted(frames)

with tempfile.TemporaryDirectory() as folder:
    exe = shutil.copy('dist/FanMan.exe', folder)
    env = {k: v for k, v in os.environ.items() if not k.upper().startswith('PYTHON')}
    env['PATH'] = str(Path(os.environ['SYSTEMROOT']) / 'System32')
    p = subprocess.Popen([exe, '--demo', '--no-browser'], cwd=folder, env=env,
                         stdout=subprocess.PIPE, text=True)
    try:
        url = p.stdout.readline().strip().split()[-1]
        origin, token = url.split('/#')
        assert origin.startswith('http://127.0.0.1:')
        for path in ('/', '/style.css', '/app.js'):
            assert urlopen(origin + path, timeout=5).read()
        assert urlopen(origin + '/favicon.ico', timeout=5).read() == ico
        assert urlopen(origin + '/FanMan.png', timeout=5).read() == Path('ui/FanMan.png').read_bytes()
        def post(route, body=None):
            request = Request(origin + route, json.dumps(body or {}).encode(),
                              {'Origin': origin, 'X-FanMan': token})
            return json.load(urlopen(request, timeout=5))
        assert post('/state')['demo']
        assert post('/apply', dict(curve=[40,45,55,68,82,100], delay=4, offsets=[0,5]))['outputs']
        assert not post('/auto')['profile']
        assert not post('/quit')['pending']
        assert p.wait(timeout=20) == 0
    finally:
        if p.poll() is None:
            p.kill()
            p.wait()
