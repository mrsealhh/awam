# Awam · Awa Task Manager

[简体中文](README.md) | [English](README.en.md) | **한국어**

> C#과 AwAUI로 만든 빠르고 세련된 네이티브 데스크톱 작업 관리자 — Windows, macOS, Linux를 위한 가볍고 아름다운 도구입니다.

[![Release](https://img.shields.io/github/v/release/mrsealhh/awam?display_name=tag&color=2ea44f)](https://github.com/mrsealhh/awam/releases)
[![CI](https://github.com/mrsealhh/awam/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/mrsealhh/awam/actions/workflows/ci.yml)
[![License: MITNC-1.0](https://img.shields.io/badge/License-MITNC--1.0-red.svg)](LICENSE)
![Platform](https://img.shields.io/badge/platform-Windows%20%7C%20macOS%20%7C%20Linux-0078D4)

![기본 밝은 테마의 Awam 프로세스 페이지](https://github.com/mrsealhh/awam/releases/download/v0.25.1/processes-light.png)

## 왜 Awam일까요

- **네이티브 경량**: C# 15 + 순수 code-first AwAUI 인터페이스, NativeAOT 단일 실행 파일 / 앱 번들로 오프라인에서도 바로 실행됩니다.
- **전문가용 프로세스 관리**: 13개 선택 열, 앱 그룹화, 실제 exe 아이콘, 드래그 순서 변경·너비 조절(레이아웃 저장), 다중 선택 일괄 종료/우선순위/효율 모드/선택 항목 복사, 시작 규칙과 탐색기 다시 시작; 로컬 하드웨어 패널에서 CPU 코어/스레드, 메모리 속도/슬롯/규격, 디스크 브랜드·모델과 SSD/HDD + SATA/NVMe 유형, 모든 GPU와 VRAM을 확인할 수 있습니다.
- **성능과 기록**: CPU / 메모리 / GPU / 디스크 / 네트워크 실시간 모니터링, 동적 CPU 주파수, 주 외장 GPU 자동 선택, Argus와 동일한 GPU 온도(WDDM D3DKMT)·NVIDIA 보드 전력(NVML + PCI 매칭), GPU별 보기; NVMe / ATA 디스크 건강도·온도·전원 켜짐 시간·누적 쓰기를 사용 가능할 때 표시; 기록 페이지 실시간 갱신과 CPU/실행 시간 순위, 30일 로컬 기록과 CSV 내보내기.
- **데스크톱 경험**: 기본 가로 스크롤바 없는 화면 맞춤 열 너비, 부드러운 캡슐형 상단 탭, 메모리 상위 3개 앱을 표시하는 Bento 트레이 호버 카드, 데스크톱 위젯, 6가지 프로스트 글래스 테마, 라이트/다크 테마, 7개 UI 언어(简体中文 / 繁體中文 / English / 日本語 / 한국어 / Deutsch / Español), 85%–130% UI 글꼴 크기 설정; 사용자 지정 전역 표시/숨김 및 두 번 누르기 빠른 열기 단축키, Windows 개인 설정 강조 색 따르기, 선택적 Windows 11 Mica 배경; Ctrl+Alt+Esc, Shift+Space 및 창 내 단축키가 작업 관리자 교체 없이 동작합니다.
- **시스템 진단**: 새 작업 실행(표준 권한 / UAC 관리자 / SYSTEM / TrustedInstaller / 다른 사용자 자격 증명 프롬프트), Argus 스타일 서비스 우클릭 메뉴(시작/중지/다시 시작, 시작 유형, 복구 정책 프리셋과 고급 사용자 지정, 프로세스로 이동, 파일 위치 열기, 복사, 삭제)와 상세 패널, 체크박스 시작 항목과 우클릭 메뉴(비시스템 예약 작업 XML 열거, 사용/사용 안 함, 삭제 포함), 연결 우클릭 메뉴(프로세스로 이동, 프로세스 종료, 연결 끊기, 주소 복사), 프로세스 상세의 포트/파일 탭, 파일/폴더 재귀 검색(창 아무 곳에나 끌어다 놓기, 최대 512개 파일 / 8단계), **Restart Manager + 사용자 모드 핸들 검사**(공유 열기 및 디렉터리 핸들), 핸들·파일 지문, 메모리 누수 힌트, Windows 작업 관리자 교체 옵션, 업데이트 패키지 Authenticode 서명 검증(잘못된/신뢰할 수 없는 서명 거부, 서명되지 않은 패키지는 2차 확인 필요), 그리고 `--mcp`를 명시적으로 전달할 때만 시작되는 로컬 읽기 전용 MCP 서버(stdio JSON-RPC, 읽기 전용 도구 13개, 기본 꺼짐, 수신 포트 없음, 수정 작업 없음).
- **액세서리 모드**: 검은 테두리 없는 고해상도 투명 프레임 데스크톱 펫, 다중 모니터 자유 이동과 화면 밖으로 나가지 않는 드래그, 사용자 지정 이미지 가져오기와 AI 프롬프트, AI 임계값 백그라운드 분석; 설정과 액세서리 페이지를 카드형 워크벤치로 통일했습니다.

## 다운로드

**[Releases](https://github.com/mrsealhh/awam/releases/latest)** 에서 최신 버전을 받을 수 있습니다:

| 플랫폼 | 배포 파일 | 비고 |
| --- | --- | --- |
| Windows 10 22H2+ / 11 (x64) | [`Awam.exe`](https://github.com/mrsealhh/awam/releases/latest/download/Awam.exe) | 설치 없는 단일 파일 |
| Windows 설치 프로그램(x64) | [`Awam-Setup.exe`](https://github.com/mrsealhh/awam/releases/latest/download/Awam-Setup.exe) | Inno Setup 설치 프로그램: 사용자별 설치, 시작 메뉴/선택적 바탕 화면 바로 가기, 제거 항목 |
| Windows 11 ARM64(미리보기) | [`Awam-win-arm64.exe`](https://github.com/mrsealhh/awam/releases/latest/download/Awam-win-arm64.exe) | NativeAOT 미리보기 빌드, x64와 동일한 기능 |
| Linux x64 | [`Awam-linux-x64.tar.gz`](https://github.com/mrsealhh/awam/releases/latest/download/Awam-linux-x64.tar.gz) | X11 / Wayland + OpenGL ES 3 |
| macOS Apple Silicon | [`Awam-macos-arm64.zip`](https://github.com/mrsealhh/awam/releases/latest/download/Awam-macos-arm64.zip) | 실기 검증 플랫폼 |
| macOS Intel | [`Awam-macos-x64.zip`](https://github.com/mrsealhh/awam/releases/latest/download/Awam-macos-x64.zip) | 로컬 임시 서명 |

> Windows가 가장 완전한 기능을 제공합니다. Linux는 `/proc`를 직접 읽으며(GPU·온도 없음, 서비스 / 시작 항목 / 연결 / 파일 페이지는 지원 안내만 표시) macOS 공개 배포에는 Developer ID 서명과 Apple 공증이 필요합니다.

## 스크린샷

| 성능 모니터링 | 프로세스 페이지(다크 테마) |
| --- | --- |
| ![성능 모니터링](https://github.com/mrsealhh/awam/releases/download/v0.25.1/performance-cpu.png) | ![다크 테마](https://github.com/mrsealhh/awam/releases/download/v0.25.1/processes-dark.png) |

| 액세서리 센터(v0.25.1) | 설정 페이지(v0.25.1 카드형 새 디자인) |
| --- | --- |
| ![액세서리 센터](https://github.com/mrsealhh/awam/releases/download/v0.25.1/plugins.png) | ![설정 페이지](https://github.com/mrsealhh/awam/releases/download/v0.25.1/settings.png) |

| 투명 애니메이션 데스크톱 펫 | Bento 트레이 호버 카드 |
| --- | --- |
| ![데스크톱 펫](https://github.com/mrsealhh/awam/releases/download/v0.25.1/plugin-pet.png) | ![트레이 카드](https://github.com/mrsealhh/awam/releases/download/v0.25.1/tray-card.png) |

스크린샷 50장은 [v0.25.1 Release](https://github.com/mrsealhh/awam/releases/tag/v0.25.1)에서 모두 확인할 수 있습니다.

## 빠른 시작

### 배포 파일 실행

- **Windows**: `Awam-Setup.exe`로 설치하거나 휴대용 `Awam.exe`를 두 번 클릭합니다. 또는 `powershell -ExecutionPolicy Bypass -File scripts\install.ps1 -Source <Awam.exe 경로>`로 현재 사용자 디렉터리에 설치하고 시작 메뉴 바로 가기와 제거 등록을 추가할 수 있습니다(`-Uninstall`로 제거).
- **Linux**: `tar -xzf Awam-linux-x64.tar.gz && ./Awam`.
- **macOS**: `.zip` 압축을 풀고 `Awam.app`을 엽니다.
- **읽기 전용 MCP(선택)**: `Awam.exe --mcp`를 명시적으로 실행하면 stdio에서 한 줄 JSON-RPC 읽기 전용 서비스를 제공합니다. 총 13개 도구(기록 지표/시리즈/이벤트/시점 조회 포함)이며 경로·계정·명령줄 인수·원격 주소는 기본적으로 마스킹되고 `includeSensitive: true`일 때만 원본을 반환합니다. 기본 UI 실행에서는 시작되지 않으며 네트워크 포트를 수신하지 않습니다.

### 소스에서 실행

**.NET 11 SDK**(C# 15, 대상 프레임워크 `net10.0`)가 필요하며, macOS에서는 Xcode Command Line Tools(`xcode-select --install`)도 설치해야 합니다.

```sh
git clone https://github.com/mrsealhh/awam.git
cd awam
dotnet run --project src/Awam.App -c Release -- --demo
```

주요 옵션: `--demo` 데모 데이터 · `--lang zh|en|ko` UI 언어 · `--gpu` D3D11 활성화 · `--software` 소프트웨어 렌더링 강제 · `--no-history` 로컬 기록 저장 안 함.

### 빌드 및 검증

```powershell
dotnet build src/Awam.App/Awam.App.csproj -c Release
dotnet test tests/Awam.Tests/Awam.Tests.csproj -c Release
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify.ps1
dotnet publish src/Awam.App/Awam.App.csproj -c Release -r win-x64 -p:PublishAot=true -o artifacts/publish-aot
```

- macOS 패키징: `./scripts/package-macos.sh`
- Linux 게시: `dotnet publish src/Awam.App -c Release -r linux-x64 -p:PublishAot=true`
- 현재 품질 기준: Release / Debug **450 / 450 테스트 통과**, 경고 0 오류 0; `scripts/verify.ps1`이 할당 예산 게이트와 **무헤드 스크린샷 50장**(모두 경고 0 오류 0)을 함께 검증합니다.

## 기술 스택과 프로젝트 구조

`C# 15` · `.NET 10` · `AwAUI 0.2.22` · `AwA.Arc 0.1.9` · `NativeAOT` · `xUnit`

```text
src/Awam.Core/        샘플링, 기록 저널, 누수 감지, 카탈로그, 현지화, 업데이트
src/Awam.App/         순수 C# AwAUI UI, 테마, 차트, 트레이 카드, 액세서리 펫
src/Awam.Core/MacOS/  Objective-C 네이티브 브리지(Mach / libproc / 네트워크 / 아이콘)
tests/Awam.Tests/     xUnit 핵심 테스트 + 이벤트 수준 UI 테스트
tools/Awam.Preview/   결정적 무헤드 스크린샷 렌더러
tools/Awam.Bench/     성능 프로브 및 할당 벤치마크
scripts/              verify / 스크린샷 / 성능 게이트 / macOS 패키징
```

## 고지 및 감사

Awam은 [Argus](https://github.com/Ray-lea/Argus)의 공개된 제품 형태와 상호작용을 참고해 독립적으로 구현한 C# / AwAUI 프로젝트이며 Argus 또는 AwAUI 팀과 제휴 관계가 없습니다. Argus의 Rust 소스, 아이콘, 이미지 리소스는 포함하지 않았습니다. Argus는 AGPL-3.0-or-later를 따르며, Awam은 [MITNC-1.0(MIT + NO CLAUDE) 라이선스](LICENSE)를 따릅니다. MIT 스타일 권한이지만 Anthropic 및 계열사와 Claude 관련 시스템을 제외합니다(source-available, OSI 오픈 소스 아님).

- UI 프레임워크: [AwAUI](https://awaui.com/) · [AwA.Arc](https://awaui.com/arc/llms.txt) · 아이콘: Lucide 및 프로젝트 자체 제작 SVG
- 펫 애니메이션 에셋: MIT 라이선스, [`LICENSE.txt`](src/Awam.App/Assets/Pet/Anims/LICENSE.txt) 및 [`NOTICE.txt`](src/Awam.App/Assets/Pet/Anims/NOTICE.txt) 참고
- 더 읽기: [Argus 비교 보고서](docs/ARGUS_COMPARISON.md) · [PerfProbe 스트레스 리뷰](docs/PERF_PROBE_STRESS_REVIEW.md) · [전체 릴리스 노트](https://github.com/mrsealhh/awam/releases)
