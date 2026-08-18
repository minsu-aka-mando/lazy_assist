# LazyAssist 🚀

[![Visual Studio 2022](https://img.shields.io/badge/Visual%20Studio-2022%20%2F%20v17.0+-5C2D91.svg?logo=visualstudio)](https://visualstudio.microsoft.com/)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE)
[![Platform](https://img.shields.io/badge/Platform-Windows%20(x64)-blue.svg)]()

> **A high-performance, lightweight Visual Studio extension for C/C++ & C# featuring SQLite-backed instant symbol navigation, header/source toggling, and asynchronous background indexing.**  
> *(SQLite 기반의 초고속 심볼 탐색, 헤더/소스 즉시 전환, 멀티스레드 백그라운드 인덱싱을 제공하는 Visual Studio C/C++ & C# 개발 생산성 확장 플러그인)*

---

[English](#-english) | [한국어](#-한국어)

---

## 🌐 English

### ✨ Key Features

- **⚡ Instant Symbol Navigation & Jump**
  - **Go to Definition (`Alt + G`)**: Jump directly to function declarations, classes, structs, interfaces, and namespaces.
  - **Go to Implementation (`Alt + I`)**: Navigate straight to function bodies and concrete definitions.
  - **Scoped Symbol Support**: Intelligently handles C++ scope operators (`::`), resolving base classes (e.g., `CFormView::Dump`) and method chains (e.g., `CameraManager::Inst().Move()`).

- **🔄 Header / Source Toggle (`Alt + O`)**
  - Instantly switch between corresponding `.h`/`.hpp` and `.cpp`/`.c` files with a single keystroke.

- **🗂️ Per-Solution Isolated SQLite Database**
  - Automatically initializes and manages a dedicated `lazyassist.db` under each solution folder.
  - Includes automated schema version checking (`PRAGMA user_version`) and clean recreation upon upgrades.

- **🧵 Non-Blocking Dual-Priority Background Indexer**
  - **High-Priority Channel**: Automatically prioritizes active opened files and real-time edits (`1.5s` debounced).
  - **On-Demand Include Resolution**: Parses `#include <...>` / `#include "..."` directives to automatically discover and index external SDK headers (MFC, Windows SDK, third-party libraries).
  - **MD5 Content Hashing**: Skips unchanged files to eliminate redundant I/O and minimize CPU usage.

- **🎨 Clean Toolbar & Customizable Keybindings**
  - Dedicated modern 16x16 pixel-perfect icons on the Visual Studio toolbar.
  - Full integration with **Tools -> Options -> Environment -> Keyboard** via canonical command names (`LazyAssist.GoToDefinition`, `LazyAssist.GoToImplementation`, `LazyAssist.ToggleHeaderCpp`).

- **📊 Built-in Diagnostics & Profiling**
  - Real-time indexing duration, symbol counts, and query metrics logged directly to the `LazyAssist Diagnostics` output pane.

---

### ⌨️ Default Shortcuts

| Command | Default Shortcut | Description |
| :--- | :---: | :--- |
| **Go to Definition** | `Alt + G` | Jump to symbol declaration / class definition |
| **Go to Implementation** | `Alt + I` | Jump to function definition body |
| **Toggle Header/CPP** | `Alt + O` | Switch between header and implementation files |

*(All shortcuts can be customized in `Tools > Options > Environment > Keyboard`)*

---

### 🛠️ Installation & Build

#### Method 1: Direct Install from VSIX (Recommended)
1. Download or locate `LazyAssist.VsExtension.vsix` under the [`dist/`](dist/LazyAssist.VsExtension.vsix) directory:
   ```text
   dist\LazyAssist.VsExtension.vsix
   ```
2. Double-click the `.vsix` file to launch the **VSIX Installer**, then click **Install / Modify**.
3. Launch Visual Studio 2022+ to start using LazyAssist.

#### Method 2: Debug with Experimental Instance
1. Open `LazyAssist.slnx` or `LazyAssist.sln` in Visual Studio 2022+.
2. Set `LazyAssist.VsExtension` as the StartUp Project.
3. Press **`F5`** to launch the Visual Studio Experimental Instance.

---

### 🧪 Running Tests

```bash
dotnet test
```

---

## 🇰🇷 한국어

### ✨ 주요 기능

- **⚡ 초고속 심볼 탐색 및 정의/구현 이동**
  - **정의로 이동 (`Alt + G`)**: 함수 선언부, 클래스, 구조체, 인터페이스, 네임스페이스 위치로 즉시 점프합니다.
  - **구현으로 이동 (`Alt + I`)**: 실제 함수의 본문 코드(Body) 구현부로 곧바로 이동합니다.
  - **스코프 연산자(`::`) 지능형 인식**: `CFormView::Dump`와 같은 기저 클래스 호출이나 `CameraManager::Inst().Move()` 같은 체이닝 코드에서도 커서 위치를 정확히 판별하여 올바른 심볼로 이동합니다.

- **🔄 헤더 / 소스 파일 페어 즉시 전환 (`Alt + O`)**
  - 단축키 하나로 현재 파일과 매칭되는 `.h`/`.hpp` ↔ `.cpp`/`.c` 파일을 빠르게 전환합니다.

- **🗂️ 솔루션 폴더별 독립 SQLite DB 자동 관리**
  - 솔루션이 열릴 때 해당 솔루션 루트 디렉토리에 전용 `lazyassist.db`를 자동으로 생성하고 연결합니다.
  - 스키마 버전 검사(`PRAGMA user_version`)를 통해 DB 스키마가 변경되면 자동으로 클린 재생성하여 호환성 오류를 원천 차단합니다.

- **🧵 듀얼 우선순위 비차단 백그라운드 인덱서**
  - **우선순위 큐 (High-Priority Queue)**: 사용자가 에디터에서 열어둔 파일 및 실시간 수정 사항(1.5초 디바운싱)을 최우선으로 분석합니다.
  - **`#include` 전처리기 온디맨드 추적**: 소스 코드에서 인클루드하는 외부 SDK 헤더(MFC, Windows SDK, 외부 서드파티 라이브러리)를 자동 추적하여 솔루션 DB에 연쇄 인덱싱합니다.
  - **MD5 해시 캐시**: 변경되지 않은 파일은 파싱을 건너뛰어 CPU 점유율과 디스크 I/O를 최소화합니다.

- **🎨 깔끔한 툴바 아이콘 및 단축키 사용자 커스터마이징**
  - 16x16 전용 툴바 아이콘 제공 (도구 모음 텍스트 없는 깔끔한 아이콘 UI).
  - Visual Studio 표준 설정인 **`도구 -> 옵션 -> 환경 -> 키보드`**에서 `LazyAssist` 명령 검색 후 원하는 단축키로 자유롭게 재할당 가능.

- **📊 프로파일링 및 진단 출력 창**
  - Visual Studio 출력 창(**Output > LazyAssist Diagnostics**)을 통해 총 파싱 시간, 추출 심볼 수, 캐시 적중 여부를 실시간으로 모니터링할 수 있습니다.

---

### ⌨️ 기본 단축키

| 명령 | 기본 단축키 | 설명 |
| :--- | :---: | :--- |
| **Go to Definition** | `Alt + G` | 심볼 선언부 / 클래스 정의 위치로 이동 |
| **Go to Implementation** | `Alt + I` | 함수 구현부 본문(Body)으로 이동 |
| **Toggle Header/CPP** | `Alt + O` | 헤더 파일과 소스 파일 간 즉시 전환 |

*(모든 단축키는 Visual Studio `도구 > 옵션 > 환경 > 키보드` 메뉴에서 자유롭게 변경할 수 있습니다.)*

---

### 🛠️ 설치 및 사용 방법

#### 방법 1: VSIX 패키지로 즉시 설치 (사용자 권장)
1. [`dist/`](dist/LazyAssist.VsExtension.vsix) 폴더의 `LazyAssist.VsExtension.vsix` 파일을 더블 클릭합니다.
2. VSIX Installer에서 **설치(Modify / Install)** 버튼을 누릅니다.
3. Visual Studio 2022+를 실행하면 즉시 LazyAssist 기능이 활성화됩니다.

#### 방법 2: 개발자 디버그 모드 실행
1. Visual Studio 2022+에서 `LazyAssist.slnx`를 엽니다.
2. `LazyAssist.VsExtension`을 시작 프로젝트로 설정하고 **`F5`**를 누르면 실험 인스턴스가 실행됩니다.

---

## 🛠️ 기술 스택 (Tech Stack)

- **Target IDE**: Visual Studio 2022+ (64-bit VSSDK)
- **Languages & Frameworks**: C# (.NET Framework 4.8 / .NET Standard 2.0 / .NET 8.0)
- **Database**: SQLite (`Microsoft.Data.Sqlite`, `SQLitePCLRaw`)
- **Testing**: xUnit, FluentAssertions, Moq
