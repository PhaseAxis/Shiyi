# 拾译 · Shiyi

[PhaseAxis 官网](https://phaseaxis.org/) · [开源项目](https://phaseaxis.org/index-zh.html#projects) · [科普视频](https://phaseaxis.org/index-zh.html#films)

Windows 划词翻译与语境词卡。阅读时选中一个词，按 **Ctrl + Alt + T**，在悬浮窗中查看它在当前句子中的含义、用法和改写例句。按 **Ctrl + Alt + L** 打开收藏，按类别复习。

## 从源码运行

在装有 .NET Framework 4.8 的 64 位 Windows 上，下载并解压源码，在项目根目录打开 PowerShell，运行

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

构建脚本使用系统 C# 编译器并运行自检。通过后双击「拾译.exe」。

## 第一次查词

1. 打开设置，填写可信服务商的 HTTPS 接口地址和自己的 API Key。接口需支持 Chat Completions、Bearer 认证和 JSON 输出。
2. 内置服务留空时使用 deepseek-flash。自定义服务留空时省略模型字段，若服务要求指定模型，请填写模型名。
3. 选择发音并试听。首次使用预选有道词典美式发音，也可以选英式、Google 或 Windows 离线发音。保存后记住选择，可关闭自动发音。
4. 在阅读软件中选词并按快捷键。上下文取决于软件对 Windows 辅助功能的支持，部分软件只能获取选区。快捷键可以在设置中修改。

## 数据和隐私

- 查词时，所选内容和可能读到的前后文会发给配置的大模型服务。词义匹配和分类也可能发送词卡内容。请勿在敏感文档中使用。
- 在线发音会把目标词或短语发送给所选服务。有道词典和 Google 使用网页发音地址，可用性及使用条件由第三方决定。项目许可不涵盖第三方服务或音频。
- 配置和词库保存在当前用户的 %LOCALAPPDATA%\SelectionTranslator 下，使用 Windows 当前用户的数据保护功能。
- 收藏侧栏的「备份恢复」可导出、合并恢复或更改自动备份目录。**JSON 备份是明文**，包含原文、上下文、来源窗口名和复习记录，不含 API Key。请不要公开备份、配置或带个人内容的截图。

## 许可

[MIT License](LICENSE)
