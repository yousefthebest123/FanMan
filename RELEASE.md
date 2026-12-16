## Windows desktop preview

Download **FanMan.exe** and double-click it. Close older FanMan sessions and other fan controllers first. The app opens directly in a Windows desktop window with monitoring enabled.

## Changes in v0.2.0

- Rebuilt in C# and WPF. Removed the web server, browser dashboard and console.
- Added hardware discovery for CPU, GPU, motherboard, storage, memory and controller sensors, with independent tuning for supported fan channels.
- Added Heat with temperature graphs and session peaks, RPM sensor pairing, per-channel profiles, presets and cooldown controls.
- Added a system tray mode, polling settings, diagnostics, CSV exports and a built-in GitHub update checker. Startup checks are optional.
- Added administrator restart and changed how denied NVIDIA writes are handled. A denied initial request no longer schedules a reset of an untouched fan.

## Before applying a curve

Use **Settings > Try demo mode** to explore. Run as administrator for live control. Some board sensors require signed PawnIO. Only supported hardware is exposed, and control requests may be rejected. Verify the header and actual fan response. Never apply a fan curve to a pump.

Older JSON profiles need to be recreated. This is an unsigned experimental release. Automated tests use simulated devices. Physical cooling and recovery are unverified.
