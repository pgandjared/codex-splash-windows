param(
    [string]$Destination = [Environment]::GetFolderPath('DesktopDirectory'),
    [string]$StartIn = [Environment]::GetFolderPath('UserProfile')
)
$ErrorActionPreference = 'Stop'
$target = (Get-Item -LiteralPath (Join-Path $PSScriptRoot 'codex-launch.exe')).FullName
if (!(Test-Path -LiteralPath $StartIn -PathType Container)) { throw 'The working directory does not exist.' }
$location = (Get-Item -LiteralPath $Destination).FullName
$path = Join-Path $location 'Codex Splash.lnk'
if (Test-Path -LiteralPath $path) { throw "Shortcut already exists: $path" }
$shell = New-Object -ComObject WScript.Shell
$link = $shell.CreateShortcut($path)
$link.TargetPath = $target
$link.WorkingDirectory = (Get-Item -LiteralPath $StartIn).FullName
$link.IconLocation = $target + ',0'
$link.Description = 'Codex Splash'
$link.Save()
Get-Item -LiteralPath $path | Select-Object FullName
