# agentHub Windows 安装器

[English](../../README.md) · [简体中文](../../README.zh-CN.md) · [繁體中文](../../README.zh-TW.md) · [日本語](../../README.ja.md) · [한국어](../../README.ko.md)

安装器面向 Windows 10 和 11 的 x64 环境，使用系统的 .NET Framework 4.8 和 Windows Installer。发布的 EXE 包含完整的应用程序、文件编辑器和离线听写组件。下载后直接运行安装器即可。

## 使用

安装器跟随 Windows 当前主题，右上角支持五种语言。默认目录为 `%LOCALAPPDATA%\Programs\agentHub`。选择其他父目录时会自动追加 agentHub 文件夹。安装仅针对当前 Windows 用户，开始菜单包含程序入口，桌面快捷方式可选。

再次打开相同版本的安装包可以修复或卸载。卸载会移除已安装的程序文件和快捷方式，保留对话、个性化设置和工作目录。旧的便携版仍可保留。若便携版正在处理任务，等其结束后再退出和打开安装版。

## 生成和验证

在仓库根目录运行 `powershell -File .\build.ps1 -Installer`。构建脚本将恢复依赖，编译应用与安装器，在 `outputs` 中生成带版本号的离线安装包和 SHA-256 校验值。

安装器用 Windows Installer 为当前用户安装，升级使用稳定的 UpgradeCode。运行中的程序不会被强制关闭。若应用已收至托盘，右键托盘图标选择「退出」再更新。卸载保留用户自己的文件和设置。

发布工具会核实应用文件、语音模型、版权文件及内嵌 MSI 的完整性。安装器当前未附带 Authenticode 签名。
