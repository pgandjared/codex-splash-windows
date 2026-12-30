$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$temp = (Get-Item -LiteralPath ([IO.Path]::GetTempPath())).FullName
$name = 'CodexSplash-Tests-' + [Guid]::NewGuid().ToString('N')
$owned = New-Item -ItemType Directory -Path (Join-Path $temp $name)
try {
    $binary = Join-Path $owned.FullName 'Unit.exe'
    Push-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
    try {
        & $compiler /nologo /codepage:65001 /target:exe /platform:x64 /optimize+ /warn:4 /main:CodexSplash.Unit "/out:$binary" /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll src\*.cs tests\Unit.cs
        if ($LASTEXITCODE -ne 0) { throw 'Unit test compilation failed.' }
        & $binary
        if ($LASTEXITCODE -ne 0) { throw 'Unit tests failed.' }
    }
    finally { Pop-Location }
}
finally {
    $folder = Get-Item -LiteralPath $owned.FullName
    if ($folder.Parent.FullName.TrimEnd('\') -eq $temp.TrimEnd('\') -and $folder.Name -eq $name -and
        -not ($folder.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        Remove-Item -LiteralPath $folder.FullName -Recurse -Force
    }
}
