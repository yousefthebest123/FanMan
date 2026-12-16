<img src="FanMan.png" alt="" width="84">

# FanMan

A native Windows x64 fan controller and temperature monitor. The single executable includes the desktop runtime. It uses WPF and a separate hardware process. No browser, localhost server, Python installation or console is needed.

**[Download FanMan.exe](https://github.com/yousefthebest123/FanMan/releases/latest/download/FanMan.exe)** · [Releases and source](https://github.com/yousefthebest123/FanMan/releases) · [GPLv3](LICENSE)

## First launch

1. Quit old FanMan sessions and any other fan controller. Start FanMan.exe. It begins in monitoring mode. In Settings you can try the simulator without controlling hardware.
2. Open **Heat** to see temperatures and peaks. Open **Fans** to compare control channels and RPM sensors. The list depends on the hardware and drivers. Headers can exist without a connected fan.
3. For live control, choose **Run as admin**. This restarts FanMan and prompts for Windows approval. Some motherboard and CPU sensors require the official signed [PawnIO driver](https://pawnio.eu/). FanMan does not install drivers. After a driver change choose **Rescan hardware**.
4. Select a control in **Fans**, verify which physical fan it drives and choose its temperature source in **Curves**. Pair its RPM sensor if known. Check the selected channel carefully. Never use an unknown header or a pump as a fan. Apply one channel at a time and verify the actual response.
5. **Restore all** requests automatic control for channels this session changed. Use it before closing the app. Closing also requests restoration. **Minimize to tray** keeps the process running. Double-click the tray icon to reopen.

## Inside the app

| Page | What you can do |
| --- | --- |
| Overview | See CPU and GPU temperature history and live RPM. |
| Fans | Inspect reported speeds and tune supported channels independently. |
| Heat | Select a sensor for its three-minute graph. View and clear session peaks. |
| Curves | Drag six points, enter exact speeds, use presets, set cooldown and pair stall monitoring. Save or load a JSON profile for a channel. |
| Activity | View control events, utilization and power. Export up to 1,800 polling samples or copy a diagnostic summary. Review device names before sharing. |
| Settings | Check GitHub Releases, enable optional checks on startup, rescan devices, try simulation or select a polling interval. |

Update checks send a request to GitHub for the latest public release. No hardware readings are included. Downloads require opening the release page. Saved profiles are never applied automatically. Recreate profiles from the old web version in the new editor.

## Hardware coverage

- NVIDIA cards use the installed NVML driver for per-fan requests when the necessary functions and limits are available. Error 4 means access was denied. Administrator rights do not guarantee driver support.
- LibreHardwareMonitor scans CPU, GPU, board, memory, storage and controller hardware. Supported board and GPU control channels can expose speed requests. Other channels provide telemetry only. Fans connected to a splitter may share a single control and report a single RPM.
- Identified pump channels are monitoring only. A generically named header could still be connected to a pump. Always check the board wiring. Sensor names, control names and tachometers are not guaranteed to correspond.
- An active target is a request, not confirmation of physical RPM. Check the fan itself. Hardware APIs may ignore writes or report incorrect values.

## Experimental software

This unsigned build is tested with simulated devices. Physical hardware behavior, calibration and recovery remain unverified. Do not leave manual control unattended. Never disable Windows security to gain sensor access.

Speed requests increase immediately and decrease gradually after the configured delay. The thermal floor rises to 100% at 80°C. At 85°C on a driving temperature, FanMan requests firmware control. A lost paired tachometer or five zero readings also ends the curve. The worker requests release after lost contact with the window. Blocked drivers, power loss or forced termination can defeat recovery. If cooling is uncertain, stop heavy workloads and verify automatic operation before continuing.

## Build

Use the .NET 10 SDK on Windows and run `dotnet publish FanMan.csproj -c Release -r win-x64 -o dist`. Run `dist\FanMan.exe --demo` for simulation. The `--self-test` switch runs policy tests and the packaged WPF smoke test without touching physical controls.

FanMan uses [LibreHardwareMonitorLib 0.9.6](https://www.nuget.org/packages/LibreHardwareMonitorLib/0.9.6) under MPL 2.0. [Library source and notices](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/tree/v0.9.6) · [MPL 2.0](https://www.mozilla.org/MPL/2.0/) · [.NET runtime notices](https://github.com/dotnet/runtime/blob/main/THIRD-PARTY-NOTICES.TXT).
