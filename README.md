# FanMan

FanMan (short for FanManager) is an open-source Windows GPU fan controller with a local browser dashboard. **0.1.0 experimental preview** · GPLv3 · Python 3.10+

Try the simulator first. Physical fan control and crash recovery still need testing on supported Windows hardware. Do not run unattended or use this as your only thermal protection.

## Start in two clicks

1. [Download the source ZIP](https://github.com/yousefthebest123/FanMan/archive/refs/heads/main.zip) and extract it. Install [64-bit Python](https://www.python.org/downloads/windows/) with the Python launcher or add Python to PATH. No additional Python packages are required to run FanMan.
2. Open **Demo.cmd** to explore simulated telemetry without accessing any GPU. Select **Simulate RPM gap** and wait five samples to see a mismatch warning.
3. Open **FanMan.cmd** for live monitoring on Windows. Keep the console open. The dashboard uses a random loopback port. Keep the private session URL to yourself.
4. In **Curve studio**, choose Quiet, Balanced or Performance. Drag points, edit percentages, set the cooldown and add individual boosts. Save profiles as JSON and import them later. Profiles never activate at startup.
5. Before enabling control, close other fan utilities and check fan operation. Apply the curve and confirm. Watch temperatures and visually verify fan response. Use **Restore automatic** to release an active curve and **Quit** to close the server.

For additional GPUs run `py -3 fanman.py --gpu 1` (zero-based NVML index). On Linux or macOS use `python3 fanman.py --demo` for simulation only. Add `--no-browser` to print the local URL without opening it.

## What works

- Temperature, board power, per-fan percentage and driver-reported RPM where available. A dash means unavailable. RPM is not independently measured. A difference of 800 RPM for five consecutive samples triggers an advisory. Different fan sizes, boosts and driver errors can also explain differences.
- Rolling 1, 3 and 5 minute temperature, percentage and RPM charts, recent events and CSV export of up to 1,800 samples. Demo starts with three minutes of generated readings.
- Six-point interpolation with immediate increases, delayed decreases of up to three percentage points per tick and additive per-fan boosts. The stored curve is a request. Actual targets respect the driver minimum, a 35% floor and a rising minimum of 2 × temperature in °C minus 60, capped at 100%.
- Only NVIDIA GPUs whose installed [NVML driver](https://docs.nvidia.com/deploy/nvml-api/) exposes compatible fan APIs can use live control. Even if the controls appear, the driver can reject writes. Missing limits, unsupported max speed or missing control entry points result in monitoring only. No motherboard, CPU, pump, AMD or Intel fan control in this build.

## Recovery and limits

FanMan requests driver defaults on release, shutdown, missing fan percentage, invalid GPU core temperature, 85°C or higher, five zero-RPM samples during control, write errors, or loss of UI polling for over eight seconds. Background tab throttling can trigger this. A separate watchdog checks the GPU identity and attempts to reset fans if the controller exits or stops sending pulses for ten seconds. Failed resets are retried. Sleep, driver hangs, process termination and hardware faults can defeat recovery. Only GPU core temperature drives the curve. Memory and hotspot temperatures are not monitored.

If the dashboard disconnects, check the console. If the driver fails to restore automatic operation, stop heavy workloads, restart the computer and verify cooling before continuing. Never assume an RPM reading proves a fan is spinning.

## Development

Run `python -m unittest -v` for hardware-free tests. For the browser smoke test install Playwright, run `python -m playwright install chromium`, then `python browser_test.py`. To build a portable Windows folder with PyInstaller installed:

```powershell
python -m PyInstaller --clean --noconfirm --onedir --name FanMan --add-data "ui:ui" fanman.py
dist\FanMan\FanMan.exe --demo
```

Keep the entire output folder together. Builds are unsigned. Report issues with the GPU model, driver version, error text and steps to reproduce. Omit session URLs and GPU UUIDs.

See [LICENSE](LICENSE) for the GNU General Public License version 3.
