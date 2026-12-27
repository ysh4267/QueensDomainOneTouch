# 퀸즈 도메인 원터치 설치

스팀 게임 **퀸즈 도메인(Queen's Domain)** 에 한글패치와 온라인 코옵 모드를 버튼 한 번으로 설치하는 Windows 프로그램입니다.

**[다운로드 (QueensDomainOneTouch.exe)](https://github.com/ysh4267/QueensDomainOneTouch/releases/latest/download/QueensDomainOneTouch.exe)**

![프로그램 화면](docs/screenshot.png)

## 사용법

1. 게임을 종료하고 `QueensDomainOneTouch.exe`를 실행합니다.
2. 게임 폴더는 자동으로 찾아 채워집니다. 틀렸다면 [찾아보기]로 `QueensDomain.exe`를 고르거나 경로를 직접 입력하세요.
3. [한 번에 설치]를 누릅니다. 하나만 원하면 다른 쪽 체크를 끄면 됩니다.
4. 스팀에서 평소처럼 게임을 실행합니다.

코옵은 메인 메뉴의 Co-op에서 로비를 만들고 스팀 친구를 초대합니다. **같이 하는 사람 모두 코옵 모드가 필요합니다.**

서명이 없는 프로그램이라 처음 실행할 때 "Windows의 PC 보호" 창이 나올 수 있습니다. [추가 정보] - [실행]을 누르면 됩니다.

## 공유 애드온 (시험판)

코옵 모드는 무기, 장비, 강화 재료, 보물, 열쇠를 이미 함께 나눕니다. 공유 애드온은 빠져 있던 것을 채웁니다.

| 항목 | 애드온이 하는 일 |
| --- | --- |
| 무기 경험치 | 한 명이 얻으면 다른 사람의 **같은 무기**에도 들어갑니다. |
| 캐릭터 경험치 | 멀리 떨어져 있어 못 받던 몫을 채웁니다. 가까이 있을 때는 모드가 이미 모두에게 줍니다. |
| 소모품과 돈 | 한 명이 주우면 모두 받습니다. 상점에서 사고판 것과 서로 교환한 것은 제외합니다. |
| 상자 열쇠 | 한 명이 상자를 열면 다른 사람의 열쇠도 없어집니다. |

- **같이 하는 사람 모두** 설치해야 하고, 한글패치와 코옵 모드가 함께 있어야 합니다.
- 접속한 뒤 20초쯤 지나면 연결되고, 얻은 것은 보통 몇 초 안에 상대에게 들어갑니다.
- 아직 시험판입니다. 모의 환경에서만 확인했고 실제 2인 플레이로는 확인하지 못했습니다. 쓰기 전에 `%LOCALAPPDATA%\QueensDomain\Saved\SaveGames` 폴더를 복사해 두세요.
- 문제가 생기면 게임 폴더의 `QueensDomain\Binaries\Win64\ue4ss\UE4SS.log`에서 `[QDCoopShare]`로 시작하는 줄을 함께 알려 주세요.

시험판은 [1.1.0-beta.1 릴리즈](https://github.com/ysh4267/QueensDomainOneTouch/releases/tag/v1.1.0-beta.1)에 있습니다. 위의 다운로드 링크는 애드온이 없는 1.0.0입니다.

## 하는 일

- 한글패치와 코옵 모드의 최신 버전을 각 제작자의 공식 GitHub에서 받고, SHA-256이 맞는지 확인합니다. 이 프로그램과 저장소에는 한글패치나 코옵 모드 파일이 들어 있지 않습니다. 공유 애드온은 이 저장소에서 따로 만든 스크립트이며 코옵 모드의 코드를 쓰거나 고치지 않습니다.
- 두 가지를 함께 쓸 때 생기는 충돌을 막습니다. 한글패치에 들어 있는 UE4SS의 `HookProcessLocalScriptFunction` 설정을 끄지 않으면 코옵에서 적 동기화 일부가 빠집니다.
- 다른 모드의 파일과 겹치면 아무것도 바꾸지 않고 멈춥니다. 설치 중에 실패하면 바꾼 파일을 원래대로 되돌립니다.

설치 프로그램은 세이브 파일을 건드리지 않습니다. 공유 애드온은 게임 안에서 경험치와 아이템을 넣어 주므로 그 결과가 세이브에 남습니다.

## 업데이트와 제거

- **업데이트**: 프로그램을 다시 실행해 설치하면 최신 버전으로 바뀝니다. 한글패치를 공식 설치기로 업데이트했다면 충돌 방지 설정이 풀리므로 이 프로그램을 한 번 더 실행하세요.
- **한글패치 제거**: [공식 배포 파일](https://github.com/hangulpatchstudio/queens-domain/releases)에 든 설치기에서 [한글패치 제거]를 누릅니다.
- **코옵 모드 제거**: 게임 폴더의 `QueensDomain\Binaries\Win64`에서 `xinput1_3.dll`과 `KnightsDomain` 폴더를 지웁니다.
- **공유 애드온 제거**: 게임 폴더의 `QueensDomain\Binaries\Win64\ue4ss\Mods`에서 `QDCoopShare` 폴더를 지웁니다.

## 출처

- 한글패치: [한글패치스튜디오](https://hangulpatchstudio.com/g/queens-domain) (번역 SummerSpring)
- 코옵 모드: [Queen's Domain Co-op](https://github.com/cranebeaker/queens-domain-coop) (Co-op Anything), 원작 [Knights' Domain](https://github.com/Lotisphere/KnightsDomain) (Mangolotis)

비공식 팬 제작 프로그램이며 게임 개발사, 한글패치와 모드 제작자와는 관계가 없습니다. 설치 프로그램 문제는 이 저장소의 [Issues](https://github.com/ysh4267/QueensDomainOneTouch/issues)에 남겨 주세요.

## 빌드

.NET SDK가 있는 Windows에서 `dotnet build -c Release -o dist`
