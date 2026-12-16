<img src="ui/FanMan.png" width="92" height="92" alt="">

# FanMan

FanMan (FanManager) is an open-source GPU fan controller for Windows with a local browser dashboard.

**[Download FanMan.exe for Windows x64](https://github.com/yousefthebest123/FanMan/releases/download/v0.1.3/FanMan.exe)** · [Release notes and source code](https://github.com/yousefthebest123/FanMan/releases/tag/v0.1.3) · GPLv3

## Getting started

1. Download **FanMan.exe** and double-click it. The single file includes Python and the dashboard. No installer, commands or separate files are needed.
2. Choose **No** to try the simulator first. Choose **Yes** for live monitoring on a supported NVIDIA GPU. The dashboard opens in your default browser. Keep the console window open and its private session link to yourself.
3. In **Curve studio**, choose Quiet, Balanced or Performance. Drag points, edit percentages, set the cooldown and add individual boosts. Save profiles as JSON and import them later. Profiles never activate at startup.
4. Before enabling control, close other fan utilities and check fan operation. Apply the curve and confirm. Watch temperatures and visually verify fan response. Use **Restore automatic** to release an active curve and **Quit** to close the server.

**Experimental preview.** The executable is unsigned. Physical fan control and recovery need verification on supported hardware. Do not run unattended or use as your only thermal protection.

## What works

- Temperature, board power, per-fan percentage and driver-reported RPM where available. N/A means unavailable. RPM is not independently measured. A difference of 800 RPM for five consecutive samples triggers an advisory. Different fan sizes, boosts and driver errors can also explain differences.
- Rolling 1, 3 and 5 minute temperature, percentage and RPM charts, recent events and CSV export of up to 1,800 samples. Demo starts with three minutes of generated readings.
- Six-point interpolation with immediate increases, delayed decreases of up to three percentage points per tick and additive per-fan boosts. The stored curve is a request. Actual targets respect the driver minimum, a 35% floor and a rising minimum of 2 × temperature in °C minus 60, capped at 100%.
- Only NVIDIA GPUs whose installed [NVML driver](https://docs.nvidia.com/deploy/nvml-api/) exposes compatible fan APIs can use live control. Even if the controls appear, the driver can reject writes. Missing limits, unsupported max speed or missing control entry points result in monitoring only. No motherboard, CPU, pump, AMD or Intel fan control in this build.

## Recovery and limits

FanMan requests driver defaults on release, shutdown, missing fan percentage, invalid GPU core temperature, 85°C or higher, five zero-RPM samples during control, write errors, or loss of UI polling for over eight seconds. Background tab throttling can trigger this. A separate watchdog checks the GPU identity and attempts to reset fans if the controller exits or stops sending pulses for ten seconds. Failed resets are retried. Sleep, driver hangs, process termination and hardware faults can defeat recovery. Only GPU core temperature drives the curve. Memory and hotspot temperatures are not monitored.

If the dashboard disconnects, check the console. If the driver fails to restore automatic operation, stop heavy workloads, restart the computer and verify cooling before continuing. Never assume an RPM reading proves a fan is spinning.

## Development

From source, use Python 3.10+ and run `python fanman.py --demo` for simulation or `python fanman.py --gpu 0` for Windows monitoring (zero-based NVML index). Run `python -m unittest -v` for hardware-free tests. For the browser smoke test install Playwright, run `python -m playwright install chromium`, then `python browser_test.py`. To build a standalone Windows executable with PyInstaller installed:

```powershell
python -m PyInstaller --clean --noconfirm --onefile --name FanMan --icon ui/FanMan.ico --add-data "ui:ui" fanman.py
dist\FanMan.exe --demo
```

Report issues with the GPU model, driver version, error text and steps to reproduce. Omit session URLs and GPU UUIDs.

See [LICENSE](LICENSE) for the GNU General Public License version 3.
