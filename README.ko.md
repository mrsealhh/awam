# Awam · Awa Task Manager

[简体中文](README.md) | [English](README.en.md) | **한국어**

> AwAUI와 [AwA.Arc](https://awaui.com/arc/llms.txt)로 만든 데스크톱 작업 관리자입니다. UI는 순수 C# code-first로 작성했으며 [Argus](https://github.com/Ray-lea/Argus)에서 영감을 받았습니다.

![기본 밝은 테마의 Awam 프로세스 페이지 — 앱 아이콘과 커밋 메모리 열](https://github.com/mrsealhh/awam/releases/download/v0.13.0/processes-light.png)

## 개요

**Awam(Awa Task Manager)**은 [Argus](https://github.com/Ray-lea/Argus)의 독립적인 **C# / AwAUI 복제 검증 프로젝트**입니다. Argus 공식 제품이 아니며 Argus 또는 AwAUI 팀과 제휴하거나 보증받지 않았습니다. **MIT** 라이선스로 배포됩니다. Argus의 Rust 소스 코드, 아이콘, 이미지 리소스를 복사하지 않았습니다. 앱 아이콘은 프로젝트에서 제공한 독창적인 그린 펄스 PNG를 사용하고, UI 아이콘은 `AwAUI.Icons.Lucide`와 프로젝트 자체 SVG를 사용하며, 실시간 프로세스 아이콘은 Windows Shell / 네이티브 API를 통해 로컬 실행 파일에서 추출합니다.

현재 버전: **v0.16.0** — **Windows 작업 관리자 교체**(선택 설정, IFEO `taskmgr.exe` `Debugger` 항목으로 Awam 실행, 관리자 권한 확인·타사 구성 충돌 보호·원클릭 복원), **Shift + Space + Space** 글로벌 빠른 열기 단축키(스페이스 두 번, 자동 반복/Shift 해제 무시하고 기본 창 표시·활성화), **글래스 테마 깜박임 수정 및 눈이 편안한 팔레트**(배경 흐림 필터·backdrop-filter·페이지/전환 애니메이션 제거, 불투명 루트 배경과 거의 실색인 카드/플로팅 표면, 저채도 글래스 팔레트), 선택형 **바탕 화면 상주 카드(위젯)**(트레이 추세 카드를 무테두리 최상위 창으로 표시, 기본 작업 영역 오른쪽 위, 자유 드래그와 위치 저장, 다중 모니터·DPI 클램프), 그리고 **시작 및 탭 성능 개선**(지연 샘플러와 병렬 워밍업, 백그라운드 하드웨어 탐색, 네이티브 어댑터 빠른 경로, 애니메이션 없는 정적 탭 하이라이트), v0.15.0 내 즐겨찾기 페이지, v0.14.x 카드 메뉴·하드웨어 패널·글래스 테마·AwAUI 0.2.22 소스 서브모듈을 포함합니다

- **v0.14.0 카드 메뉴·글래스 테마·빠른 탭 전환**: 프로세스 및 트레이 우클릭 메뉴를 카드 매트릭스로 재설계하고 뷰포트 안으로 동적으로 클램프/자동 플립합니다. 로컬 하드웨어 정보 패널(CPU/RAM/GPU/디스크/네트워크/OS)을 프로세스 사이드바에 복원하고 상단 아이콘으로 토글합니다. 6가지 프로스트 글래스 테마(오로라, 서리, 옵시디언, 로즈, 오션, 민트)와 배경 스타일(테마/메시/그리드/단색/로컬 이미지)·색상·불투명도·흐림·어둡게 설정을 추가하고 `preferences.txt`에 저장합니다. AwAUI를 고정된 0.2.22 소스 서브모듈로 빌드하며, 가시 창 탐색 스트레스에서 탭 전환 렌더 중앙값이 약 32ms에서 약 14ms로 줄고 FPS가 상승하며 p99 프레임 간격이 감소했습니다.
- **v0.13.0 열·장치·시작 항목**: 어두운 테마 스크롤바를 얇고 테마 색상에 맞춘 트랙/썸으로 변경했습니다. 프로세스 표에 **I/O**(읽기+쓰기+기타 바이트/초)와 **네트워크**(비공개 ETW 커널 네트워크 세션으로 PID별 수신/송신 귀속) 열, 선택적 **핸들** 열을 추가했습니다. 성능 페이지 사이드바는 실제 물리 디스크와 네트워크 어댑터별로 묶여 각각 미니 차트와 상세 차트/정보를 제공합니다. 시작 항목 페이지는 Run 레지스트리, 시작 폴더 바로 가기, 패키지 앱 시작 작업(테스트 PC 17개)을 실제 아이콘·친화적 이름·게시자·정확한 위치·대상 누락 경고와 함께 표시합니다.
- **v0.12.1 UI 수정 및 성능**: 성능 페이지 하단 통계가 카드 전체 폭을 채우도록 개선했습니다. CPU 페이지에는 디스크(읽기/쓰기)와 네트워크(수신/송신) 섹션이 각각 추가되고, 메모리/디스크/네트워크/GPU 통계는 잘림 없이 전체 폭으로 표시됩니다. 왼쪽 장치 목록 라벨은 디스크/네트워크로 단순화했습니다. History chunk 쿼리, 저할당 ProcessViewLogic 애플리케이션 행, 더 작아진 NativeAOT 패키지(~14.9MB → ~13.2MB)를 포함합니다.
- **v0.12.0 프로세스 검사기**: 프로세스 상세 패널에 핸들(Handles)과 지문(Fingerprint) 탭을 추가했습니다. 핸들 열거는 객체 유형과 안전한 이름을 요청 시에만 확인하고, 지문은 SHA-256과 Authenticode 메타데이터를 64개 항목의 유한 캐시와 함께 계산합니다. 두 경로 모두 주기적 샘플링과 무관하며 테스트와 `Awam.Bench` 검사기 벤치마크를 포함합니다.
- **v0.11.0 멀티 플랫폼 릴리스**: Windows NativeAOT(`Awam.exe`), macOS `.app`(arm64 / x64, NativeAOT), Linux x64(`Awam-linux-x64.tar.gz`, NativeAOT, `/proc` 실시간 샘플러)를 같은 태그에서 배포합니다. 모니터링 UI 재설계(미니 차트가 있는 지표 레일, 100행 초과 시 창 기반 가상화, 렌더 캐시 예산과 차트 지오메트리 캐시), 로그인 시 자동 시작, 시작 시 숨김, 숨김/최소화 시 백그라운드 저전력 샘플링(5초 이상), macOS 메뉴 막대 호버 추세 카드와 Dock 메뉴 막대 전용 모드, CPU 코어 클릭 시 단일 코어 차트를 추가했습니다. v0.10.1 Atom 피드 자동 업데이트(REST API 403 회피)를 유지합니다.
- **프로세스 페이지**: 앱 그룹화 및 상위/그룹 집계, 실제 exe 프로세스 아이콘, **13개 열**(기본 8개: 이름/PID/CPU/메모리/디스크 읽기/디스크 쓰기/**I/O**/**네트워크**; 선택적 커밋 메모리/GPU/스레드/**핸들**/우선순위), 정렬, 헤더 드래그 순서 변경, 오른쪽 가장자리 너비 조절, 열이 뷰포트를 넘을 때 가로 스크롤바를 지원합니다. 프로세스 I/O는 읽기+쓰기+기타의 합이며, 네트워크는 ETW 권한이 없을 때 0으로 안전하게 저하됩니다.
- **예측 가능한 너비 조절**: 너비 조절을 시작할 때 유연한 이름 열의 현재 렌더링 너비를 고정해 끄는 경계선만 이동하도록 했습니다. 포인터 캡처로 헤더 밖으로 드래그해도 자연스럽게 이어집니다.
- **프로세스 다중 선택·규칙·전역 단축키**: Ctrl/Shift+클릭으로 여러 프로세스나 범위를 선택하고 선택 바에서 종료, 낮음/보통/높음 우선순위, 효율 모드, 선택 해제를 실행합니다(Delete/Esc 지원). 우클릭 시작 규칙으로 실행 파일별 시작 우선순위/효율 모드를 로컬 `preferences.txt`에 저장하고 실시간 샘플링의 새 프로세스에 한 번 적용하며 설정에서 확인/삭제합니다. Windows 전역 `Ctrl+Alt+Esc`로 기본 창을 표시/숨깁니다.
- **v0.10.0 UI·메모리 수정**: 제목 표시줄에 항상 위 고정 버튼을 추가하고, 트레이 아이콘 `ICONINFO` 레이아웃을 수정해 초록 성능 막대 아이콘이 정상 표시되도록 했습니다. `TextAntialiasingMode.Auto`와 기본 소프트웨어 렌더러로 Windows ClearType 서브픽셀 텍스트를 사용하며(`--gpu`로 Direct3D 11 선택), 워크스테이션 비동시 GC·`RetainVM=false`·`ConserveMemory=5`로 상주 메모리를 낮췄습니다.
- **v0.10.1 자동 업데이트 403 수정**: 업데이트 확인은 기본적으로 GitHub Releases Atom 피드(`releases.atom`)를 읽어 비인증 REST API의 시간당 60회 제한과 공유 IP의 HTTP 403을 피합니다. REST API는 폴백으로만 유지하며, Atom 파서는 릴리스 태그·제목·일반 텍스트 노트·결정적 `Awam.exe` 다운로드 URL을 추출합니다.
- **UI 다듬기 및 C# 최적화**: 기본 창을 1280×840으로 키우고, 텍스트에 그레이스케일 안티앨리어싱과 투명도 전용 페이지 전환을 적용했으며, 서비스 / 시작 프로그램 / 연결 / 파일 테이블에도 드래그 순서 변경·오른쪽 가장자리 너비 조절·가로 스크롤을 추가했습니다. 샘플링 곡선은 페인트 무효화만으로 약 30fps 연속 스크롤되고, 기록 저장은 샘플당 22바이트(~30일 1Hz 약 57MB)로 압축되며 NativeAOT 단일 파일은 약 13.5MiB로 줄었습니다.
- **닫기 동작**: 기본적으로 메인 창을 닫으면 시스템 트레이로 최소화되며, 설정 → 닫기 동작에서 **바로 종료**로 전환할 수 있습니다. 트레이 메뉴의 종료는 항상 완전히 종료합니다.
- **트레이 호버 위젯**: 트레이 아이콘에 마우스를 올리면 macOS 위젯 + Linear 미니멀 스타일의 **Bento 그리드 미니 트렌드 카드**가 나타납니다. CPU, 메모리, GPU, 네트워크 타일은 부드러운 그라디언트 채움과 60초 실시간 스파크라인을 표시하고, 하단에는 디스크 읽기/쓰기를 보여 줍니다. 중국어 간체, English, 한국어 및 라이트/다크 테마를 지원합니다.
- **상단 언어 전환**: 메인 상단의 지구본 버튼(`中文` / `EN` / `한국어`)으로 언어를 순환 전환하며 선택이 저장됩니다.
- **macOS 및 Arc**: 업스트림 PR #1을 병합해 AwAUI 0.2.19 + AwA.Arc Primitives 0.1.9, Arc 디자인 컨트롤, macOS 네이티브 모니터링(Mach / libproc / clang 브리지)을 포함했고 생성된 스크린샷/바이너리는 더 이상 Git에 추적하지 않습니다. 패키지 버전은 이제 `Directory.Packages.props`에서 중앙 관리하며 AwAUI 0.2.19로 업그레이드되었습니다.
- **기타 기능**: 성능, 기록(30일 로컬 저널 + CSV 내보내기), 서비스, 시작 프로그램, 연결, 파일, 설정, 정보, 소프트웨어 업데이트 센터, 누수 힌트, 컨텍스트 메뉴, 진단 내보내기, NativeAOT 배포.
- **C# 15 스킬 및 저할당 최적화**: 저장소에 `.agents/skills/csharp-15`(`SKILL.md` + 참고 문서 8개)를 포함했습니다. C# 15 컬렉션 식 인자 `[with(capacity: …)]` / `[with(comparer), …]`로 빈번한 목록·집합을 미리 할당하고, PDH GPU 인스턴스 스캔에는 레이블 `continue`를 사용하며, 프로세스 필터링은 중간 `List<T>` 없이 결과 배열에 직접 기록합니다(`<LangVersion>15</LangVersion>`, `.editorconfig` IDE0410 안내 포함).
- **.NET 11 평가**: .NET 11에서 관리 코드 마이크로 벤치마크는 약 15–25% 향상되었지만 실제 네이티브 샘플링 경로에서는 안정적인 종단 간 이득이 없어 v0.8.0은 대상 프레임워크를 `net10.0-windows`로 유지하되 .NET 11 SDK / C# 15로 컴파일합니다.

## Argus 복제 검증 고지

- **Argus**는 [Ray-lea](https://github.com/Ray-lea)가 **Rust + GPUI Kit**로 개발한 최신 Windows 작업 관리자이며 **AGPL-3.0-or-later** 라이선스를 따릅니다: <https://github.com/Ray-lea/Argus>.
- **Awam**은 Argus의 공개된 제품 형태, 페이지 정보 구조, 상호작용 레이아웃만 참고해 독립적으로 구현했습니다. Argus의 Rust 소스, 아이콘, 이미지 리소스는 이 저장소에 포함되지 않았습니다. "Argus" 이름과 관련 링크는 복제 대상 설명과 감사 표시 용도로만 사용하며 모든 권리는 원저작자에게 있습니다. Argus 작성자께서 참조 방식을 조정하길 원하시면 Issue로 알려 주세요.

## 스크린샷

무헤드 프리뷰는 `tools/Awam.Preview`가 생성합니다(1600×1000, `HeadlessPlatform + SoftwareRenderBackend`, 결정적 데모 데이터, AwAUI 진단 **0 경고 / 0 오류**).

| 프로세스 페이지(기본 라이트 · 앱 아이콘 + 커밋 메모리) | 프로세스 페이지(앱 컨텍스트 메뉴) |
| --- | --- |
| ![프로세스 페이지 라이트](https://github.com/mrsealhh/awam/releases/download/v0.13.0/processes-light.png) | ![앱 컨텍스트 메뉴](https://github.com/mrsealhh/awam/releases/download/v0.13.0/processes-context.png) |

| 트레이 호버 미니 트렌드 카드(Bento Grid 미리보기) | 실제 데스크톱 · 트레이 호버 카드(NativeAOT 창) |
| --- | --- |
| ![트레이 호버 카드](https://github.com/mrsealhh/awam/releases/download/v0.13.0/tray-card.png) | ![데스크톱 트레이 호버 카드](https://github.com/mrsealhh/awam/releases/download/v0.13.0/desktop-tray-card.png) |

| 실제 데스크톱 · 좁은 창 가로 스크롤바 | 실제 데스크톱 · 데모 창 |
| --- | --- |
| ![가로 스크롤바](https://github.com/mrsealhh/awam/releases/download/v0.13.0/desktop-table-scroll.png) | ![데스크톱 데모](https://github.com/mrsealhh/awam/releases/download/v0.13.0/desktop-demo.png) |

| 한국어 설정 | 소프트웨어 업데이트 센터 |
| --- | --- |
| ![한국어 설정](https://github.com/mrsealhh/awam/releases/download/v0.13.0/settings-ko.png) | ![업데이트 센터](https://github.com/mrsealhh/awam/releases/download/v0.13.0/update-center.png) |

더 많은 무헤드 프리뷰(중국어 간체 / English / 한국어 23장)는 `scripts/render-screenshots.ps1`로 `artifacts/` 아래에 로컬 생성됩니다.

## 빠른 시작

### Windows

Windows 10 22H2+ / Windows 11 및 **.NET 11 SDK**가 필요합니다(C# 15; 대상 `net10.0-windows`, NativeAOT 지원).

```powershell
# 실시간 시스템 데이터(기본)
dotnet run --project src/Awam.App -c Release

# 24시간 합성 기록이 포함된 데모 데이터
dotnet run --project src/Awam.App -c Release -- --demo

# Apple Silicon Mac은 Metal이 기본입니다. 다른 환경은 --gpu로 전환할 수 있으며 --software가 우선합니다.
dotnet run --project src/Awam.App -c Release -- --gpu

# 로컬 기록 저장 비활성화
dotnet run --project src/Awam.App -c Release -- --no-history

# 시작 시 UI 언어 지정: zh | en | ko (zh-CN / en-US / ko-KR도 허용)
dotnet run --project src/Awam.App -c Release -- --lang ko
```

### macOS

.NET 10 SDK와 Xcode Command Line Tools(`xcode-select --install`)를 설치한 뒤 실행합니다.

```sh
dotnet run --project src/Awam.App -c Release -- --no-history
# 또는 런타임을 포함한 로컬 서명 .app 빌드
./scripts/package-macos.sh
open bin/osx-arm64/Awam.app
```

스크립트는 현재 Mac 아키텍처를 선택하며 Intel은 `bin/osx-x64/Awam.app`로 출력됩니다. Apple Silicon이 실기 검증 대상입니다. 로컬 서명은 개인용이며 공개 배포에는 Developer ID 서명과 Apple 공증이 필요합니다. macOS 업데이트 항목은 Windows 패키지를 내려받지 않고 릴리스 페이지를 엽니다.

### Linux

`Awam-linux-x64.tar.gz` 릴리스 자산은 x64용 단일 NativeAOT 바이너리이며 OpenGL ES 3를 지원하는 X11 또는 Wayland 데스크톱 세션이 필요합니다(주요 데스크톱 환경에 기본 포함):

```sh
tar -xzf Awam-linux-x64.tar.gz
./Awam --no-history
```

Linux 실시간 샘플링은 `/proc`를 직접 읽습니다(프로세스, 전체/코어별 CPU, 메모리, 디스크, 네트워크; GPU와 온도 센서 없음). 서비스·시작 프로그램·연결·파일 페이지는 Linux에서 지원되지 않음 안내를 표시합니다. 빌드: `dotnet publish src/Awam.App -c Release -r linux-x64 -p:AwamNativeAot=true`.

### 빌드, 테스트, 검증

```powershell
dotnet build src/Awam.App/Awam.App.csproj -c Release

# Release 테스트(132개)
dotnet test tests/Awam.Tests/Awam.Tests.csproj -c Release

# 원샷 검증: Release 빌드 → 테스트 → 성능 게이트 → 무헤드 스크린샷 23장
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify.ps1

# NativeAOT 단일 파일 배포(win-x64)
dotnet publish src/Awam.App/Awam.App.csproj -c Release -r win-x64 -p:AwamNativeAot=true -o artifacts/publish-aot
```

성능 게이트 예산: PDH 샘플당 ≤ 12 ms / 512 B, 네이티브 샘플러 프로세스당 ≤ 60 ms / 200 B(할당이 주 게이트이며 시간 예산은 CI 변동을 허용하기 위해 여유 있게 설정).

## 아키텍처와 데이터 흐름

- **Core (`src/Awam.Core`)**: 플랫폼 샘플러(`WindowsSystemSampler`, `MacSystemSampler`, 데모 샘플러), `MonitorEngine`, 불변 `MonitorSnapshot`, `HistoryStore` + 30일 `HistoryJournal`, `LeakTracker`, `ProcessCatalog`, 현지화, 포맷팅, 환경 설정, 의존성 없는 업데이트 클라이언트(WinHTTP + 경량 JSON 파서).
- **App (`src/Awam.App`)**: AwAUI code-first 컴포넌트(`Shell`, 페이지, 대화상자, 차트, 트레이 카드/호스트), 순수 `State<T>` 스토어, 가상화 프로세스 테이블, 자체 차트 렌더러(`DrawingSurface`), `WindowsTraySurface` 호버 지원, 단일 인스턴스 가드, 앱 아이콘 파이프라인.
- **크로스 플랫폼**: `Directory.Build.props`가 대상 프레임워크를 선택하고, `Awam.Core/MacOS/Native.m`이 macOS에서 clang으로 `libawam.dylib`로 컴파일되어 Mach / libproc / 네트워크 인터페이스 / 아이콘 읽기를 래핑합니다.
- **ArcDesign**: 데스크톱, 무헤드 프리뷰, 테스트의 테마·밀도·컨트롤·모션을 통일하며 "동작 줄이기" 설정으로 Arc 전환 효과를 끕니다.
- **무헤드 도구**: `tools/Awam.Preview`는 결정적 스크린샷을 렌더링하고, `tools/Awam.Bench`는 샘플러/할당을 측정하며, `tests/Awam.Tests`는 핵심 로직, 실제 이벤트 수준 UI 상호작용, 렌더링 스모크 테스트, 트레이/단일 인스턴스 동작을 검증합니다.

## 프로젝트 구조

```text
src/Awam.Core/        샘플링, 기록 저널, 누수 감지, 카탈로그, 현지화, 업데이트
src/Awam.App/         순수 C# AwAUI UI, 페이지, 차트, 트레이 아이콘/카드, 타이틀 바, 설정
src/Awam.Core/MacOS/  Mach/libproc/네트워크/아이콘용 Objective-C 네이티브 브리지
tests/Awam.Tests/     xUnit 테스트 + 무헤드 세션 헬퍼 + 이벤트 수준 UI 테스트
tools/Awam.Preview/   결정적 무헤드 스크린샷 렌더러
tools/Awam.Bench/     성능 프로브 / 할당 벤치마크
scripts/              verify, 성능 게이트, 스크린샷 렌더러, macOS 패키징
```

## 검증 결과(v0.13.0)

| 항목 | 결과 |
| --- | --- |
| 자동 테스트 | Release와 Debug 모두 **132 / 132 통과**(I/O·네트워크·핸들 정렬/집계, 장치 기록, PDH 장치 배열, ETW 샘플러 안전성, 세 가지 시작 항목 소스와 메타데이터, 열 선택기/성능 그룹화 테스트 포함) |
| 현지화 감사 | 3개 언어 `LocalizationTests` 통과, `MissingKeys` 비어 있음(시작 위치/힌트/오류, I/O, 네트워크, 핸들, 그룹 사이드바, 대상 누락/앱 관리 문구 번역 추가) |
| `scripts/verify.ps1` | 종료 코드 0; Release 빌드 경고 0 오류 0; 성능 게이트 PASSED(PDH **2.92ms/0B** 샘플, 네이티브 **12.19ms/137.4B** 프로세스, **576개** 프로세스); 무헤드 스크린샷 **23장** 모두 `warnings=0, errors=0` |
| NativeAOT(win-x64) | `artifacts/publish-aot/Awam.exe` — **13,450,752바이트(약 12.8MiB)**, 버전 0.13.0.0; v0.12.1 대비 **+289,280B / +2.2%**에 불과(시작 항목 AppxManifest 스캐너를 내장 소형 토크나이저로 구현해 `System.Xml.Linq`의 약 3.7MB 증가 회피) |
| 새 샘플링 비용 | PDH 디스크/어댑터별 와일드카드 파싱은 **0B/샘플** 유지(2.92–3.51ms, 예산 12ms); 네이티브 샘플링은 프로세스당 double 3개와 소형 장치 배열로 **112.6 → 137.4B/프로세스**(+24.8B, 예산 200B); ETW는 별도 저우선순위 스레드에서 256개 이벤트/버퍼 단위로 배치 후 샘플 틱마다 공유 맵만 비웁니다. 실시간 프로브에서 첫 버퍼 이후 12개 PID에 수신/송신 트래픽이 귀속됨 |
| 실제 데이터 확인 | 시작 항목 **17개**(Run 13 + 시작 폴더 `EmEditor.lnk` + 패키지 작업 3: 터미널/ChatGPT/Intel Graphics; 위치·게시자·아이콘·AutoGLM 대상 누락 표시 확인); 성능 레일은 물리 디스크 2개와 활성 어댑터 1개 표시(목록이 비면 합계 항목 유지) |
| 멀티 플랫폼 릴리스 | `Awam-macos-arm64.zip`, `Awam-macos-x64.zip`(NativeAOT `.app`)와 `Awam-linux-x64.tar.gz`(NativeAOT 단일 바이너리)를 `platforms` 워크플로가 빌드해 v0.13.0 릴리스에 첨부 |

### v0.12.1 검증 요약

- 테스트 127/127 통과; `verify.ps1` 성능 게이트 PDH 2.69ms/0B, 네이티브 11.12ms/112.6B/프로세스(569개); 스크린샷 23장 경고 0 오류 0; NativeAOT 13,161,472바이트, 버전 0.12.1.0.

## 로드맵

전체 개발 이력과 상세 최적화 보고서는 중국어 [README.md](README.md)를, Argus 항목별 기능 비교와 C# 저메모리/소형 패키지 계획은 [`docs/ARGUS_COMPARISON.md`](docs/ARGUS_COMPARISON.md)를 참고하세요. 가까운 목표는 핫 패스 샘플링 오버헤드 절감, Windows/macOS 하드웨어 센서 동등성 강화, 프로세스/서비스 작업 확장, 패키징 품질 개선입니다.

## 라이선스 및 감사

- **Awam 소스 코드**: MIT, [LICENSE](LICENSE) 참고.
- **Argus**: [Ray-lea/Argus](https://github.com/Ray-lea/Argus), Rust + GPUI Kit, AGPL-3.0-or-later — 독립 복제 대상이며 제휴 관계가 없습니다.
- **AwAUI**: <https://awaui.com/> · 문서 <https://awaui.com/docs/build-with-ai> · <https://awaui.com/llms.txt>.
- **AwA.Arc**: <https://awaui.com/arc/llms.txt>.
- 프로젝트에 사용된 NuGet 패키지와 아이콘은 각 제공자(AwAUI, xUnit, Lucide 등)가 제공하며, 프로세스 아이콘은 Windows Shell API를 통해 로컬 실행 파일에서 읽습니다.
