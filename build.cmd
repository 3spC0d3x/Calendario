@echo off
rem Compila bin\CalendarioApp.exe con el compilador de C# que trae Windows (.NET Framework 4).
setlocal
if "%SALIDA%"=="" set SALIDA=CalendarioApp.exe
cd /d "%~dp0"
if not exist bin mkdir bin
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /optimize+ /codepage:65001 ^
  /out:bin\%SALIDA% /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Xml.dll ^
  src\CalendarioApp.cs src\Sync.cs
if errorlevel 1 (echo ERROR al compilar & exit /b 1)
echo Compilado: bin\%SALIDA%
