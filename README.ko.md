# Awam · Awa Task Manager

[简体中文](README.md) | [English](README.en.md) | **한국어**

> C#과 AwAUI로 만든 빠르고 세련된 네이티브 데스크톱 작업 관리자 — Windows, macOS, Linux를 위한 가볍고 아름다운 도구입니다.

[![Release](https://img.shields.io/github/v/release/mrsealhh/awam?display_name=tag&color=2ea44f)](https://github.com/mrsealhh/awam/releases)
[![CI](https://github.com/mrsealhh/awam/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/mrsealhh/awam/actions/workflows/ci.yml)
[![License: MITNC-1.0](https://img.shields.io/badge/License-MITNC--1.0-red.svg)](LICENSE)
![Platform](https://img.shields.io/badge/platform-Windows%20%7C%20macOS%20%7C%20Linux-0078D4)

![기본 밝은 테마의 Awam 프로세스 페이지](docs/images/processes-light.png)

Awam은 C# 15와 AwAUI로 만든 크로스 플랫폼 네이티브 작업 관리자입니다. 전문가용 프로세스 관리, 실시간 성능 모니터링과 기록, 하드웨어 및 시스템 진단, 데스크톱 액세서리, 선택적 읽기 전용 MCP 서버를 가볍고 오프라인에서도 바로 쓸 수 있는 하나의 앱에 담았습니다.

## 왜 Awam일까요

- **네이티브 경량**: 순수 code-first AwAUI 인터페이스를 NativeAOT 단일 실행 파일 / 앱 번들로 게시하며 오프라인에서도 바로 동작합니다. Windows, macOS, Linux를 지원합니다.
- **전문가용 프로세스 관리**: 13개 선택 열, 앱 그룹화, 실제 exe 아이콘, 드래그 순서 변경과 열 너비 저장, 다중 선택 일괄 작업, 시작 규칙, 탐색기 다시 시작.
- **실시간 성능과 기록**: CPU / 메모리 / GPU / 디스크 / 네트워크 모니터링, 동적 CPU 주파수, CPU·GPU 온도, 그래픽카드 전력, NVMe/ATA 건강도, 30일 로컬 기록과 CSV 내보내기.
- **하드웨어 및 시스템 진단**: CPU/메모리/디스크/GPU 하드웨어 패널, 서비스·시작 항목·연결·포트/파일 탭, 재귀 파일 검색과 Restart Manager + 핸들 검사, 누수 힌트, 작업 관리자 교체 옵션, 서명된 업데이트 검증, 원클릭 진단 내보내기.
- **7개 언어 데스크톱 경험**: 6가지 프로스트 글래스 테마, 라이트/다크 모드, 캡슐 탭, Bento 트레이 카드, 데스크톱 위젯, 전역 단축키, 85%–130% 글꼴 크기, Windows 11 Mica; UI는 简体中文 / 繁體中文 / English / 日本語 / 한국어 / Deutsch / Español을 지원합니다.
- **액세서리 모드**: 검은 테두리 없는 고해상도 투명 프레임 데스크톱 펫, 다중 모니터 이동과 화면 밖 방지 드래그, 사용자 지정 이미지 가져오기와 AI 프롬프트, AI 임계값 백그라운드 분석.
- **선택적 읽기 전용 MCP**: `--mcp`로 명시적으로 실행할 때만 13개 읽기 전용 도구(기록 지표 조회 포함)를 stdio JSON-RPC로 제공하며, 기본적으로 민감 정보를 마스킹하고 포트를 열지 않으며 시스템을 변경하지 않습니다.

## 다운로드

최신 버전 **v0.26.2** — **[GitHub Releases](https://github.com/mrsealhh/awam/releases/latest)** 에서 받으세요:

| 플랫폼 | 파일 | 비고 |
| --- | --- | --- |
| Windows 10 22H2+ / 11 (x64) | [`Awam-Setup.exe`](https://github.com/mrsealhh/awam/releases/latest/download/Awam-Setup.exe) | Inno Setup 설치 프로그램: 사용자별 설치, 시작 메뉴/선택적 바탕 화면 바로 가기, 제거 항목; 인앱 업데이트도 동일하게 사용 |
| Windows(브리지) | [`Awam.exe`](https://github.com/mrsealhh/awam/releases/latest/download/Awam.exe) | v0.25.2 자동 업데이트 호환을 위해 임시로 함께 제공되는 동일 버전 자산이며 구버전 사용자 이전 후 제거됩니다. 직접 실행도 가능 |

> Linux / macOS / Windows ARM64 빌드는 CI의 `platforms` 워크플로에서 생성됩니다. Windows가 가장 완전한 기능을 제공합니다. Linux는 `/proc`를 직접 읽으며(GPU·온도 없음, 서비스 / 시작 항목 / 연결 / 파일 페이지는 읽기 전용 안내만 표시) macOS 공개 배포에는 Developer ID 서명과 공증이 필요합니다.

## 빠른 시작

배포 파일 실행: Windows에서는 `Awam-Setup.exe`로 설치하거나 `Awam.exe`를 바로 실행하고, Linux에서는 압축을 풀고 `./Awam`을 실행하며, macOS에서는 `.zip`을 풀고 `Awam.app`을 엽니다.

소스에서 실행하려면 **.NET 11 SDK**(C# 15, 대상 프레임워크 `net10.0`)가 필요하며 macOS에서는 `xcode-select --install`도 실행해야 합니다:

```sh
git clone https://github.com/mrsealhh/awam.git
cd awam
dotnet run --project src/Awam.App -c Release -- --demo
```

주요 옵션: `--lang zh|en|ko` UI 언어 · `--gpu` / `--software` 렌더링 모드 · `--no-history` 로컬 기록 저장 안 함 · `--export-diagnostics` 진단 파일을 `%LOCALAPPDATA%\Awam\logs\`에 내보내기.

```powershell
dotnet build src/Awam.App/Awam.App.csproj -c Release
dotnet test tests/Awam.Tests/Awam.Tests.csproj -c Release
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify.ps1
dotnet publish src/Awam.App/Awam.App.csproj -c Release -r win-x64 -p:PublishAot=true -o artifacts/publish-aot
```

## 문서

- [플랫폼 지원 매트릭스](docs/PLATFORM_MATRIX.md) · [프로젝트 사이트](docs/index.html) · [기여 가이드](CONTRIBUTING.md) · [보안 정책](SECURITY.md)
- [Releases](https://github.com/mrsealhh/awam/releases) · 피드백은 [Issues](https://github.com/mrsealhh/awam/issues)로

## 라이선스 및 감사

Awam은 [Argus](https://github.com/Ray-lea/Argus)의 공개된 제품 형태와 상호작용을 참고해 독립적으로 구현한 C# / AwAUI 프로젝트이며 Argus 또는 AwAUI 팀과 제휴 관계가 없습니다. Argus의 Rust 소스, 아이콘, 이미지 리소스는 포함하지 않았습니다. Argus는 AGPL-3.0-or-later를 따르며, Awam은 [MITNC-1.0(MIT + NO CLAUDE) 라이선스](LICENSE)를 따릅니다. MIT 스타일 권한이지만 Anthropic 및 계열사와 Claude 관련 시스템을 제외합니다(source-available, OSI 오픈 소스 아님).

- UI 프레임워크: [AwAUI](https://awaui.com/) · [AwA.Arc](https://awaui.com/arc/llms.txt) · 아이콘: Lucide 및 프로젝트 자체 제작 SVG
- 펫 애니메이션 에셋: MIT 라이선스, [`LICENSE.txt`](src/Awam.App/Assets/Pet/Anims/LICENSE.txt) 및 [`NOTICE.txt`](src/Awam.App/Assets/Pet/Anims/NOTICE.txt) 참고
