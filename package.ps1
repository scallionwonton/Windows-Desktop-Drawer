$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
. .\build.ps1
if($LASTEXITCODE){throw "Build failed"}
$msi=Join-Path $PWD 'Windows-Desktop-Drawer-0.0.2.msi'
$installer=New-Object -ComObject WindowsInstaller.Installer
$db=$installer.OpenDatabase($msi,3)
function Invoke-Sql($sql){
 $view=$db.OpenView($sql)
 $view.Execute()
 $view.Close()
}
function Add-Row($table,$values){
 $v=$db.OpenView("SELECT * FROM $table")
 $v.Execute()
 $r=$installer.CreateRecord($values.Count)
 for($i=0;$i -lt $values.Count;$i++){
  $value=$values[$i]
  if($null -eq $value){continue}
  if($value -is [int]){$r.IntegerData($i+1)=$value}
  else{$r.StringData($i+1)=[string]$value}
 }
 $v.Modify(1,$r)
 $v.Close()
}
$info=$db.SummaryInformation(20)
$info.Property(1)=936
$info.Property(2)='Installation Database'
$info.Property(3)='Windows Desktop Drawer'
$info.Property(4)='scallionwonton'
$info.Property(7)='Intel;2052'
$info.Property(9)=[guid]::NewGuid().ToString('B').ToUpper()
$info.Property(14)=200
$info.Property(15)=10
$info.Persist()
"0$([char]9)936$([char]9)_ForceCodepage" | Set-Content _ForceCodepage.idt -Encoding ASCII
[IO.File]::WriteAllText("$PWD\_ForceCodepage.idt","`r`n`r`n936`t_ForceCodepage`r`n",[Text.Encoding]::ASCII)
$db.Import($PWD.Path,'_ForceCodepage.idt')
Invoke-Sql 'CREATE TABLE Property (`Property` CHAR(72) NOT NULL, `Value` CHAR(0) NOT NULL LOCALIZABLE PRIMARY KEY `Property`)'
$props=@{ProductName='Windows桌面抽屉';ProductVersion='0.0.2';Manufacturer='scallionwonton';ProductLanguage='2052';ProductCode='{52EBDC00-5A96-4C8E-881B-5DE9DE5F4922}';UpgradeCode='{FC395241-BBCB-4870-BA06-B2CC9F907177}';ARPURLINFOABOUT='https://github.com/scallionwonton/Windows-Desktop-Drawer';ARPNOMODIFY='1';INSTALLLEVEL='1'}
foreach($key in $props.Keys){Add-Row Property @($key,$props[$key])}
Invoke-Sql 'CREATE TABLE Directory (`Directory` CHAR(72) NOT NULL, `Directory_Parent` CHAR(72), `DefaultDir` CHAR(255) NOT NULL LOCALIZABLE PRIMARY KEY `Directory`)'
Add-Row Directory @('TARGETDIR',$null,'SourceDir')
foreach($folder in 'LocalAppDataFolder','ProgramMenuFolder','DesktopFolder'){Add-Row Directory @($folder,'TARGETDIR','.')}
Add-Row Directory @('INSTALLDIR','LocalAppDataFolder','DESKDRW|DesktopDrawer')
Invoke-Sql 'CREATE TABLE Component (`Component` CHAR(72) NOT NULL, `ComponentId` CHAR(38), `Directory_` CHAR(72) NOT NULL, `Attributes` SHORT NOT NULL, `Condition` CHAR(255), `KeyPath` CHAR(72) PRIMARY KEY `Component`)'
Add-Row Component @('App','{33994F84-B565-4281-8482-53703E75FEF7}','INSTALLDIR',0,$null,'DrawerExe')
Invoke-Sql 'CREATE TABLE Feature (`Feature` CHAR(38) NOT NULL, `Feature_Parent` CHAR(38), `Title` CHAR(64) LOCALIZABLE, `Description` CHAR(255) LOCALIZABLE, `Display` SHORT, `Level` SHORT NOT NULL, `Directory_` CHAR(72), `Attributes` SHORT NOT NULL PRIMARY KEY `Feature`)'
Add-Row Feature @('Main',$null,'Desktop Drawer',$null,1,1,'INSTALLDIR',0)
Invoke-Sql 'CREATE TABLE FeatureComponents (`Feature_` CHAR(38) NOT NULL, `Component_` CHAR(72) NOT NULL PRIMARY KEY `Feature_`, `Component_`)'
Add-Row FeatureComponents @('Main','App')
Invoke-Sql 'CREATE TABLE File (`File` CHAR(72) NOT NULL, `Component_` CHAR(72) NOT NULL, `FileName` CHAR(255) NOT NULL LOCALIZABLE, `FileSize` LONG NOT NULL, `Version` CHAR(72), `Language` CHAR(20), `Attributes` SHORT, `Sequence` SHORT NOT NULL PRIMARY KEY `File`)'
Add-Row File @('DrawerExe','App','DRAWER.EXE|DesktopDrawer.exe',[int](Get-Item DesktopDrawer.exe).Length,'0.0.2.0',$null,512,1)
Invoke-Sql 'CREATE TABLE Media (`DiskId` SHORT NOT NULL, `LastSequence` SHORT NOT NULL, `DiskPrompt` CHAR(64) LOCALIZABLE, `Cabinet` CHAR(255), `VolumeLabel` CHAR(32), `Source` CHAR(72) PRIMARY KEY `DiskId`)'
Add-Row Media @(1,1,$null,'#app.cab',$null,$null)
Copy-Item DesktopDrawer.exe DrawerExe -Force
makecab.exe DrawerExe app.cab
if($LASTEXITCODE){throw 'makecab failed'}
$v=$db.OpenView('SELECT * FROM `_Streams`')
$v.Execute()
$r=$installer.CreateRecord(2)
$r.StringData(1)='app.cab'
$r.SetStream(2,"$PWD\app.cab")
$v.Modify(1,$r)
$v.Close()
Invoke-Sql 'CREATE TABLE Shortcut (`Shortcut` CHAR(72) NOT NULL, `Directory_` CHAR(72) NOT NULL, `Name` CHAR(128) NOT NULL LOCALIZABLE, `Component_` CHAR(72) NOT NULL, `Target` CHAR(72) NOT NULL, `Arguments` CHAR(255), `Description` CHAR(255) LOCALIZABLE, `Hotkey` SHORT, `Icon_` CHAR(72), `IconIndex` SHORT, `ShowCmd` SHORT, `WkDir` CHAR(72) PRIMARY KEY `Shortcut`)'
foreach($folder in 'ProgramMenuFolder','DesktopFolder'){Add-Row Shortcut @("Link$folder",$folder,'DRAWER|Windows桌面抽屉','App','[#DrawerExe]',$null,'Windows桌面抽屉',$null,$null,$null,1,'INSTALLDIR')}
foreach($table in 'InstallExecuteSequence','AdminExecuteSequence'){
 Invoke-Sql ('CREATE TABLE '+$table+' (`Action` CHAR(72) NOT NULL, `Condition` CHAR(255), `Sequence` SHORT PRIMARY KEY `Action`)')
 $seq=100
 $actions='FindRelatedProducts CostInitialize FileCost CostFinalize InstallValidate InstallInitialize RemoveExistingProducts ProcessComponents UnpublishFeatures RemoveShortcuts RemoveFiles InstallFiles CreateShortcuts RegisterUser RegisterProduct PublishFeatures PublishProduct InstallFinalize'
 if($table -eq 'AdminExecuteSequence'){$actions='CostInitialize FileCost CostFinalize InstallValidate InstallInitialize InstallAdminPackage InstallFiles InstallFinalize'}
 foreach($action in $actions.Split(' ')){Add-Row $table @($action,$null,$seq);$seq+=100}
}
Invoke-Sql 'CREATE TABLE Upgrade (`UpgradeCode` CHAR(38) NOT NULL, `VersionMin` CHAR(20), `VersionMax` CHAR(20), `Language` CHAR(255), `Attributes` LONG NOT NULL, `Remove` CHAR(255), `ActionProperty` CHAR(72) NOT NULL PRIMARY KEY `UpgradeCode`, `VersionMin`, `VersionMax`, `Language`, `Attributes`)'
Add-Row Upgrade @($props.UpgradeCode,'0.0.0','0.0.2',$null,256,$null,'OLDERDRAWERS')
Add-Row Property @('SecureCustomProperties','OLDERDRAWERS')
$db.Commit()



