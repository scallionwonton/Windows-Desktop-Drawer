$f="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
& "$f\csc.exe" /nologo /target:winexe /optimize+ /win32icon:Drawer.ico /resource:Drawer.ico /resource:preview.png,logo.png /out:DesktopDrawer.exe /r:"$f\WPF\WindowsBase.dll" /r:"$f\WPF\PresentationCore.dll" /r:"$f\WPF\PresentationFramework.dll" /r:System.Xaml.dll Drawer.cs


