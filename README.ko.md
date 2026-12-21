[English](README.md) · [简体中文](README.zh-CN.md) · [繁體中文](README.zh-TW.md) · [日本語](README.ja.md) · [한국어](README.ko.md)

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="assets/agentHub-白色.png">
    <img width="96" src="assets/agentHub-黑色.png" alt="agentHub">
  </picture>
</p>
<h1 align="center">agentHub</h1>
<p align="center">Windows에서 로컬 AI 클라이언트에 작업을 나누고 진행 상황과 파일 변경을 한곳에서 확인하세요.</p>
<p align="center"><strong>Windows 10 / 11 · x64 · v1.6.29 · 독점 소프트웨어</strong></p>

[설치 및 업데이트](#install) · [첫 작업](#start) · [파일 검토](#files) · [소스 빌드](#build) · [저작권](COPYRIGHT.md#ko)

**QQ 그룹** `1132226438` · [Discord 참여하기](https://discord.gg/vEA2KxFy)

![agentHub 협업 그래프](docs/images/main.png)

<a id="install"></a>
## 설치 및 업데이트

공식 배포 경로에서 받은 x64 설치 프로그램을 실행하거나 포터블 패키지 전체를 압축 해제하세요. `agentHub.exe` 옆의 편집기 라이브러리, 라이선스 파일, `voice` 폴더를 유지하세요. 업데이트 전에는 트레이 아이콘을 우클릭하여 종료하세요. 설치 프로그램을 다시 실행하면 복구하거나 제거할 수 있습니다. 대화, 설정, 작업 파일은 유지됩니다.

<a id="start"></a>
## 첫 작업

1. 클라이언트를 설치하고 각 앱에서 로그인한 뒤 클라이언트 관리에서 설치 여부, 연결 상태, 사용 가능 여부를 확인하세요.
2. 작업 폴더를 고른 뒤 의사 결정자와 실행자를 각각 한 명 이상 지정하세요. 감독자는 선택 사항입니다. 모델과 추론 강도는 클라이언트 지원 범위에서 선택합니다.
3. 작업을 입력하세요. 파일을 붙여넣거나 끌어 놓을 수 있고, 마이크로 받아쓰기도 가능합니다. 고정된 협업 그래프에서 진행 상황을 확인하세요.
4. 결과에서 파일 이름을 선택하세요. 초록색은 추가된 줄, 빨간색은 삭제된 줄입니다. 수락하면 변경 내용을 유지하고, 거부하면 확인 후 이전 내용으로 복원합니다. 이후 수정된 파일은 덮어쓰지 않습니다.

agentHub는 각 클라이언트의 백그라운드 인터페이스로 작업을 전달합니다. 로그인, 서비스 연결 및 요금은 각 클라이언트에서 관리합니다. 표시 언어는 설정 → 일반에서 변경할 수 있습니다. 받아쓰기 언어는 별도로 설정합니다.

<a id="files"></a>
## 파일 검토

폴더 검색, 여러 탭 열기, 이전 버전 비교를 지원합니다. 최대 4 MiB의 코드와 텍스트를 편집하고 이미지, PDF, Office 문서를 미리 볼 수 있습니다. `Ctrl+O`는 열기, `Ctrl+F`는 찾기, `Ctrl+S`는 저장, `Ctrl+G`는 패널 표시 전환입니다. 짧은 시간 안에 여러 번 저장하면 한 번의 변경으로 기록될 수 있습니다.

기본 설정에서는 창을 닫아도 작업이 계속됩니다. 트레이 아이콘을 클릭하면 창이 복원되고 우클릭하면 종료할 수 있습니다. 창을 닫을 때 앱도 종료하려면 일반 설정에서 ‘닫을 때 트레이로 이동’을 끄세요.

<details>
<summary>편집기, 트레이 설정 및 설치 화면 보기</summary>

![파일 검토](docs/images/review.png)
![트레이 설정](docs/images/tray.png)
![설치 및 업데이트](docs/images/setup.png)

</details>

## 데이터 및 권한

대화, 설정 및 암호화된 파일 기록은 `%LOCALAPPDATA%\AgentHub`에 저장됩니다. 선택한 클라이언트에 작업, 필요한 대화 내용과 첨부 파일이 전달되며 외부 서비스로 전송될 수 있습니다. 음성 인식은 로컬에서 실행됩니다. 쓰기를 허용하기 전에 작업 폴더 권한을 확인하고 중요한 파일을 백업하세요.

<a id="build"></a>
## 소스 빌드

Windows x64, .NET Framework 4.8, Python 3.11 이상 및 `curl.exe`가 필요합니다. 첫 빌드는 지정된 버전의 종속성을 다운로드하고 SHA-256으로 검증한 뒤 시작 애니메이션을 생성합니다.

~~~powershell
python -m pip install -r requirements.txt
.\build.ps1
~~~

`src\AgentHub\bin\AgentHub.exe`를 실행하세요. 빈 출력 폴더에서 `.\build.ps1 -Archive -Installer`를 실행하면 `outputs`에 포터블 ZIP과 오프라인 설치 프로그램을 생성합니다. 현재 배포본에는 Authenticode 서명이 없습니다.

## 저작권

© 2026 [woody20100715-collab](https://github.com/woody20100715-collab). 모든 권리를 보유합니다.

법령과 전체 라이선스가 정한 예외를 제외하고 무단 변경, 재배포, 브랜드 교체, 저자 표시 삭제 및 저자 사칭을 금지합니다. 저장소 접근 권한은 재배포 권한을 포함하지 않습니다.

[사용 허가](LICENSE) · [저작권](COPYRIGHT.md#ko) · [제3자 고지](THIRD_PARTY_NOTICES.md)
