param([switch]$Test)
Set-StrictMode -Version Latest
$ErrorActionPreference="Stop"
Push-Location -LiteralPath $PSScriptRoot
try {
 $net="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319";
$cc="$net\csc.exe";
$winmd="$env:WINDIR\system32\WinMetadata";
$refs=@("/r:$net\WPF\WindowsBase.dll","/r:$net\WPF\PresentationFramework.dll","/r:$net\WPF\PresentationCore.dll","/r:$net\System.Xaml.dll","/r:System.Drawing.dll","/r:System.Management.dll","/r:System.Net.Http.dll","/r:System.Web.Extensions.dll","/r:System.Windows.Forms.dll","/r:$net\System.Runtime.WindowsRuntime.dll","/r:$winmd\Windows.Networking.winmd","/r:$winmd\Windows.Foundation.winmd","/r:$winmd\Windows.Storage.winmd","/r:$winmd\Windows.System.winmd","/r:$winmd\Windows.Security.winmd","/r:$winmd\Windows.UI.winmd");
foreach($lib in @("System.Runtime","System.Runtime.InteropServices.WindowsRuntime","System.Threading.Tasks","System.Collections","System.Runtime.Extensions","System.ObjectModel")){$item=Get-ChildItem "$env:WINDIR\Microsoft.NET\assembly\GAC_MSIL\$lib\*\$lib.dll" -ErrorAction SilentlyContinue|Select-Object -First 1;
if($item){$refs+="/r:$($item.FullName)"}};

$refs+=@("/r:$net\WPF\UIAutomationTypes.dll","/r:$net\WPF\UIAutomationProvider.dll")
$flags=@('/nologo','/codepage:65001','/platform:x64','/optimize+','/warn:4')
$dir = Join-Path $PSScriptRoot 'build'
[IO.Directory]::CreateDirectory($dir) | Out-Null
if ($Test) {
    $file = Join-Path $dir 'Smoke.exe'
    $flags += '/target:exe','/main:QingChuang.Smoke','tests\Smoke.cs'
} else {
    $file = Join-Path $dir 'Qingchuang.exe'
    $flags += '/target:winexe'
}
& $cc "/out:$file" /win32manifest:src\app.manifest /win32icon:src\logo.ico /resource:src\cities.tsv,cities @refs @flags src\*.cs
if ($LASTEXITCODE) {throw 'Build failed'}
Copy-Item -LiteralPath 'src\app.config' -Destination "$file.config" -Force
if ($Test) {
    & $file $args
    if ($LASTEXITCODE) {throw 'Tests failed'}
}
} finally {Pop-Location}
