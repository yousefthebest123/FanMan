## FanMan 0.3.0 for Windows x64

Download **FanMan.exe**, close previous versions and double-click. Start in **Settings > Try demo mode** to explore without touching your hardware.

### Fan Lab

- Compare two RPM sensors over 1, 3 or 10 minutes. Freeze the graph, inspect the mean and peak difference, and export the pair to CSV.
- Choose **Simulate RPM gap** in demo mode to see a 4,550 RPM reading on the second simulated GPU fan.
- Identify a known fan header with a short full-speed test. Review the largest RPM increases and take a likely match to the curve editor.

### Curves and profiles

- Drive a curve from the hotter of two sensors, add hysteresis and delay speed reductions.
- Replay a draft against recent readings before applying it. Replay is an estimate and excludes hardware-specific limits.
- Copy one curve to several fans or build named profiles with different curves. Review every curve before applying. A failed group write requests automatic control for the affected selection.
- Add local channel names and search fan sensors by name, device or ID.

### Monitoring

- Use Ctrl+F for fan search, Ctrl+M for Mini view and Ctrl+R to restore automatic control. Right-click the tray icon for quick access.
- Pin a movable mini monitor above other windows. Set per-sensor temperature alerts and receive tray notifications.
- Monitor active targets and RPM readings independently. Existing v0.2 single-channel curves remain importable.

### Hardware limits

This unsigned preview uses simulated hardware for automated testing. Verify each channel on your own PC. Live control requires admin access and compatible drivers. Do not test unknown channels or pumps. The identification test requests 100% for approximately nine seconds. A polling delay can extend that period. Confirm physical fan response and automatic recovery. Driver and power failures can prevent recovery.
