<img src="assets/OpenGrip.png" width="84" alt="OpenGrip">

# OpenGrip

**独立开发的 Windows 手柄工具 · 非官方项目**

当前适配 WhisPrompt 手柄。OpenGrip 与设备厂商没有隶属、授权或合作关系。文中的第三方品牌仅用于说明兼容性。公开版不读取或修改厂商的回调配置。

[隐私说明](PRIVACY.md) · [知识产权声明](NOTICE.md)

**用一只手完成听写、改字和翻页。** 按住 A 说话，左右滑动调整光标，按住 B 滑动选字，快速上滑翻阅长文档。按键、滚轮和触摸板都能在本机设置。

[下载单文件 EXE](https://github.com/milantk-618/OpenGrip/releases/latest/download/OpenGrip.exe) · [便携包与校验值](https://github.com/milantk-618/OpenGrip/releases/latest) · [操作手册](docs/guide.md) · [English](docs/english.md) · [MIT](LICENSE)

![OpenGrip 触摸板设置，左边是手柄示意图，右边是手势与灵敏度](docs/touchpad.png)

## 第一次使用

1. 准备 Windows x64、.NET Framework 4.8 和已连接、已解锁的手柄。当前匹配的设备接口为 `VID_303A&PID_8001&MI_02`。其他硬件版本尚未确认。
2. 从系统托盘退出原厂 WhisPrompt，避免两套程序同时处理按键。无需刷固件或安装替代驱动。
3. 将 `OpenGrip.exe` 放到自己有写权限的目录，双击启动。用便携包时请先解压。发布文件未签名，校验方法见[构建与验证](docs/build.md)。
4. 在空白记事本里试用。先把鼠标放在目标区域，单击 C 进入四向手势。**此时整个系统鼠标会固定。按 Esc 即可恢复移动。**
5. 点击手柄图或顶部标签改键，点「保存并应用」。关闭窗口后程序留在托盘，右键托盘可退出。程序不会设置开机启动。

## 默认键位

| 部件 | 单击 | 双击 | 三击 | 长按 |
| --- | --- | --- | --- | --- |
| A | 回车 | 粘贴 | 未分配 | 语音输入 |
| B | 空格 | 退格 | 未分配 | 按住选中 |
| C | 切换触摸板模式 | 切换滚轮模式 | 复制 | Tab |
| 滚轮按压 | 任务视图 | 未分配 | 未分配 | 最近完成 |

回车在某些聊天软件中会直接发送消息。语音键默认模拟微信的 `Ctrl + Win`，先在输入框里用键盘确认快捷键可用。

- **触摸板**　指针和四向手势独立切换。上下滑动带加速和惯性，左右滑动连续移光标，两个方向可分别调节灵敏度。四向模式下只保留静止左击，惯性中按下可刹车。
- **滚轮**　智能模式在任务视图、编辑区和下拉框中分别尝试切换窗口、移动光标和逐项选择。普通模式保留系统滚动。
- **语音**　微信处理语音时可能使用网络。本机识别可对接独立的 Voice Hub，需另备运行环境和权重。详见[语音与隐私](docs/audio.md)。
- **完成通知**　可选的 `--codex` 和 `--claude` 命令只传递本机会话事件，不解析输入正文。由用户自行选择接入，不改写第三方配置。见[接入指南](docs/hooks.md)。

## 从源码运行

在 64 位 Windows PowerShell 中进入仓库根目录，运行以下命令。基础构建使用系统 .NET Framework 编译器，无需 NuGet 或 Python。

```powershell
.\build.ps1 -Test
.\bin\OpenGrip.exe
```

[构建与验证](docs/build.md) · [版本记录](CHANGELOG.md) · [反馈问题](https://github.com/milantk-618/OpenGrip/issues/new)

## 兼容性与许可

本项目是独立开发的第三方工具，与设备厂商没有隶属关系。公开版使用代码绘制的手柄示意图。仓库不分发厂商程序、原厂三维模型、设备固件、微信、Voice Hub 或语音权重。项目代码采用 [MIT 许可证](LICENSE)。第三方名称、商标和依赖归各自权利人所有。
