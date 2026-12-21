[English](README.md) · [简体中文](README.zh-CN.md) · [繁體中文](README.zh-TW.md) · [日本語](README.ja.md) · [한국어](README.ko.md)

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="assets/agentHub-白色.png">
    <img width="96" src="assets/agentHub-黑色.png" alt="agentHub">
  </picture>
</p>
<h1 align="center">agentHub</h1>
<p align="center">在 Windows 上整合本機 AI 用戶端，分配工作、追蹤進度並審閱檔案。</p>
<p align="center"><strong>Windows 10 / 11 · x64 · v1.6.29 · 專有軟體</strong></p>

[安裝與更新](#install) · [開始協作](#start) · [檔案審閱](#files) · [從原始碼建置](#build) · [著作權聲明](COPYRIGHT.md#zh-tw)

**QQ 群組** `1132226438` · [加入 Discord](https://discord.gg/vEA2KxFy)

![agentHub 協作圖](docs/images/main.png)

<a id="install"></a>
## 安裝與更新

執行授權管道提供的 x64 安裝程式，或完整解壓縮可攜版。請保留 `agentHub.exe` 旁的編輯器元件、授權文件和 `voice` 資料夾。更新前請在系統匣圖示上按右鍵並選擇「結束」。再次開啟安裝程式可修復或解除安裝，原有對話、設定與工作檔案會保留。

<a id="start"></a>
## 開始協作

1. 安裝本機用戶端並在各自的介面登入。在用戶端管理頁檢查安裝、連線和可用性。
2. 選擇工作資料夾，至少安排一位決策者及一位執行者。監督者可視需要增減。模型與思考強度依用戶端支援情況調整。
3. 輸入任務，可貼上或拖曳附件，也可以用麥克風聽寫。從釘選的協作圖查看各成員進度。
4. 點選任務結果中的檔名。綠色代表新增，紅色代表刪除。接受會保留寫入結果，拒絕則會先詢問再還原。若磁碟上已有後續修改，系統會阻止直接覆寫。

agentHub 透過本機用戶端的背景介面派發任務。登入、服務連線及計費由各用戶端處理。可在「設定 → 一般」切換介面語言，聽寫語言可獨立設定。

<a id="files"></a>
## 檔案審閱

可篩選目錄、切換分頁並檢視歷史差異。支援編輯 4 MiB 以內的程式碼與文字，並預覽圖片、PDF 和 Office 文件。按 `Ctrl+O` 開啟檔案、`Ctrl+F` 尋找、`Ctrl+S` 儲存、`Ctrl+G` 顯示或隱藏分頁區。快速連續寫入可能合併為一筆記錄。

預設關閉視窗後任務繼續執行。點選系統匣圖示可還原視窗，按右鍵可結束程式。若希望關窗即結束，請在一般設定中關閉「關閉至系統匣」。

<details>
<summary>檢視編輯器、系統匣設定與安裝介面</summary>

![檔案審閱](docs/images/review.png)
![系統匣設定](docs/images/tray.png)
![安裝與更新](docs/images/setup.png)

</details>

## 資料與權限

對話、設定及加密的檔案快照保存在 `%LOCALAPPDATA%\AgentHub`。選定的用戶端會收到任務內容、必要的對話和附件，並可能連線到外部服務。語音辨識在本機執行。允許寫入前請檢查資料夾權限並備份重要檔案。

<a id="build"></a>
## 從原始碼建置

需要 Windows x64、.NET Framework 4.8、Python 3.11 以上版本及 `curl.exe`。首次建置會下載指定版本的相依套件，核對 SHA-256 並產生啟動畫面。

~~~powershell
python -m pip install -r requirements.txt
.\build.ps1
~~~

執行 `src\AgentHub\bin\AgentHub.exe`。在全新的輸出目錄中使用 `.\build.ps1 -Archive -Installer` 即可一併建立可攜版和離線安裝程式，產物位於 `outputs`。目前未附帶 Authenticode 簽章。

## 著作權聲明

© 2026 [woody20100715-collab](https://github.com/woody20100715-collab). 保留所有權利。

除法律或完整授權另有規定，禁止擅自修改、轉發、換標散布、刪除署名或冒充作者。存取儲存庫不代表獲准發佈。

[授權條款](LICENSE) · [著作權聲明](COPYRIGHT.md#zh-tw) · [第三方聲明](THIRD_PARTY_NOTICES.md)
