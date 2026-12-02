# Removes the installed build, its Start menu shortcut, the startup entry, and (with -RemoveData) logs and settings.
param([switch]$RemoveData)

$dest = Join-Path $env:LOCALAPPDATA 'Programs\Islet'
$shortcut = Join-Path ([Environment]::GetFolderPath('Programs')) 'Islet.lnk'

& (Join-Path $PSScriptRoot 'stop-app.ps1')
Start-Sleep -Milliseconds 500

Remove-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name Islet -ErrorAction SilentlyContinue
Remove-Item $shortcut -ErrorAction SilentlyContinue
Remove-Item $dest -Recurse -Force -ErrorAction SilentlyContinue

if ($RemoveData) {
    Remove-Item (Join-Path $env:LOCALAPPDATA 'Islet') -Recurse -Force -ErrorAction SilentlyContinue
    Remove-Item (Join-Path $env:APPDATA 'Islet') -Recurse -Force -ErrorAction SilentlyContinue
}

Write-Output 'Islet removed.'
