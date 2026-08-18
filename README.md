# LazyAssist - Visual Studio Productivity Extension

Visual Studio Assist 스타일의 C/C++ 및 C# 개발 생산성 향상 확장 플러그인(VSIX)입니다.  
고성능 심볼 인덱싱 및 로컬 SQLite 데이터베이스를 기반으로 빠른 소스 코드 탐색과 파일 전환 기능을 제공합니다.

---

## 🚀 주요 기능 (Features)

1. **Header <-> CPP 페어 파일 신속 전환 (`Alt + O`)**
   - 동일 이름의 `.h`/`.hpp` <-> `.cpp`/`.c` 파일 간 탐색
   - `include/`, `src/` 등 상대 경로 구조 자동 탐색 및 이동

2. **정의로 이동 (Go to Definition, `Alt + G`)**
   - C/C++ 및 C# 코드 내 함수, 메서드, 클래스, 구조체, 프로퍼티, 매크로의 정의 위치로 이동
   - 편집기 우클릭 컨텍스트 메뉴에서도 지원

3. **구현으로 이동 (Go to Implementation, `Alt + I`)**
   - C# 인터페이스(`interface`) 및 추상 메서드의 실제 구현체(`class` 내 메서드 정의)로 즉시 이동

4. **비동기 백그라운드 스레드 DB 인덱싱 (Non-blocking Async Indexing)**
   - 파일 저장(`Ctrl + S`) 및 솔루션 로드 시 UI 스레드 메인 렌더링을 방해하지 않고 **별도 백그라운드 큐 스레드**에서 파싱 및 DB 입출력 수행

5. **실시간 프로파일링 & 성능 진단 (Profiling Metrics)**
   - 파싱 소요 시간(ms), 캐시 적중률(MD5 해시 스킵 카운트), 쿼리 응답 속도 및 인덱싱된 총 심볼 수 실시간 수집
   - Visual Studio 출력 창 (**Output > LazyAssist Diagnostics**)에서 프로파일링 로그 실시간 확인 가능

---

## ⌨️ 단축키 및 명령 (Shortcuts)

| 기능 | 단축키 | 메뉴 위치 |
| :--- | :--- | :--- |
| **Header <-> Source 전환** | `Alt + O` | Tools > LazyAssist: Toggle Header/CPP, 우클릭 메뉴 |
| **정의로 이동 (Go to Definition)** | `Alt + G` | Tools > LazyAssist: Go to Definition, 우클릭 메뉴 |
| **구현으로 이동 (Go to Implementation)** | `Alt + I` | Tools > LazyAssist: Go to Implementation, 우클릭 메뉴 |

---

## 🛠️ 설치 방법 (Installation Guide)

### 방법 1: VSIX 확장 파일로 직접 설치 (사용자 권장)

1. **VSIX 빌드**:
   - Visual Studio 2022에서 `LazyAssist.sln` 솔루션을 엽니다.
   - 상단 구성 메뉴를 **Release**로 변경한 후, `LazyAssist.VsExtension` 프로젝트를 마우스 우클릭하여 **[빌드]**를 선택합니다.
2. **설치 파일 위치 확인**:
   - 아래 경로에 생성된 `LazyAssist.VsExtension.vsix` 파일(또는 `.vsix` 패키지)을 확인합니다:
     ```text
     f:\projects\lazyassist\src\LazyAssist.VsExtension\bin\Release\net48\LazyAssist.VsExtension.vsix
     ```
3. **VSIX Installer 실행**:
   - 열려 있는 모든 Visual Studio 2022 인스턴스를 종료합니다.
   - `LazyAssist.VsExtension.vsix` 파일 탐색기에서 더블 클릭하여 **VSIX Installer**를 실행하고 **[Modify / Install]**을 클릭합니다.
4. **설치 완료 후 실행**:
   - Visual Studio 2022를 실행하면 메뉴 및 편집기 우클릭 메뉴에 LazyAssist 기능이 활성화됩니다.
5. **확장 활성화**: Visual Studio에서 **도구 > 확장 및 업데이트**(Extensions > Manage Extensions) 로 이동하여 **LazyAssist** 를 찾아 **활성화** 합니다.

---

### 방법 2: 개발 및 디버깅 모드로 실행 (개발자 권장)

1. Visual Studio 2022에서 `LazyAssist.sln`을 엽니다.
2. `LazyAssist.VsExtension` 프로젝트를 **[시작 프로젝트로 설정]**합니다.
3. `F5` 키를 누르면 **Visual Studio Experimental Instance** (디버깅용 가상 인스턴스)가 실행되어 바로 기능을 테스트할 수 있습니다.

---

## 📂 저장소 및 인덱스 구조

- **데이터베이스 위치**:  
  솔루션을 열면 솔루션 루트 경로에 `lazyassist.db` (SQLite 파일)가 자동 생성되어 모든 심볼 인덱스가 관리됩니다.
- **지원 파일 확장자**:  
  - C/C++: `.h`, `.hpp`, `.hxx`, `.hh`, `.inl`, `.cpp`, `.c`, `.cc`, `.cxx`
  - C#: `.cs`

---

## 🧪 테스트 실행 방법

```bash
# 전체 솔루션 단위 테스트 실행
dotnet test
```
