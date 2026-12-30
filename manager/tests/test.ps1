# Runs WPF handlers in an isolated off-screen window. No active configuration is used.
param([switch]$SyncOnly)
$ErrorActionPreference = 'Stop'
$fx = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $fx 'csc.exe'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$temp = (Get-Item -LiteralPath ([IO.Path]::GetTempPath())).FullName
$name = 'CodexSplash-UI-' + [Guid]::NewGuid().ToString('N')
$test = New-Item -ItemType Directory -Path (Join-Path $temp $name)
try {
    $exe = Join-Path $test.FullName 'ManagerTests.exe'
    $media = New-Item -ItemType Directory -Path (Join-Path $test.FullName 'media')
    Copy-Item -LiteralPath (Join-Path $root 'media\intro.mp4') -Destination $media.FullName
    Push-Location -LiteralPath $root
    try {
        $arguments = @(
            '/nologo', '/target:exe', '/platform:x64', '/codepage:65001', '/optimize+', '/nowarn:0649',
            '/main:CodexSplash.ManagerTests', "/out:$exe", '/resource:manager\Shell.xaml,Shell.xaml',
            '/r:System.Xaml.dll', '/r:System.Web.Extensions.dll',
            "/r:$fx\WPF\WindowsBase.dll", "/r:$fx\WPF\PresentationCore.dll", "/r:$fx\WPF\PresentationFramework.dll",
            'manager\*.cs', 'src\Media.cs', 'src\Config.cs', 'src\WindowsArgs.cs', 'manager\tests\ManagerTests.cs'
        )
        & $compiler @arguments
        if ($LASTEXITCODE -ne 0) { throw 'Test build failed.' }
    }
    finally { Pop-Location }
    Push-Location -LiteralPath $test.FullName
    try {
        if ($SyncOnly) { & $exe '--sync-only' } else { & $exe }
        if ($LASTEXITCODE -ne 0) { throw "WPF integration test failed (exit $LASTEXITCODE)." }
    }
    finally { Pop-Location }
}
finally {
    $folder = Get-Item -LiteralPath $test.FullName
    if ($folder.Parent.FullName.TrimEnd('\') -eq $temp.TrimEnd('\') -and $folder.Name -eq $name -and
        -not ($folder.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        Remove-Item -LiteralPath $folder.FullName -Recurse -Force
    }
}
