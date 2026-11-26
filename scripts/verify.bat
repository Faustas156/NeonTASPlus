@echo off
rem Single verify gate: builds and tests every .sln/.slnx directly inside src\.
rem Exits 0 when clean (or when there is nothing to check yet), 1 on any failure.
rem Unity editor tests are intentionally NOT run here (they need the editor and take minutes).
setlocal EnableDelayedExpansion
cd /d "%~dp0.."

set "FOUND=0"
set "FAILED="
if exist "src\" (
  rem One pattern on purpose: on Windows "*.sln" also matches ".slnx", so listing both double-runs.
  for %%F in (src\*.sln*) do if not defined FAILED (
    set "FOUND=1"
    echo [verify] dotnet build "%%F"
    dotnet build "%%F" --nologo -v quiet
    if errorlevel 1 (
      set "FAILED=build of %%F"
    ) else (
      echo [verify] dotnet test "%%F"
      dotnet test "%%F" --no-build --nologo -v quiet
      if errorlevel 1 set "FAILED=tests in %%F"
    )
  )
)

rem Exit outside the loop block: "exit /b" inside a parenthesized block does not reliably reach the caller.
if defined FAILED goto :fail
if "!FOUND!"=="0" echo [skip] no .sln/.slnx in src\ yet - nothing to build or test
echo [verify] OK
exit /b 0

:fail
echo [verify] FAILED: !FAILED!
exit /b 1
