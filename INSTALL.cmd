@echo off
setlocal
set "AL_PACKAGE_ROOT=%~dp0"
powershell -NoProfile -Command "$ErrorActionPreference='Stop'; $src=Join-Path $env:AL_PACKAGE_ROOT 'dist\Afterlife.txt'; if(-not(Test-Path -LiteralPath $src)){throw 'Unpack the complete archive first.'}; $folder=Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'Superfighters Deluxe\Scripts'; New-Item -ItemType Directory -Force -Path $folder | Out-Null; $dest=Join-Path $folder 'Afterlife.txt'; if(Test-Path -LiteralPath $dest){$backups=Join-Path $env:AL_PACKAGE_ROOT 'backups'; New-Item -ItemType Directory -Force -Path $backups | Out-Null; Copy-Item -LiteralPath $dest -Destination (Join-Path $backups ('Afterlife-'+(Get-Date -Format 'yyyyMMdd-HHmmssfff')+'.txt'))}; Copy-Item -LiteralPath $src -Destination $dest -Force; Write-Host ('Installed: '+$dest); Write-Host 'Host a private Versus match with 3 independent bots. /startscript Afterlife, NEW ROUND, /testlife.'"
if errorlevel 1 (
  echo Installation failed. You can manually copy dist\Afterlife.txt into Documents\Superfighters Deluxe\Scripts.
  pause
  exit /b 1
)
pause
