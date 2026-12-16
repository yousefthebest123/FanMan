## Windows x64

Download **FanMan.exe** under Assets and double-click it. Everything is included. Choose **Yes** for live NVIDIA monitoring or **No** to try the simulator. Keep the console window open while using the dashboard. Select **Quit** in the dashboard to exit.

## Changes in v0.1.3

- Replaced the default Windows executable icon with the new FanMan logo at ten sizes from 16 to 256 pixels.
- Added matching artwork to the dashboard, browser tab and project README.
- Added a build check that compares the Windows icon resources against the original artwork.

## Included from v0.1.2

- Simplified the release title.
- Missing sensor readings now display **N/A**.
- Added a formatting check to the Windows build.

## Included from v0.1.1

- Bundled Python, the dashboard and the recovery helper into one portable executable.
- Added a Windows startup prompt for live monitoring and demo mode. Fan control stays off until you apply and confirm a curve.
- Added Windows error dialogs for unavailable GPUs and conflicting FanMan sessions.

## Included from v0.1.0

- GPU temperature, board power, fan percentage and RPM charts, mismatch alerts and CSV export.
- Six-point curve editor with Quiet, Balanced and Performance presets, per-fan boosts, delayed slowdowns and JSON profiles.
- Recovery watchdog and automatic reset attempts on lost contact, sensor errors and high temperature.

**Experimental and unsigned.** Live control requires compatible NVIDIA drivers and hardware. CPU and motherboard fans are unsupported. The simulator is tested in CI. Physical fan response and crash recovery still need hardware verification. Monitor temperatures and avoid running other fan utilities at the same time.

Developers can download **Source code (zip)** below.
