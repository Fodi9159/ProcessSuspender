@echo off
setlocal
rem Builds the app sources plus tests/TaskbarHitTests.cs into a console exe and runs it.
set "ROOT=%~dp0.."
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
    echo csc.exe not found. Please install .NET Framework 4.x.
    exit /b 1
)
set "UA=%WINDIR%\Microsoft.NET\assembly\GAC_MSIL\UIAutomationClient\v4.0_4.0.0.0__31bf3856ad364e35\UIAutomationClient.dll"
set "UAT=%WINDIR%\Microsoft.NET\assembly\GAC_MSIL\UIAutomationTypes\v4.0_4.0.0.0__31bf3856ad364e35\UIAutomationTypes.dll"
set "WB=%WINDIR%\Microsoft.NET\assembly\GAC_MSIL\WindowsBase\v4.0_4.0.0.0__31bf3856ad364e35\WindowsBase.dll"
set "TMPOUT=%TEMP%\ProcessSuspender_tests.exe"
pushd "%ROOT%"
"%CSC%" /nologo /target:exe /optimize+ /main:ProcessSuspenderTests.TestRunner /out:"%TMPOUT%" /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:"%UA%" /r:"%UAT%" /r:"%WB%" ProcessSuspender.cs Settings.cs TrayApp.cs SettingsForm.cs Hotkeys.cs InputHook.cs Toast.cs Theme.cs tests\TaskbarHitTests.cs
if errorlevel 1 (
    popd
    echo Test build FAILED
    exit /b 1
)
popd
"%TMPOUT%"
exit /b %errorlevel%
