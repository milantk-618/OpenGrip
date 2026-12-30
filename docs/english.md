# OpenGrip

An independent Windows x64 controller utility compatible with WhisPrompt hardware. Unofficial, with no manufacturer affiliation or endorsement. OpenGrip does not edit third-party hook settings. Remap single, double, triple and long presses, switch between pointer and gesture modes, or use the wheel to navigate text and lists. The settings UI is in Chinese.

[Download the executable](https://github.com/milantk-618/OpenGrip/releases/latest/download/OpenGrip.exe) · [Releases](https://github.com/milantk-618/OpenGrip/releases) · [Source](../README.md)

1. Connect and unlock the controller. The supported HID interface is `VID_303A&PID_8001&MI_02`. Exit the vendor app.
2. Run the unsigned executable from a writable folder on Windows x64 with .NET Framework 4.8. Start with a blank text editor.
3. Tap C to lock the system pointer and enable gestures. Swipe horizontally to move the caret or vertically to scroll. **Press Esc to unlock.** While locked, physical left clicks from all mice are briefly buffered to reject accidental clicks during swipes.
4. Hold B and swipe or turn the wheel to select text. Triple-tap C to copy. Double-tap A to paste. A single tap on A sends Enter, which may submit messages.
5. Hold A for WeChat dictation using Ctrl + Win. WeChat may use online services. Optional local ASR needs a separate compatible Voice Hub installation and weights. Neither is bundled.

### Changes in v1.3.0

Click the battery reading to enable local CSV history (记录耗电历史). Logging defaults to off. Turning it off preserves existing files and live readings. The seven-day summary separates observed activity, idle time and estimated idle periods. Rates use percentage points per hour.

The 震动提醒 tab offers 12 events and three pulse lengths. Automatic vibration is off by default. Select a duration and click 试震 to test. Completion events require manual setup. The updated UI supports light and dark themes and corrects rendering artifacts at high DPI.

### Changes in v1.2.0

- Assign 换行（Shift+Enter） to insert a line break in supported editors.
- In Windows Task View, smart mode uses both mouse and controller wheels to select windows. Each wheel event advances at most one window. Press Esc to cancel.
- New profiles use natural scrolling. Swipe up to read further down. Existing profiles keep their saved mappings. Set 上滑 to 向下滚动 and 下滑 to 向上滚动 to switch.

Closing the window keeps the utility in the tray. Save changes with 保存并应用. Exit via 退出 in the tray menu. To build from source run `.\build.ps1 -Test` in Windows PowerShell. See [privacy](../PRIVACY.md), [notice](../NOTICE.md), [MIT](../LICENSE) and [build instructions](build.md).
