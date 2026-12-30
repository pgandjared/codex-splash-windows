# Interactive desktop test. Brief silent windows are normal. The desktop target is
# a temporary fixture, never Codex. No configuration is loaded from the install.
param(
    [string]$Launcher,
    [string]$Scratch = [IO.Path]::GetTempPath(),
    [switch]$LegacyOnly
)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
if (!$Launcher) { $Launcher=Join-Path $root 'codex-launch.exe' }
$id=[Guid]::NewGuid().ToString('N')
$temp=(New-Item -ItemType Directory -Path (Join-Path $Scratch "WindowTest-$id")).FullName
Write-Output "Fixtures and logs in $temp"
$fw=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$probe="Probe$($id.Substring(0,9)).exe"
$mode=if($LegacyOnly){'legacy'}else{'all'}
$ffmpeg=(Get-Command ffmpeg.exe -CommandType Application -ErrorAction Stop).Source
Copy-Item -LiteralPath $Launcher -Destination (Join-Path $temp 'codex-launch.exe')
Copy-Item -LiteralPath "$root\media\intro.mp4","$root\libmpv-2.dll" -Destination $temp
Push-Location -LiteralPath $temp
try {
    $manifest="/win32manifest:$root\src\app.manifest"
    $options=@('/nologo','/platform:x64','/optimize+','/codepage:65001',$manifest,
        '/r:System.Windows.Forms.dll','/r:System.Drawing.dll','/r:System.Web.Extensions.dll',
        "$PSScriptRoot\WindowProbe.cs")
    & "$fw\csc.exe" /target:winexe "/out:$probe" /main:SplashTests.ProbeWindow @options
    if($LASTEXITCODE){throw 'Fixture compilation failed.'}
    & "$fw\csc.exe" /target:exe /out:ProbeRunner.exe /main:SplashTests.ProbeRunner @options
    if($LASTEXITCODE){throw 'Test compilation failed.'}
    & $ffmpeg -v error -nostdin -i intro.mp4 -an -t 0.65 -vf scale=640:360 -pix_fmt yuv420p -c:v libx264 -preset ultrafast brief.mp4
    if($LASTEXITCODE){throw 'Could not make short clip.'}
    # Exercise the bundled welcome route with a stub poster and matching local clip.
    $null=New-Item -Path media -ItemType Directory
    Copy-Item -LiteralPath brief.mp4 -Destination media\Codex-Welcome.mp4
    & $ffmpeg -v error -nostdin -i brief.mp4 -an -frames:v 1 -update 1 media\Codex-Welcome.jpg
    if($LASTEXITCODE){throw 'Could not make poster fixture.'}
    $null=New-Item -Path media\layouts -ItemType Directory
    & $ffmpeg -v error -nostdin -i brief.mp4 -an -vf crop=360:360 -c:v libx264 -preset ultrafast media\layouts\Codex-Welcome-square.mp4
    if($LASTEXITCODE){throw 'Could not make square video fixture.'}
    & $ffmpeg -v error -nostdin -i media\layouts\Codex-Welcome-square.mp4 -an -frames:v 1 -update 1 media\layouts\Codex-Welcome-square.jpg
    if($LASTEXITCODE){throw 'Could not make square poster fixture.'}
    & .\ProbeRunner.exe $probe $mode
    if($LASTEXITCODE){throw 'Window integration test failed.'}
}
finally {
    Pop-Location
    # Keep textual diagnostics only. Cleanup is limited to generated files within this run.
    $where=Get-Item -LiteralPath $temp
    if($where.Name -eq "WindowTest-$id" -and $where.Parent.FullName.TrimEnd('\') -eq (Resolve-Path -LiteralPath $Scratch).Path.TrimEnd('\') -and
       -not ($where.Attributes -band [IO.FileAttributes]::ReparsePoint)){
        foreach($file in 'libmpv-2.dll','intro.mp4','brief.mp4','ProbeRunner.exe',$probe,'codex-launch.exe',
            'media\Codex-Welcome.mp4','media\Codex-Welcome.jpg',
            'media\layouts\Codex-Welcome-square.mp4','media\layouts\Codex-Welcome-square.jpg'){
            $path=Join-Path $temp $file
            if(Test-Path -LiteralPath $path){Remove-Item -LiteralPath $path -ErrorAction SilentlyContinue}
        }
    }
}
