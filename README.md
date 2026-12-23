# 拾译 · Shiyi

[PhaseAxis 官网](https://phaseaxis.org/) · [开源项目](https://phaseaxis.org/index-zh.html#projects) · [科普视频](https://phaseaxis.org/index-zh.html#films)

## 直接下载

| 平台 | 免编译下载 | 首次使用 |
| --- | --- | --- |
| Windows 10 / 11 | [下载 Windows ZIP](https://github.com/PhaseAxis/Shiyi/releases/download/v0.1.0/Shiyi-Windows.zip?download=1) | 完整解压，运行「拾译.exe」。需要 .NET Framework 4.8。 |
| macOS 13 及以上 | [下载 macOS 预览版 ZIP](https://github.com/PhaseAxis/Shiyi/releases/download/v0.1.0-mac-preview/Shiyi-macOS.zip?download=1) | 兼容 Apple 芯片与 Intel。解压后将 Shiyi.app 拖进「应用程序」。 |

仅从 [GitHub Releases](https://github.com/PhaseAxis/Shiyi/releases) 获取软件并核对文件摘要。Windows 版未签名，Mac 版仅作本地签名，未经 Apple 公证。系统可能阻止首次打开。两版都需要自备大模型 API 密钥，服务商可能计费。

<details><summary>下载文件的 SHA-256 校验值</summary>

```text
5a193f332d9f8992edd04b6239883f3c2a9aec9816cac679d02ff2f7e3b6ba34  Shiyi-Windows.zip
9625888e43a7904c1daf7d69aba45eaf7f999d39b22baee65660c686b19b5f70  Shiyi-macOS.zip
```
</details>

### Mac 预览版

在设置里填写接口和密钥，保存后用 ⌥⌘T 查词。若要使用选区读取，请在「系统设置 → 隐私与安全性 → 辅助功能」允许拾译访问。不授权也可以手动粘贴。应用只在快捷键触发时尝试读取选区和附近文本。查词会把这些内容发送到所选大模型服务，有道在线发音会发送目标词。

支持语境词卡、词形还原、英美发音、快捷键选择和本机收藏。密钥保存在 macOS 钥匙串。**收藏为明文**，在收藏页点「显示收藏文件」可自行备份。尚未提供 Windows 版的自动备份、间隔复习和悬浮窗，也不支持两版互导。已做构建自检，尚未在真实桌面验证跨应用选词和发音。

在已安装 Xcode 开发工具的 Mac 上，运行 `bash macOS/build.sh` 可自行生成通用包。

## Windows 版

Windows 划词翻译与语境词卡。阅读时选中一个词，按 **Ctrl + Alt + T**，在悬浮窗中查看它在当前句子中的含义、用法和改写例句。按 **Ctrl + Alt + L** 打开收藏，按类别复习。

### 从源码运行

在装有 .NET Framework 4.8 的 64 位 Windows 上，下载并解压源码，在项目根目录打开 PowerShell，运行

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

构建脚本使用系统 C# 编译器并运行自检。通过后双击「拾译.exe」。

### 第一次查词

1. 打开设置，填写可信服务商的 HTTPS 接口地址和自己的 API Key。接口需支持 Chat Completions、Bearer 认证和 JSON 输出。
2. 内置服务留空时使用 deepseek-flash。自定义服务留空时省略模型字段，若服务要求指定模型，请填写模型名。
3. 选择发音并试听。首次使用预选有道词典美式发音，也可以选英式、Google 或 Windows 离线发音。保存后记住选择，可关闭自动发音。
4. 在阅读软件中选词并按快捷键。上下文取决于软件对 Windows 辅助功能的支持，部分软件只能获取选区。快捷键可以在设置中修改。

### 数据和隐私

- 查词时，所选内容和可能读到的前后文会发给配置的大模型服务。词义匹配和分类也可能发送词卡内容。请勿在敏感文档中使用。
- 在线发音会把目标词或短语发送给所选服务。有道词典和 Google 使用网页发音地址，可用性及使用条件由第三方决定。项目许可不涵盖第三方服务或音频。
- 配置和词库保存在当前用户的 %LOCALAPPDATA%\SelectionTranslator 下，使用 Windows 当前用户的数据保护功能。
- 收藏侧栏的「备份恢复」可导出、合并恢复或更改自动备份目录。**JSON 备份是明文**，包含原文、上下文、来源窗口名和复习记录，不含 API Key。请不要公开备份、配置或带个人内容的截图。

## 许可

[MIT License](LICENSE)
