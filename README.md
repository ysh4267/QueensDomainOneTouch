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

## 하는 일

- 한글패치와 코옵 모드의 최신 버전을 각 제작자의 공식 GitHub에서 받고, SHA-256이 맞는지 확인합니다. 이 프로그램과 저장소에는 패치나 모드 파일이 들어 있지 않습니다.
- 두 가지를 함께 쓸 때 생기는 충돌을 막습니다. 한글패치에 들어 있는 UE4SS의 `HookProcessLocalScriptFunction` 설정을 끄지 않으면 코옵에서 적 동기화 일부가 빠집니다.
- 다른 모드의 파일과 겹치면 아무것도 바꾸지 않고 멈춥니다. 설치 중에 실패하면 바꾼 파일을 원래대로 되돌립니다.

세이브 파일은 건드리지 않습니다.

## 업데이트와 제거

- **업데이트**: 프로그램을 다시 실행해 설치하면 최신 버전으로 바뀝니다. 한글패치를 공식 설치기로 업데이트했다면 충돌 방지 설정이 풀리므로 이 프로그램을 한 번 더 실행하세요.
- **한글패치 제거**: [공식 배포 파일](https://github.com/hangulpatchstudio/queens-domain/releases)에 든 설치기에서 [한글패치 제거]를 누릅니다.
- **코옵 모드 제거**: 게임 폴더의 `QueensDomain\Binaries\Win64`에서 `xinput1_3.dll`과 `KnightsDomain` 폴더를 지웁니다.

## 출처

- 한글패치: [한글패치스튜디오](https://hangulpatchstudio.com/g/queens-domain) (번역 SummerSpring)
- 코옵 모드: [Queen's Domain Co-op](https://github.com/cranebeaker/queens-domain-coop) (Co-op Anything), 원작 [Knights' Domain](https://github.com/Lotisphere/KnightsDomain) (Mangolotis)

비공식 팬 제작 프로그램이며 게임 개발사, 한글패치와 모드 제작자와는 관계가 없습니다. 설치 프로그램 문제는 이 저장소의 [Issues](https://github.com/ysh4267/QueensDomainOneTouch/issues)에 남겨 주세요.

## 빌드

.NET SDK가 있는 Windows에서 `dotnet build -c Release -o dist`
