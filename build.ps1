param([string] $OutFile)
$ErrorActionPreference = 'Stop'
$destination = if ($OutFile) {
    $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutFile)
} else { Join-Path $PSScriptRoot 'codex-launch.exe' }
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
Push-Location -LiteralPath $PSScriptRoot
try {
    if (-not $OutFile) {
        & $compiler /nologo /codepage:65001 /target:exe /platform:x64 /optimize+ /warn:4 /out:codex-console.exe bridge\ConsoleMain.cs src\WindowsArgs.cs
        if ($LASTEXITCODE -ne 0) { throw 'Console bridge compilation failed.' }
    }
    & $compiler /nologo /codepage:65001 /target:winexe /win32icon:src\splash.ico /platform:x64 /optimize+ /warn:4 /win32manifest:src\app.manifest "/out:$destination" /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll src\*.cs
    if ($LASTEXITCODE -ne 0) { throw 'Compilation failed.' }
    Get-Item -LiteralPath $destination | Select-Object FullName,Length,LastWriteTime
}
finally { Pop-Location }
