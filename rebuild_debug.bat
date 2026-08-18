@echo off
chcp 65001 > nul
echo ========================================================
echo   LazyAssist 빌드 및 Experimental Instance 캐시 초기화
echo ========================================================
echo.

echo [1/3] 기존 Experimental Instance 확장 캐시 정리 중...
powershell -Command "Get-ChildItem -Path \"$env:LOCALAPPDATA\Microsoft\VisualStudio\17.0_*Exp\Extensions\" -Recurse -Filter \"*LazyAssist*\" -ErrorAction SilentlyContinue | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue"
powershell -Command "Get-ChildItem -Path \"$env:LOCALAPPDATA\Microsoft\VisualStudio\17.0_*Exp\ComponentModelCache\" -ErrorAction SilentlyContinue | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue"

echo [2/3] Visual Studio 확장 빌드 파일 확인:
if exist "F:\projects\lazyassist\src\LazyAssist.VsExtension\bin\Debug\net48\LazyAssist.VsExtension.pkgdef" (
    echo   [OK] LazyAssist.VsExtension.pkgdef 정상 생성됨
) else (
    echo   [X] pkgdef 파일이 없습니다.
)

if exist "F:\projects\lazyassist\src\LazyAssist.VsExtension\bin\Debug\net48\LazyAssist.VsExtension.vsix" (
    echo   [OK] LazyAssist.VsExtension.vsix 정상 생성됨
) else (
    echo   [X] vsix 파일이 없습니다.
)

echo.
echo ========================================================
echo   완료! 이제 Visual Studio를 열고 실행하시면 됩니다:
echo     1. LazyAssist.slnx 열기
echo     2. 'LazyAssist.VsExtension'이 시작 프로젝트인지 확인
echo     3. F5 키를 눌러 디버깅 시작
echo ========================================================
pause
