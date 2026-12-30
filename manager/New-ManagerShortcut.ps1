# Create one desktop shortcut. Existing names always take priority.
$ErrorActionPreference = 'Stop'
$folder = Split-Path -Parent $PSScriptRoot
$exe = (Get-Item -LiteralPath (Join-Path $folder 'CodexSplashManager.exe')).FullName
$desktop = [Environment]::GetFolderPath('DesktopDirectory')
if (!$desktop -or !(Test-Path -LiteralPath $desktop -PathType Container)) { throw 'Desktop not available.' }
$name = 'Codex 动画切换'
$path = Join-Path $desktop ($name + '.lnk')
$shell = New-Object -ComObject WScript.Shell
if (!(Test-Path -LiteralPath $path)) {
    $link = $shell.CreateShortcut($path)
    $link.TargetPath = $exe
    $link.WorkingDirectory = $folder
    $link.IconLocation = $exe + ',0'
    $link.Description = '选择、添加和预览 Codex 启动动画'
    $link.Save()
}
$saved = $shell.CreateShortcut($path)
if ($saved.TargetPath -ne $exe -or $saved.Arguments -or $saved.WorkingDirectory -ne $folder) {
    throw 'A different shortcut is already present. No existing shortcut has been overwritten.'
}
$saved | Select-Object FullName,TargetPath,WorkingDirectory,IconLocation
