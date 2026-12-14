@echo off
setlocal
pushd "%~dp0" || exit /b 1
set "fx=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%fx%\csc.exe" set "fx=%SystemRoot%\Microsoft.NET\Framework\v4.0.30319"
if not exist "bin" mkdir "bin"
"%fx%\csc.exe" /nologo /utf8output /codepage:65001 /target:winexe /platform:x86 /optimize+ ^
  /out:bin\NextThing.exe /win32manifest:app.manifest /win32icon:NextThing.ico ^
  /resource:Editor.xaml,NextThing.Editor.xaml /resource:Notes.xaml,NextThing.Notes.xaml /resource:NextThing.ico,NextThing.App.ico ^
  /reference:"%fx%\WPF\WindowsBase.dll","%fx%\WPF\PresentationCore.dll","%fx%\WPF\PresentationFramework.dll" ^
  /reference:System.Xaml.dll,System.Windows.Forms.dll,System.Drawing.dll,System.Xml.dll,System.Xml.Linq.dll,System.Core.dll ^
  Program.cs Preferences.cs Placement.cs CardFace.cs OverlayWindow.cs EditorPage.cs LoginStartup.cs TaskbarDock.cs TaskbarSurface.cs NotesWindow.cs NoteStore.cs
set "result=%errorlevel%"
popd
exit /b %result%
