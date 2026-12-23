# 拾译 · Shiyi

[PhaseAxis 官网](https://phaseaxis.org/) · [开源项目](https://phaseaxis.org/index-zh.html#projects) · [科普视频](https://phaseaxis.org/index-zh.html#films)

## 直接下载

| 平台 | 免编译下载 | 首次使用 |
| --- | --- | --- |
| Windows 10 / 11 x64 | [下载 Windows ZIP](https://github.com/PhaseAxis/Shiyi/releases/download/v0.2.1/Shiyi-Windows.zip?download=1) | 完整解压，保留 voice 文件夹，运行「拾译.exe」。需要 .NET Framework 4.8。 |
| macOS 13 及以上 | [下载 macOS 预览版 ZIP](https://github.com/PhaseAxis/Shiyi/releases/download/v0.2.1/Shiyi-macOS.zip?download=1) | 兼容 Apple 芯片与 Intel。解压后将 Shiyi.app 拖进「应用程序」。 |

仅从 [GitHub Releases](https://github.com/PhaseAxis/Shiyi/releases) 获取软件并核对文件摘要。Windows 版未签名，Mac 版仅作本地签名，未经 Apple 公证。系统可能阻止首次打开。两版都需要自备大模型 API 密钥，服务商可能计费。

[下载文件 SHA-256 校验值](https://github.com/PhaseAxis/Shiyi/releases/download/v0.2.1/SHA256SUMS.txt)

## 离线发音

两个安装包都内置 KittenTTS Nano 0.8 INT8。默认 Bella，可在设置中切换 Jasper，均为美式英语。无需另外下载语音包、申请发音密钥或安装 Python。首次查词前可以在设置里直接试听。翻译和词卡解析仍需网络。

- 英语单词和短语先用本地词典转成发音，再由模型在 CPU 上生成音频。对多音词采用词典首选读法，可能与具体语境不符。
- 未收录的词、中文及超出模型长度的短语使用已有的系统语音。不同设备的音质和语言支持可能不同。
- 请完整解压新版，旧版程序不会自动更新。Windows 请勿只复制 exe。Mac 版替换应用后，系统可能要求重新确认辅助功能权限。

### Mac 预览版

在设置里填写接口和密钥，保存后用 ⌥⌘T 查词。若要使用选区读取，请在「系统设置 → 隐私与安全性 → 辅助功能」允许拾译访问。不授权也可以手动粘贴。应用只在快捷键触发时尝试读取选区和附近文本。查词会把这些内容发送到所选大模型服务，发音在本机完成。

支持语境词卡、词形还原、离线发音、快捷键选择和本机收藏。密钥保存在 macOS 钥匙串。**收藏为明文**，在收藏页点「显示收藏文件」可自行备份。尚未提供 Windows 版的自动备份、间隔复习和悬浮窗，也不支持两版互导。已做构建自检，尚未在真实桌面验证跨应用选词和发音。

在已安装 Xcode 开发工具的 Mac 上，运行 `bash macOS/build.sh` 可自行生成通用包。

## Windows 版

Windows 划词翻译与语境词卡。阅读时选中一个词，按 **Ctrl + Alt + T**，在悬浮窗中查看它在当前句子中的含义、用法和改写例句。按 **Ctrl + Alt + L** 打开收藏，按类别复习。

### 从源码运行

在装有 .NET Framework 4.8 的 64 位 Windows 上，下载并解压源码，在项目根目录打开 PowerShell，运行

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

构建脚本使用系统 C# 编译器并运行自检。仅编译主程序时使用系统语音。要打包神经网络发音，另在装有 VS C++ 工具的开发机用 PowerShell 7 执行 `./speech/windows.ps1`。通过后双击「拾译.exe」。

### 第一次查词

1. 打开设置，填写可信服务商的 HTTPS 接口地址和自己的 API Key。接口需支持 Chat Completions、Bearer 认证和 JSON 输出。
2. 内置服务留空时使用 deepseek-flash。自定义服务留空时省略模型字段，若服务要求指定模型，请填写模型名。
3. 选择发音并试听。可选 Bella、Jasper 或 Windows 系统语音。保存后记住选择，可关闭自动发音。
4. 在阅读软件中选词并按快捷键。上下文取决于软件对 Windows 辅助功能的支持，部分软件只能获取选区。快捷键可以在设置中修改。

### 数据和隐私

- 查词时，所选内容和可能读到的前后文会发给配置的大模型服务。词义匹配和分类也可能发送词卡内容。请勿在敏感文档中使用。
- 发音组件不访问网络，音频通过内存传递。
- 配置和词库保存在当前用户的 %LOCALAPPDATA%\SelectionTranslator 下，使用 Windows 当前用户的数据保护功能。
- 收藏侧栏的「备份恢复」可导出、合并恢复或更改自动备份目录。**JSON 备份是明文**，包含原文、上下文、来源窗口名和复习记录，不含 API Key。请不要公开备份、配置或带个人内容的截图。

## 许可

[MIT License](LICENSE)


### 语音组件与许可

构建语音组件需要 Python 3.10+、curl 和网络。构建时按 SHA-256 核对依赖，运行时无需联网获取模型。拾译自有代码采用 MIT，附带的第三方组件遵循各自许可，声明放在 voice 目录中。

- [KittenTTS Nano 0.8 INT8](https://huggingface.co/KittenML/kitten-tts-nano-0.8-int8) · Apache-2.0，原始模型与提取的短文本音色参数
- [CMUdict](https://github.com/cmusphinx/cmudict) · CMU 许可，转换为模型使用的发音序列
- [ONNX Runtime](https://github.com/microsoft/onnxruntime) · MIT，其他组件详见 ThirdPartyNotices
- Windows 版随附 Microsoft Visual C++ 运行库，适用 Microsoft 再分发条款
