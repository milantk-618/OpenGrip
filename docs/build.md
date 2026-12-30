# 构建与验证

在 Windows x64 和 .NET Framework 4.8 环境中使用 Windows PowerShell 5.1 或 PowerShell 7。需要系统的 `Framework64\v4.0.30319\csc.exe`、WinForms 和 WPF 的 UI Automation 程序集。

```powershell
.\build.ps1 -Test
.\bin\OpenGrip.exe
```

- `src/OpenGrip.cs` 包含 HID 解析、输入映射、手势识别、指针保护、语音适配、设置和托盘。
- `src/app.manifest` 声明普通用户权限和 Per-Monitor V2 DPI 模式。`assets/app.ico` 为多尺寸应用图标。手柄示意图由程序绘制。
- `build.ps1` 将 EXE 写入 `bin`。使用 `-Test` 时，程序在独立临时子目录启动测试实例，检查本地信号、布局、控件定位和设置往返，输出截图。测试需要交互式桌面，不需要接入设备。
- 运行 `.\package.ps1` 可以重建发行包。请使用干净的源码副本，避免加入本地文件。

## 下载校验

下载同一版本的 `SHA256SUMS.txt` 和所需文件，在下载目录运行相应命令，将输出与对应文件名的校验值对比。发布文件未做 Authenticode 签名。

```powershell
Get-FileHash .\OpenGrip.exe -Algorithm SHA256
Get-FileHash .\OpenGrip-1.2.0-win-x64.zip -Algorithm SHA256
```

## 提交反馈

请提供版本号、Windows 版本、显示缩放、目标应用、手柄连接方式、当前模式，以及最短复现步骤。只在空白文档中复现。不要上传包含聊天内容、个人路径或凭据的配置和截图。修复输入问题时，请同时验证 Esc 解锁、普通鼠标恢复和切换窗口后的行为。
