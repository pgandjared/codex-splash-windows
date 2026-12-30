# Rebuild the sample media using the .NET Framework compiler and FFmpeg.
# Examples from the repository root:
#   .\animation\Render.ps1
#   .\animation\Render.ps1 -Clip Welcome -AudioPath .\foley.wav -Force
[CmdletBinding()]
param(
    [ValidateSet('All','Welcome','Intro')][string]$Clip = 'All',
    [string]$AudioPath,
    [switch]$Force
)

$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$ffmpeg = (Get-Command ffmpeg.exe -CommandType Application -ErrorAction Stop).Source
$media = Join-Path (Split-Path $PSScriptRoot -Parent) 'media'
if (!(Test-Path -LiteralPath $compiler -PathType Leaf)) { throw 'The x64 .NET Framework compiler is required.' }
if ($AudioPath) {
    if ($Clip -eq 'Intro') { throw '-AudioPath only applies to the Welcome clips.' }
    $audio = Get-Item -LiteralPath $AudioPath
    if ($audio -isnot [IO.FileInfo]) { throw 'Provide a local audio file.' }
}

# Build in a fresh directory. Do not write partial videos into the launcher.
$files = @()
if ($Clip -ne 'Intro') {
    $files += 'Codex-Welcome.mp4','Codex-Welcome.jpg',
              'layouts\Codex-Welcome-square.mp4','layouts\Codex-Welcome-square.jpg'
}
if ($Clip -ne 'Welcome') { $files += 'intro.mp4' }
foreach ($file in $files) {
    $dest = Join-Path $media $file
    if (!$Force -and (Test-Path -LiteralPath $dest)) {
        throw "$dest already exists. Use -Force to replace generated files."
    }
}
$null = [IO.Directory]::CreateDirectory($media)
$stage = Join-Path $media ('.render-' + [Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $stage

function New-FrameRenderer([string]$Name) {
    & $compiler /nologo /codepage:65001 /platform:x64 /optimize+ /r:System.Drawing.dll "/out:$stage\$Name.exe" "$PSScriptRoot\$Name.cs"
    if ($LASTEXITCODE -ne 0) { throw "Could not compile $Name.cs." }
}

function Write-SplashVideo([string]$Name, [string]$RendererArgs, [string]$Size, [string]$Base, [string]$PosterSize) {
    Write-Host "Rendering $Base.mp4 ($Size, 60 fps)"
    $pixels = 'bgr24'
    $quality = '-crf 12 -g 120'
    $sound = '-map 0:v:0 -an'
    if ($Name -eq 'Intro') {
        $pixels = 'rgb24'
        $quality = '-crf 14'
    } elseif ($AudioPath) {
        # Limit short or long sound files to the 450-frame shot.
        $sound = '-protocol_whitelist file -i "' + $audio.FullName + '" -map 0:v:0 -map 1:a:0 -af apad -t 7.5 -c:a aac -b:a 224k'
    }

    # PowerShell 5.x would convert a normal native pipeline to text. Pass the
    # raw pixels through binary streams instead. No uncompressed files on disk.
    $renderer = New-Object System.Diagnostics.Process
    $encoder = New-Object System.Diagnostics.Process
    foreach ($process in @($renderer,$encoder)) {
        $process.StartInfo.UseShellExecute = $false
        $process.StartInfo.CreateNoWindow = $true
        $process.StartInfo.WorkingDirectory = $stage
    }
    $renderer.StartInfo.FileName = Join-Path $stage "$Name.exe"
    $renderer.StartInfo.Arguments = $RendererArgs
    $renderer.StartInfo.RedirectStandardOutput = $true
    $encoder.StartInfo.FileName = $ffmpeg
    $encoder.StartInfo.RedirectStandardInput = $true
    $encoder.StartInfo.Arguments = "-v error -nostdin -n -f rawvideo -s $Size -pixel_format $pixels -framerate 60 -i pipe:0 $sound " +
        "-map_metadata -1 -vf scale=out_color_matrix=bt709:out_range=tv,format=yuv420p -c:v libx264 -threads 8 -preset veryfast $quality " +
        "-profile:v high -level:v 5.2 -pix_fmt yuv420p -colorspace bt709 -color_primaries bt709 -color_trc bt709 -movflags +faststart $Base.mp4"
    try {
        $null = $encoder.Start()
        try {
            $null = $renderer.Start()
            try { $renderer.StandardOutput.BaseStream.CopyTo($encoder.StandardInput.BaseStream) }
            finally { $renderer.StandardOutput.Close(); $renderer.WaitForExit() }
        }
        finally { $encoder.StandardInput.Close(); $encoder.WaitForExit() }
        if ($renderer.ExitCode -ne 0 -or $encoder.ExitCode -ne 0) { throw "Failed to render $Base." }
    }
    finally { $renderer.Dispose(); $encoder.Dispose() }

    if ($PosterSize) {
        & $ffmpeg -v error -nostdin -n -i "$stage\$Base.mp4" -frames:v 1 -vf "scale=$($PosterSize):flags=lanczos" -q:v 1 -pix_fmt yuvj444p -update 1 "$stage\$Base.jpg"
        if ($LASTEXITCODE -ne 0) { throw "Could not create the first-frame poster for $Base." }
    }
}

try {
    if ($Clip -ne 'Intro') {
        New-FrameRenderer 'Welcome'
        Write-SplashVideo 'Welcome' '3840' '3840x2160' 'Codex-Welcome' '1920:1080'
        Write-SplashVideo 'Welcome' '2560' '2560x2560' 'Codex-Welcome-square' '1536:1536'
    }
    if ($Clip -ne 'Welcome') {
        New-FrameRenderer 'Intro'
        Write-SplashVideo 'Intro' '3840 240' '3840x2160' 'intro' ''
    }
    foreach ($file in $files) {
        $src = Join-Path $stage ([IO.Path]::GetFileName($file))
        $dest = Join-Path $media $file
        $null = [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($dest))
        # Windows PowerShell 5.1 would coerce $null to an empty backup path.
        if ($Force -and [IO.File]::Exists($dest)) { [IO.File]::Replace($src,$dest,[NullString]::Value) }
        else { [IO.File]::Move($src,$dest) }
        Write-Output $dest
    }
}
finally {
    foreach ($name in ($files + @('Intro.exe','Welcome.exe'))) {
        $tempFile = Join-Path $stage ([IO.Path]::GetFileName($name))
        if ([IO.File]::Exists($tempFile)) { [IO.File]::Delete($tempFile) }
    }
    [IO.Directory]::Delete($stage)
}
