# This intentionally shows brief, silent windows. It never starts the configured target.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$app = Join-Path $root 'codex-launch.exe'
$temp = Join-Path ([IO.Path]::GetTempPath()) ('SplashTest-' + [Guid]::NewGuid().ToString('N'))
[void](New-Item -ItemType Directory -Path $temp)
Write-Output "Test logs in $temp"
if (-not ('SplashTestInput' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class SplashTestInput {
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hwnd, int msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int pid);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hwnd);
}
'@
}
$video = Join-Path $root 'media\intro.mp4'
$cfg = [ordered]@{
    media = $video; fullscreen = $false; durationSeconds = 0; fadeMs = 350
    mute = $true; allowSkip = $true
}
function Invoke-SplashCase([string]$Name, [string]$Reason, [string]$InputKey = '') {
    $cfg | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath "$temp\config.json" -Encoding UTF8
    $log = "$temp\$Name.log"
    $p = Start-Process -FilePath $app -ArgumentList "--preview --config config.json --quiet --log $Name.log" -PassThru -WorkingDirectory $temp -WindowStyle Hidden
    try {
        if ($InputKey) {
            $wait = [Diagnostics.Stopwatch]::StartNew()
            while ($wait.ElapsedMilliseconds -lt 9000 -and !$p.HasExited) {
                if ((Test-Path -LiteralPath $log) -and (Select-String -LiteralPath $log -Quiet -Pattern 'first frame')) { break }
                Start-Sleep -Milliseconds 30
            }
            $record = Get-Content -LiteralPath $log -Raw -Encoding UTF8
            if ($record -notmatch 'splash [0-9]+x[0-9]+ hwnd=(\d+)') { throw "$Name : splash window unavailable" }
            $h = [IntPtr]([long]$Matches[1])
            $owner = 0
            [void][SplashTestInput]::GetWindowThreadProcessId($h, [ref]$owner)
            if ($owner -ne $p.Id) { throw "$Name : unexpected window owner" }
            Write-Output "Splash visible = $([SplashTestInput]::IsWindowVisible($h))"
            if ($InputKey -eq 'Esc') {
                [void][SplashTestInput]::PostMessage($h, 0x100, [IntPtr]27, [IntPtr]1)
                [void][SplashTestInput]::PostMessage($h, 0x101, [IntPtr]27, [IntPtr]1)
            } else {
                [void][SplashTestInput]::PostMessage($h, 0x201, [IntPtr]1, [IntPtr]0)
                [void][SplashTestInput]::PostMessage($h, 0x202, [IntPtr]0, [IntPtr]0)
            }
        }
        if (!$p.WaitForExit(14000)) { throw "Timeout in $Name" }
        $text = Get-Content -LiteralPath $log -Raw -Encoding UTF8
        Write-Output $text
        if ($p.ExitCode -ne 0 -or $text -notmatch 'first frame 3840x2160 fps=60' -or
            $text -notmatch "reason=$Reason" -or $text -match 'target start') { throw "Failed $Name" }
        if ($Reason -in @('eof','limit') -and $text -notmatch 'fade start') { throw "Fade failed in $Name" }
    } finally { $p.Dispose() }
}
Invoke-SplashCase 'all' 'eof'
Invoke-SplashCase 'esc' 'Esc' 'Esc'
Invoke-SplashCase 'mouse' 'click' 'click'
$cfg.durationSeconds = 1.25
$cfg.allowSkip = $false
Invoke-SplashCase 'locked' 'limit' 'Esc'
Write-Output '4 playback tests passed.'
