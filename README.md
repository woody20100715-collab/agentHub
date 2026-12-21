[English](README.md) · [简体中文](README.zh-CN.md) · [繁體中文](README.zh-TW.md) · [日本語](README.ja.md) · [한국어](README.ko.md)

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="assets/agentHub-白色.png">
    <img width="96" src="assets/agentHub-黑色.png" alt="agentHub">
  </picture>
</p>
<h1 align="center">agentHub</h1>
<p align="center">Coordinate your local AI clients from one Windows desktop app.</p>
<p align="center"><strong>Windows 10 / 11 · x64 · v1.6.29 · Proprietary software</strong></p>

[Installation](#install) · [First task](#start) · [File review](#files) · [Build from source](#build) · [Copyright](COPYRIGHT.md#en)

**QQ group** `1132226438` · [Join us on Discord](https://discord.gg/vEA2KxFy)

![agentHub team view](docs/images/main.png)

<a id="install"></a>
## Installation

Use the authorized x64 installer or extract the complete portable package. Keep the editor libraries, license files and `voice` folder beside `agentHub.exe`. Before updating, right-click the running app’s tray icon and choose **Quit**. Reopen the installer to repair or uninstall the app. Uninstalling preserves conversations, settings and work files.

<a id="start"></a>
## First task

1. Install your preferred clients and sign in through their own interfaces. Open client management and check installation, connectivity and availability.
2. Choose your working folder and assign at least one planner and one executor. Reviewers are optional. Model and reasoning controls depend on the client.
3. Describe the task. Paste or attach files, or dictate using the microphone. You can follow each step in the pinned team graph.
4. Open a file from the response to review additions in green and deletions in red. Accept keeps the written version. Reject asks for confirmation and restores the previous contents if the file has no later edits.

agentHub uses the clients’ background interfaces. Each client manages its own service, authentication and usage charges. Select the interface language in **Settings → General**. Dictation language is configured separately.

<a id="files"></a>
## File review

Browse the folder, filter names, open several tabs and compare saved versions. Code and text can be edited up to 4 MiB. Images, PDFs and Office documents have preview modes. Use `Ctrl+O` to open, `Ctrl+F` to find, `Ctrl+S` to save and `Ctrl+G` to hide or show the panel. Rapid changes may be grouped.

By default, closing the window keeps tasks running. Click the tray icon to restore the window or right-click it to quit. Turn off **Close to system tray** in General to exit when the window closes.

<details>
<summary>View the editor, tray preference and installer</summary>

![File review](docs/images/review.png)
![Tray preference](docs/images/tray.png)
![Installation](docs/images/setup.png)

</details>

## Data and permissions

Local settings, history and encrypted snapshots are stored under `%LOCALAPPDATA%\AgentHub`. Your selected clients receive task text, necessary context and attachments. They may connect to external services. Speech recognition runs locally. Check folder permissions and back up important files before authorizing writes.

<a id="build"></a>
## Build from source

Use Windows x64, .NET Framework 4.8, Python 3.11 or later and `curl.exe`. The first build downloads pinned dependencies, checks their SHA-256 hashes and generates the particle animation.

~~~powershell
python -m pip install -r requirements.txt
.\build.ps1
~~~

Run `src\AgentHub\bin\AgentHub.exe`. To build a portable ZIP and the offline Windows installer together, use `.\build.ps1 -Archive -Installer` in a fresh output folder. The files appear in `outputs`. SHA-256 verifies integrity. The current build has no Authenticode signature.

## Copyright

© 2026 [woody20100715-collab](https://github.com/woody20100715-collab). All rights reserved.

Unauthorized modifications, redistribution, rebranding, attribution removal and claims of authorship are prohibited, subject to applicable law and the full license. Access to this repository does not grant redistribution rights.

[License](LICENSE) · [Copyright](COPYRIGHT.md#en) · [Third-party notices](THIRD_PARTY_NOTICES.md)
