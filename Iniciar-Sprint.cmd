@echo off
setlocal
pushd "%~dp0" || exit /b 1
where dotnet >nul 2>&1
if errorlevel 1 (
    echo Instale o SDK .NET 10 x64, depois execute este arquivo novamente.
    pause
    exit /b 1
)
set "SprintDemo__OpenBrowser=true"
dotnet run --project ".\SistemaBancario.Api"
set "sprint_code=%errorlevel%"
popd
if not "%sprint_code%"=="0" pause
exit /b %sprint_code%
