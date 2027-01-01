$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$package="Windows-Desktop-Drawer-0.0.2.msi"
$output="Windows-Desktop-Drawer-Setup-0.0.2.exe"
$hash=(Get-FileHash $package).Hash
('static class Expected {public const string Hash="'+$hash+'";}') | Set-Content Expected.cs -Encoding ASCII
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /optimize+ /win32icon:Drawer.ico "/resource:$package,payload.msi" "/out:$output" Setup.cs Expected.cs
if($LASTEXITCODE){throw "Installer build failed"}
$sha=(Get-FileHash $output).Hash
"$sha  $output" | Set-Content SHA256SUMS.txt -Encoding ASCII

