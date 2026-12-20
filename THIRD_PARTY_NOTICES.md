# agentHub · Third-party notices

简体中文 · 繁體中文 · English · 日本語 · 한국어

## 简体中文

agentHub 的专有条款仅适用于权利人有权许可的部分。第三方组件遵循各自的许可证，相关权利和义务不因本项目采用专有许可而改变。源码包的许可正文位于 `licenses`。运行包中的编辑器许可位于应用目录，语音组件许可位于 `voice` 子目录。

## 繁體中文

第三方元件適用各自的授權。原始碼中的授權原文位於 `licenses`，安裝後的編輯器授權位於程式目錄，語音授權位於 `voice`。客戶端與商標歸各自權利人所有。使用第三方服務須遵守其條款。

## English

Third-party licenses remain in force. The original texts are in `licenses` in the repository. Installed editor notices are in the app directory and speech notices are in `voice`. Clients and trademarks belong to their respective owners. Each service’s terms apply.

## 日本語

第三者の構成要素には各ライセンスが適用されます。原文はリポジトリの `licenses`、配布版ではアプリのフォルダーと音声用の `voice` にあります。クライアントと商標は各権利者に帰属します。外部サービスの利用条件を守ってください。

## 한국어

제3자 구성 요소에는 각 라이선스가 적용됩니다. 원문은 저장소의 `licenses`, 설치된 앱의 편집기 고지는 앱 폴더, 음성 관련 고지는 `voice`에 있습니다. 클라이언트와 상표는 각 권리자에게 귀속되며 해당 서비스 약관이 적용됩니다.

## Components · 元件 · コンポーネント · 구성 요소

| 组件 / Component | 用途与归属 / Attribution | 许可与随附文件 / License |
| --- | --- | --- |
| [AvalonEdit 6.3.1.120](https://github.com/icsharpcode/AvalonEdit) | 编辑器，AvalonEdit Contributors | MIT，`AvalonEdit-LICENSE.txt` |
| [DiffPlex 1.9.0](https://github.com/mmanela/diffplex) | 文本差异，Matthew Manela 及贡献者 | Apache-2.0，`DiffPlex-LICENSE.txt` |
| [sherpa-onnx 2.0.4](https://github.com/k2-fsa/sherpa-onnx) | 语音推理与模型转换，k2-fsa 贡献者 | Apache-2.0，`Sherpa-Apache.txt` |
| [ONNX Runtime 1.28.2](https://github.com/microsoft/onnxruntime) | 本地推理，Microsoft Corporation | MIT，`ONNX-MIT.txt` 和 `Notices.txt` |
| [SenseVoiceSmall](https://github.com/FunAudioLLM/SenseVoice) | 阿里巴巴集团 FunAudioLLM / FunASR。使用 k2-fsa 的 `sherpa-onnx-sense-voice-zh-en-ja-ko-yue-int8-2024-07-17` 转换版 | FunASR Model Open Source License Agreement 1.1，`FunASR-MODEL-LICENSE.txt` 和 `SenseVoice-LICENSE.txt` |
| [Whisper Base](https://github.com/openai/whisper) | OpenAI，使用 k2-fsa 的 `sherpa-onnx-whisper-base` INT8 模型和词表 | MIT，`Whisper-MIT.txt` |
| [Silero VAD](https://github.com/snakers4/silero-vad) | 人声检测，Silero Team | MIT，`Silero-MIT.txt` |

## 构建工具 · Build tools · 建置工具 · ビルドツール · 빌드 도구

构建过程使用 Windows、.NET Framework、Microsoft.Windows.SDK.Contracts、WiX Toolset、Python、Pillow 和可选的 NumPy。工具和 SDK 按各自条款使用。构建工具本身不作为可执行程序随 agentHub 分发。字体取自 Windows 系统，源仓库不分发系统字体文件。

- 繁體中文　建置工具與 SDK 遵循各自條款。程式未隨附開發工具及 Windows 字型檔。
- English　Windows, .NET Framework, Microsoft.Windows.SDK.Contracts, WiX, Python, Pillow and optional NumPy retain their own terms. Build tools and Windows font files are not bundled.
- 日本語　ツールと SDK は各利用条件に従います。開発ツールと Windows のフォントファイルは同梱していません。
- 한국어　빌드 도구와 SDK에는 각각의 약관이 적용됩니다. 개발 도구 및 Windows 글꼴 파일은 포함하지 않습니다.

## 客户端与设计参考

Codex、Claude、DSH、ZCode、WorkBuddy 等第三方客户端由用户自行安装。相关名称、服务及品牌归原权利人所有。有关设计参考的项目列表见 `src/AgentHub/README.md`。使用第三方服务须遵守相应条款。
