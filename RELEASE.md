## FanMan v0.4.0 for Windows x64

Download **FanMan.exe** under Assets. Quit the older version before launching. FanMan starts in monitoring mode.

### Fixed percentage

Open **Fans**, choose **Fixed %** on a supported channel, and enter a whole percentage from 35 to 100. Use the slider, quick buttons or number box, then click **Apply to channel**. **Restore channel** returns that fan to automatic control.

The percentage sets the requested fan duty. Actual RPM can vary. FanMan can raise the target for channel minimums or rising temperatures. The active target, reported percentage and reason for a higher target appear above the editor.

### Custom curves

- Choose **Curve**. Type exact temperatures and percentages or drag points on both axes.
- Add points with **+ Point** or double-click the plot. Select a point and use **Remove selected** to delete it.
- Use 2 to 12 points between 20 and 80°C. Speeds stay level or rise, and the final point is locked at 80°C and 100%. Amber shows where minimum speeds override a draft.
- Use **Replay draft** before applying. Copy to other channels or combine custom curves and fixed speeds in a saved profile. Older six-point curves remain compatible.

### Hardware limits

Use only identified fan channels. Never apply a fan setting to a pump. For live control use **Run as admin** and close competing controllers. Verify RPM and temperature. The minimum rises to 100% at 80°C. At 85°C on a driving sensor FanMan requests automatic control.

Unsigned experimental build. Windows tests use simulated fans. Physical behavior depends on drivers and hardware.
