param([string]$OutFile)
$ErrorActionPreference='Stop'
$output = if ($OutFile) {
    $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutFile)
} else { Join-Path (Split-Path $PSScriptRoot -Parent) 'CodexSplashManager.exe' }
$framework=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
Push-Location -LiteralPath (Split-Path $PSScriptRoot -Parent)
try {
    & "$framework\csc.exe" /nologo /codepage:65001 /target:winexe /main:CodexSplash.ManagerApp /platform:x64 /optimize+ /warn:4 /nowarn:0649 "/lib:$framework\WPF" /r:WindowsBase.dll /r:PresentationCore.dll /r:PresentationFramework.dll /r:System.Xaml.dll /r:System.Web.Extensions.dll /win32manifest:src\app.manifest /win32icon:manager\manager.ico /resource:manager\Shell.xaml,Shell.xaml "/out:$output" manager\*.cs src\Config.cs src\Media.cs src\WindowsArgs.cs
    if($LASTEXITCODE -ne 0) { throw 'Manager compilation failed.' }
    Get-Item -LiteralPath $output | Select-Object FullName,Length,LastWriteTime
} finally { Pop-Location }
