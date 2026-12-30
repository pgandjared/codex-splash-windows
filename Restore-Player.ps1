# Only needed if the portable x64 DLL is absent. Never replaces an existing binary.
param(
    [string]$SevenZip = "$env:ProgramFiles\7-Zip\7z.exe",
    [string]$ArchivePath
)
$ErrorActionPreference = 'Stop'
$lib = Join-Path $PSScriptRoot 'libmpv-2.dll'
$expected = '0CDEA144D82472C0FA7B74E6184D30CBEA123D2BCAD9F4F8DEC9BDED4FCCB62A'
if (Test-Path -LiteralPath $lib) {
    if ((Get-FileHash -LiteralPath $lib -Algorithm SHA256).Hash -ne $expected) {
        throw 'An existing DLL differs from the pinned build. Move it aside to restore this version.'
    }
    Write-Output 'Verified libmpv-2.dll.'
    return
}
if (!(Test-Path -LiteralPath $SevenZip -PathType Leaf)) { throw 'Please install 7-Zip or specify -SevenZip.' }
$uri = 'https://github.com/shinchiro/mpv-winbuild-cmake/releases/download/20261210/mpv-dev-x86_64-20261210-git-afd386480c.7z'
$sha = '9f7cb0c52e4e1297aa5ab2e33fe59273b81646a8d93b9361042d8d4c875d3af5'
$temp = Join-Path ([IO.Path]::GetTempPath()) ('SplashPlayer-' + [Guid]::NewGuid().ToString('N'))
[void](New-Item -ItemType Directory -Path $temp)
$archive = Join-Path $temp 'mpv.7z'
$dll = Join-Path $temp 'libmpv-2.dll'
try {
    if ($ArchivePath) {
        # Always verify and extract our own temporary copy, never modify the input.
        $source = Get-Item -LiteralPath $ArchivePath
        if ($source -isnot [IO.FileInfo]) { throw 'Expected a local .7z file.' }
        [IO.File]::Copy($source.FullName, $archive, $false)
    } else {
        $curl = Join-Path $env:SystemRoot 'System32\curl.exe'
        if (Test-Path -LiteralPath $curl -PathType Leaf) {
            & $curl --fail --show-error --location --proto '=https' --proto-redir '=https' --connect-timeout 15 --max-time 300 --output $archive $uri
            if ($LASTEXITCODE -ne 0) { throw 'Download failed. You can also use -ArchivePath with the release archive.' }
        } else {
            Invoke-WebRequest -UseBasicParsing -Uri $uri -OutFile $archive -TimeoutSec 300
        }
    }
    if ((Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -ne $sha) { throw 'Archive SHA-256 mismatch.' }
    & $SevenZip e $archive "-o$temp" libmpv-2.dll -y
    if ($LASTEXITCODE -ne 0 -or (Get-FileHash -LiteralPath $dll -Algorithm SHA256).Hash -ne $expected) {
        throw 'Extraction or DLL verification failed.'
    }
    [IO.File]::Copy($dll, $lib, $false)
    Write-Output 'Installed verified x64 libmpv-2.dll.'
} finally {
    if (Test-Path -LiteralPath $dll) { Remove-Item -LiteralPath $dll }
    if (Test-Path -LiteralPath $archive) { Remove-Item -LiteralPath $archive }
    if ((Get-ChildItem -LiteralPath $temp -Force | Measure-Object).Count -eq 0) { Remove-Item -LiteralPath $temp }
}
