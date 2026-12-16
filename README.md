<img src="FanMan.png" alt="" width="84">

# FanMan

A native Windows x64 fan controller and temperature monitor. The single executable includes the desktop runtime. It uses WPF and a separate hardware process. No browser, localhost server, Python installation or console is needed.

**[Download FanMan.exe](https://github.com/yousefthebest123/FanMan/releases/latest/download/FanMan.exe)** · [Releases and source](https://github.com/yousefthebest123/FanMan/releases) · [GPLv3](LICENSE)

![Fan Lab comparison of two simulated GPU fans](docs/fan-lab.png)

## First launch

1. Quit old FanMan sessions and any other fan controller. Start FanMan.exe. It begins in monitoring mode. In Settings you can try the simulator without controlling hardware.
2. Open **Heat** to see temperatures and peaks. Open **Fans** to compare control channels and RPM sensors. The list depends on the hardware and drivers. Headers can exist without a connected fan.
3. For live control, choose **Run as admin**. This restarts FanMan and prompts for Windows approval. Some motherboard and CPU sensors require the official signed [PawnIO driver](https://pawnio.eu/). FanMan does not install drivers. After a driver change choose **Rescan hardware**.
4. Select a control in **Fans**, verify which physical fan it drives and choose its temperature source in **Curves**. Pair its RPM sensor if known. Check the selected channel carefully. Never use an unknown header or a pump as a fan. Test channels individually before grouping them.
5. **Restore all** requests automatic control for channels this session changed. Use it before closing the app. Closing also requests restoration. **Minimize to tray** keeps the process running. Double-click the tray icon to reopen.

## Set a fan percentage

1. In **Fans**, click **Fixed %** on a supported channel. Type a whole percentage, move the slider or click a quick preset.
2. Check the temperature sources and optional RPM pairing. Press **Apply to channel**. Editing alone never changes the fan.
3. Compare the fixed request, active target and reported percentage. The driver controls the actual RPM. Use **Restore channel** or **Ctrl+R** to release control.

The editor accepts 35 to 100%. Channel minimums, temperature limits, cooldown and hysteresis can keep the active target above your request. For example, with a 65% request the thermal minimum raises the target to 80% at 70°C. FanMan does not support forcing a fan to stop.

## Build a custom curve

Click **Curve** in Fans. Enter temperatures in the °C row and duty percentages in the % row, or drag points horizontally and vertically. Double-click the plot to add a point, or use **+ Point** to split the largest gap. Select a dot or its box and choose **Remove selected** to delete it. Use 2 to 12 points with strictly increasing whole-degree temperatures and nondecreasing speeds. Below the first point the first speed applies. The last point stays at 80°C and 100%. The amber line shows minimums that raise your draft. The actual target can also be affected by guard sensors and cooldown.

Both modes support profile staging, JSON export and replay. A fixed request keeps temperature protection enabled. Existing six-point curves use their original temperatures.

## Find a mismatched fan

1. Go to **Fan Lab** and select two RPM sensors. Pick a time window and hover over the graph to inspect individual samples. Freeze it while the controller continues to monitor. Export the data for comparison.
2. To try a repeatable fault, open **Settings > Try demo mode**. On **Fan Lab**, select the two GPU fans and click **Simulate RPM gap**. One reading jumps to 4,550 RPM. Toggle again to clear the fault. Different RPM readings can reflect different fans, controllers or reporting errors.
3. To identify a real fan, first verify that its control drives a fan and is in automatic mode. Close competing utilities and watch the fans. Choose **Start test** in Fan Lab. It requests full speed for about nine seconds and then requests automatic control. Stop early with **Stop test**. Polling or driver delays can extend the test. Never use an unknown header or a pump.
4. A suggested match requires at least 250 RPM of increase and 150 RPM of separation from the runner-up. Other fans may also speed up under load. Confirm the physical response and choose **Review match in Curves**. Nothing is paired permanently until you save a profile.

## Tune a group

1. In **Curves**, select a channel and give it a name. Pick one temperature source or use the hotter of two. Hysteresis holds speed during small temperature drops. The cooldown delays reductions and never delays increases.
2. Try **Replay draft** after collecting samples. It estimates responses on up to 600 recent samples. Replay excludes channel minimums, extra guard sensors and readings outside the accepted temperature range. It never controls the hardware.
3. Use **Stage for profile** to build a custom set or **Copy to fans** to start several channels from the same curve. Separate RPM choices prevent copying one fan's stall detector onto another fan. Check the suggested or missing pairings.
4. Save the selection under **Profiles**. Loading a profile stages it without changing hardware. Applying it checks the full selection first. If a group write fails, FanMan tries to release changed channels to their defaults. It does not recreate a prior curve on those channels.
5. Live and simulator profiles, aliases, temperature alerts and refresh intervals use separate JSON files under `%LOCALAPPDATA%\FanMan`. Profiles never start automatically. Verify every pairing after hardware changes. Existing v0.2 curve files work through **Import curve**.

## Shortcuts

| Shortcut | Action |
| --- | --- |
| Ctrl+R | Restore all controlled fans |
| Ctrl+M | Open a draggable always-on-top monitor |
| Ctrl+F | Search by fan name, alias or device |

Shortcuts work while the main window has focus. Right-click the tray icon for monitoring and restore actions. Temperature alerts clear after a 3°C drop below the threshold. Alerts do not change fan speeds.

## Inside the app

| Page | What you can do |
| --- | --- |
| Overview | See CPU and GPU temperature history and live RPM. |
| Fans | Inspect reported speeds and tune supported channels independently. |
| Heat | Select a sensor for its three-minute graph. View and clear session peaks. |
| Curves | Set a fixed percentage or edit 2 to 12 temperature and speed pairs, use presets, set cooldown and pair stall monitoring. Save or load a JSON profile for a channel. |
| Fan Lab | Run a timed identification test, compare graphs, freeze and export paired RPM. |
| Profiles | Save named groups with distinct curves, temperature inputs and tachometers. |
| Activity | View control events, utilization and power. Export up to 1,800 polling samples or copy a diagnostic summary. Review device names before sharing. |
| Settings | Check GitHub Releases, enable optional checks on startup, rescan devices, try simulation or select a polling interval. |

Update checks send a request to GitHub for the latest public release. No hardware readings are included. Downloads require opening the release page. Saved profiles are never applied automatically. Recreate profiles from the old web version in the new editor.

## Hardware coverage

- NVIDIA cards use the installed NVML driver for per-fan requests when the necessary functions and limits are available. Error 4 means access was denied. Administrator rights do not guarantee driver support.
- LibreHardwareMonitor scans CPU, GPU, board, memory, storage and controller hardware. Supported board and GPU control channels can expose speed requests. Other channels provide telemetry only. Fans connected to a splitter may share a single control and report a single RPM.
- Identified pump channels are monitoring only. A generically named header could still be connected to a pump. Always check the board wiring. Sensor names, control names and tachometers are not guaranteed to correspond.
- An active target shows the requested speed. Check the fan itself. Hardware APIs may ignore writes or report incorrect values.

## Experimental software

This unsigned build is tested with simulated devices. Physical hardware behavior, calibration and recovery remain unverified. Do not leave manual control unattended. Never disable Windows security to gain sensor access.

Speed requests increase immediately and decrease gradually after the configured delay. The thermal floor rises to 100% at 80°C. At 85°C on a driving temperature, FanMan requests firmware control. A lost paired tachometer or five zero readings also ends the curve. The worker requests release after lost contact with the window. Blocked drivers, power loss or forced termination can defeat recovery. If cooling is uncertain, stop heavy workloads and verify automatic operation before continuing.

## Build

Use the .NET 10 SDK on Windows and run `dotnet publish FanMan.csproj -c Release -r win-x64 -o dist`. Run `dist\FanMan.exe --demo` for simulation. The `--self-test` switch runs policy tests and the packaged WPF smoke test without touching physical controls.

FanMan uses [LibreHardwareMonitorLib 0.9.6](https://www.nuget.org/packages/LibreHardwareMonitorLib/0.9.6) under MPL 2.0. [Library source and notices](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/tree/v0.9.6) · [MPL 2.0](https://www.mozilla.org/MPL/2.0/) · [.NET runtime notices](https://github.com/dotnet/runtime/blob/main/THIRD-PARTY-NOTICES.TXT).
