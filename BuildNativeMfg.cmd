@echo off
setlocal
call "%ProgramFiles(x86)%\Microsoft Visual Studio\2022\BuildTools\VC\Auxiliary\Build\vcvars64.bat" >nul
if errorlevel 1 exit /b 1
cd /d "%~dp0"
if "%~2"=="" exit /b 2
set "XESS=%~f1\source\native\xess"
set "SDK=%~f2\inc"
set "SOURCE=%~dp0NativeMfg.cpp"
if not exist obj\native mkdir obj\native
cd /d obj\native
set "NATIVE=%XESS%\.."
set "MH=%NATIVE%\third_party\minhook\src"
copy /y "%XESS%\..\..\..\LICENSE" MFG-Unlocker-LICENSE.txt >nul || exit /b 1
copy /y "%NATIVE%\third_party\minhook\LICENSE.txt" MinHook-LICENSE.txt >nul || exit /b 1
cl /nologo /O2 /MT /c "%MH%\buffer.c" "%MH%\hook.c" "%MH%\trampoline.c" "%MH%\hde\hde64.c"
if errorlevel 1 exit /b 1
cl /nologo /std:c++20 /EHsc /O2 /MT /LD /DNOMINMAX /DUNICODE /D_UNICODE /DWIN32_LEAN_AND_MEAN /I"%XESS%" /I"%NATIVE%" /I"%SDK%\xess_fg" /I"%SDK%\xell" "%SOURCE%" "%XESS%\host_unlock.cpp" "%XESS%\sdk_pacing.cpp" buffer.obj hook.obj trampoline.obj hde64.obj user32.lib dxgi.lib bcrypt.lib /Fe:SeriesNativeMfg.dll /link /Brepro
exit /b %errorlevel%
