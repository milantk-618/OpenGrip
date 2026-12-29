# 语音输入和隐私

[返回首页](../README.md) · [操作手册](guide.md)

![音频模型设置](audio.png)

## 微信语音

在输入框中先测试 `Ctrl + Win`。只有当本机微信支持且已启用该快捷键时，长按 A 才能唤起微信语音。此模式下 OpenGrip 只模拟组合键，音频如何处理由微信决定。希望完全离线时请另行配置本机识别，并核实所用后端。

## 本机识别

本项目提供 Windows 录音和 Voice Hub 命令行适配。**只有单文件 EXE 时不能直接运行本机识别。** 需要自行准备兼容后端、Python、模型和推理依赖。模型下载入口只打开浏览器。可先浏览 [Hugging Face 语音识别模型](https://huggingface.co/models?pipeline_tag=automatic-speech-recognition)。

以下为 PowerShell 示例。将两个变量替换为自己信任的本地绝对路径，退出已有托盘实例后再启动。

```powershell
$env:OWP_PYTHON = 'C:\Tools\Python\python.exe'
$env:OWP_VOICE_HUB = 'D:\Tools\voice-hub'
.\OpenGrip.exe
```

未指定变量时，默认在 `%LOCALAPPDATA%\OpenGrip` 下寻找 `python.exe` 和 `voice-hub`。后端目录需含 `hub.py` 和 `config.json`。文件检测读取以下结构，实际推理参数由后端定义。

```json
{
  "models": {
    "sensevoice": {"python":"D:/asr/env/python.exe","model":"D:/asr/SenseVoiceSmall"},
    "cohere2": {"python":"D:/asr/env/python.exe","model":"D:/asr/transcribe.gguf","server":"D:/asr/server.exe"}
  }
}
```

- SenseVoice Small 需要 `worker.py`，模型目录需要 `model.pt` 和 `config.yaml`。
- Cohere Transcribe 2.0 Q8 需要 `cohere_worker.py`、模型文件和服务端程序。
- 点击「扫描本机模型」还会检查常见 Hugging Face、ModelScope 和 Whisper 缓存。文件齐全不保证模型能够加载。缓存中的其他模型不会自动接入。

后端调用约定为 `python.exe hub.py run --request <req.json> --project <临时目录>`。请求示例为 `{"model":"sensevoice","mode":"transcribe","language":"auto","source_audio":"voice.wav","output":"out.txt"}`。后端需在项目目录内写入 UTF-8 纯文本 `out.txt` 并以 0 退出。默认麦克风录音最长 120 秒，结果可以预览或覆盖剪贴板，不会自动发送。

## 数据边界

- 按键映射通过 Windows Raw Input、UI Automation 和模拟输入完成。编辑识别需要查询焦点、选区属性等，不将对话正文写入配置。锁定模式会临时过滤系统物理左键。
- 本机识别使用随机临时目录保存 WAV、请求和结果。处理后尝试清理，异常退出或后端额外输出可能留下文件。程序设置 Hugging Face 和 Transformers 的离线变量，这不能阻止其他后端自行联网或保存记录。
- 程序没有自动上传或自动更新功能。微信、浏览器、模型后端以及剪贴板同步各有独立的数据处理方式。请勿公开录音、聊天记录、完整配置或含凭据的日志。
