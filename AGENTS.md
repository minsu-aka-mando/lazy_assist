# LazyAssist - Visual Studio Plugin Project Guidelines

## Project Overview
Visual Studio Assist 스타일의 C/C++ 및 C# 개발 생산성 향상 Visual Studio Extension (VSIX) 프로젝트입니다.

## Naming Conventions
- 모든 소스 코드, 설정 및 테스트 파일명은 `la_` 접두어(Lazy Assist의 약자)를 사용합니다.

## Core Features (최소 기능 명세)
1. **Visual Studio Extension (VSIX)**
   - Visual Studio 2022 (64-bit) 호환 VSSDK 기반 C# 확장 플러그인.
2. **함수/메서드 정의 및 구현 DB 저장후 이동 (Symbol DB & Navigation)**
   - C/C++ (`.h`, `.hpp`, `.cpp`, `.c`) 및 C# (`.cs`) 소스 코드에서 함수/메서드 정의, 선언, 인터페이스, 클래스, 프로퍼티를 파싱하여 로컬 DB(SQLite)에 저장.
   - **정의로 이동 (Jump to Definition)**: `Alt + G` 또는 우클릭 메뉴
   - **구현으로 이동 (Jump to Implementation)**: `Alt + I` 또는 우클릭 메뉴
3. **백그라운드 스레드 증분 재분석 (Background Thread Incremental Re-analysis)**
   - 파일 저장/수정 이벤트 발생 시 **전용 백그라운드 큐 스레드(`BlockingCollection`)**를 이용하여 UI 멈춤 없이 멀티스레드로 자동 재분석 및 DB 동기화.
4. **프로파일링 & 진단 지표 (Profiling & Diagnostics Metrics)**
   - 총 파싱/검색 소요 시간, 평균 파싱 속도(ms), 캐시 적중률(MD5 해시 스킵 비율), 심볼 수 집계 및 Visual Studio 진단 출력 창(`LazyAssist Diagnostics`) 제공.
5. **Header / CPP 페어 전환 (Header <-> Source Toggle)**
   - 동일 이름/경로 패턴의 `.h`/`.hpp` 와 `.cpp`/`.c` 파일 간 신속 전환 (`Alt + O`).

## Architecture Guidelines
- **Parser & Indexer**: C++ 및 C# 소스 파일 파싱 및 심볼 추출 모듈 독립화 (`la_cpp_parser.cs`, `la_cs_parser.cs`, `la_symbol_indexer_service.cs`).
- **Background Async & Profiling**: `la_background_indexer_queue.cs`, `la_profiler_service.cs`.
- **Database**: SQLite 기반 파일 DB 구조 (`lazyassist.db`, `la_symbol_database.cs`).
- **VS Integration**: `la_package.cs`, `la_toggle_header_cpp_command.cs`, `la_go_to_definition_command.cs`, `la_go_to_implementation_command.cs`, `la_package.vsct` 연동.
