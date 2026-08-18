@echo off
chcp 65001 > nul
echo ========================================================
echo   LazyAssist Release VSIX 빌드 스크립트
echo ========================================================
echo.

set "VSWHERE=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe"
if not exist "%VSWHERE%" (
    echo [ERROR] Visual Studio 설치 관리자(vswhere)를 찾을 수 없습니다.
    pause
    exit /b 1
)

for /f "usebackq tokens=*" %%i in (`"%VSWHERE%" -latest -requires Microsoft.Component.MSBuild -find MSBuild\**\Bin\MSBuild.exe`) do (
    set "MSBUILD=%%i"
)

if not exist "%MSBUILD%" (
    echo [ERROR] MSBuild.exe를 찾을 수 없습니다.
    pause
    exit /b 1
)

echo [1/3] MSBuild 발견: "%MSBUILD%"
echo [2/3] LazyAssist Release VSIX 빌드 중...
"%MSBUILD%" "%~dp0src\LazyAssist.VsExtension\LazyAssist.VsExtension.csproj" /t:Rebuild /p:Configuration=Release /p:DeployExtension=false /p:CreateVsixContainer=true
if %ERRORLEVEL% neq 0 (
    echo.
    echo [ERROR] 빌드 실패!
    pause
    exit /b %ERRORLEVEL%
)

echo.
echo [3/3] dist 폴더로 복사 중...
if not exist "%~dp0dist" mkdir "%~dp0dist"
copy /Y "%~dp0src\LazyAssist.VsExtension\bin\Release\net48\LazyAssist.VsExtension.vsix" "%~dp0dist\LazyAssist.vsix" > nul
copy /Y "%~dp0src\LazyAssist.VsExtension\bin\Release\net48\LazyAssist.VsExtension.vsix" "%~dp0dist\LazyAssist-v1.1.0.vsix" > nul

echo.
echo ========================================================
echo   빌드 완료!
echo   VSIX 파일 위치: "%~dp0dist\LazyAssist.vsix"
echo ========================================================
explorer "%~dp0dist"
