# 从源码构建 agentHub

## 环境

建议使用 Windows 10 或 11 x64 的 PowerShell，在较短的本机路径下构建。需要 .NET Framework 4.8、64 位 Python 3.11 或更高版本、curl.exe 和首次恢复依赖时的网络连接。建议预留 4 GB 以上可用空间。

项目使用系统自带的 .NET Framework 编译器与 WPF，入口是仓库根目录的 build.ps1。无需安装 Visual Studio。安装器由 WiX 3.14.1 和同一套 WPF 工具生成。

## 编译

在仓库根目录运行以下命令。

~~~powershell
python -m venv .venv
.\.venv\Scripts\python.exe -m pip install -r requirements.txt
.\build.ps1 -Python .\.venv\Scripts\python.exe
~~~

首次运行会从 NuGet 和 sherpa-onnx 官方发布资产恢复依赖，下载后核对 SHA-256。脚本从归档中提取所需文件，并检查语音模型与运行库。源仓库只包含生成动画所需的代码、字形数据和品牌资产。第一次生成 399 帧星轨动画会占用一段时间。

运行应用时保留 bin 下的所有依赖。

~~~powershell
.\src\AgentHub\bin\AgentHub.exe
~~~

## 生成运行包与离线安装器

~~~powershell
.\build.ps1 -Python .\.venv\Scripts\python.exe -Archive -Installer
~~~

构建会在 outputs 下生成带版本号的目录、ZIP、安装程序和 SHA-256 文件。安装器会包含语音模型、许可和使用说明。发布校验检查各个文件与内嵌 MSI 的哈希。发布目录已有同名版本时脚本会停止，请先将旧版保存到其他位置。

已恢复过相应依赖的环境可以使用 -SkipRestore。离线构建请提前准备经过校验的 .cache\packages 缓存以及 Python 环境。切勿提交缓存、生成的运行库、数据目录、桌面配置或发布包。

## 资源与版本维护

- src\prism-launch\pack.py 根据星轨渲染器生成 Orbit.frames。更改渲染器后，将旧的生成文件移出构建目录再构建。
- src\prism-launch\prepare.py 仅用于变更标志时重建字形数据，需要系统字体 Segoe UI 和 Pillow。
- src\installer\art.py 用于重新生成安装器的星轨背景，需要 Pillow 和 NumPy。
- 升级版本时同步修改桌面程序的程序集版本、清单和客户端握手版本，以及安装器的清单和 payload.py。保持 MSI UpgradeCode 稳定。
- SHA-256 用于核对文件一致性，不替代代码签名。当前版本未签署 Authenticode。
