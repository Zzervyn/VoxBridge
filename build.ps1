param([switch]$Test,[switch]$Core,[string]$OutDir="bin")
$ErrorActionPreference="Stop"
Push-Location -LiteralPath $PSScriptRoot
try {
$fw=Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319'
$compiler=Join-Path $fw 'csc.exe'
$sha=@{
    'DWrite.dll'='E37DCA351CAB8789819CF6CAB818E159B03ABDE93B73D9CE4CD164C3D2203E6E'
    'force-proxy.dll'='4D0E65B7B482006B5B63E2FBE475EC8AC2D4973CFCEACB546C745F4ECF9E0532'
}
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$options=@('/nologo','/platform:x64','/optimize+','/warn:4','/warnaserror+','/codepage:65001','/utf8output','/langversion:5',
    '/r:System.Runtime.Serialization.dll','/r:System.Xml.dll','/r:System.dll','/r:System.Core.dll','/r:System.Security.dll','/r:System.Drawing.dll','/r:System.Windows.Forms.dll',
    '/r:System.Xaml.dll',"/r:$fw\WPF\PresentationFramework.dll","/r:$fw\WPF\PresentationCore.dll","/r:$fw\WPF\WindowsBase.dll")
foreach($language in 'en','ru','uk') {
    $options+="/res:Languages\$language.txt,Lang.$language"
}
foreach($name in $sha.Keys | Sort-Object) {
    $file=Join-Path 'Modules' $name
    if((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ne $sha[$name]){throw "Unexpected file: $name"}
    $options+="/res:$file,Payload.$name"
}
if($Test -or $Core){
    $options+=@('/target:exe','/main:VoxBridge.Checks',"/out:$OutDir\Checks.exe",'Tests\Checks.cs','Tests\Cases.cs','Tests\Features.cs','Tests\Updates.cs')
} else {
    $options+=@('/target:winexe','/main:VoxBridge.Program',"/out:$OutDir\VoxBridge.exe",'/win32manifest:app.manifest','/win32icon:VoxBridge.ico')
}
if($Core){
    $options+=@('Source\AssemblyInfo.cs','Source\Language.cs','Source\Clients.cs','Source\Network.cs','Source\Logic.cs','Source\Setup.cs','Source\Cache.cs','Source\Health.cs','Source\Happ.cs','Source\Channels.cs','Source\Diagnosis.cs','Source\Updates.cs')
} else {
    $options+=@('/res:Source\Main.xaml,Layout.xaml','/res:VoxBridge.ico,VoxBridge.ico','Source\*.cs','/define:WITH_UI')
    if($Test){$options+=@('Tests\Preview.cs','Tests\Flow.cs','Tests\Interruptions.cs','Tests\Release.cs')}
}
& $compiler @options
if($LASTEXITCODE -ne 0){throw 'Compilation failed'}
} finally { Pop-Location }
