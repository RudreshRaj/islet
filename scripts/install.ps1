# Publishes a self-contained build to %LOCALAPPDATA%\Programs\Islet, adds a Start menu shortcut and launches it.
param([switch]$StartWithWindows)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$dest = Join-Path $env:LOCALAPPDATA 'Programs\Islet'
$exe = Join-Path $dest 'Islet.exe'
$shortcut = Join-Path ([Environment]::GetFolderPath('Programs')) 'Islet.lnk'

& (Join-Path $PSScriptRoot 'stop-app.ps1')
Start-Sleep -Milliseconds 500

dotnet publish (Join-Path $root 'src\Islet.App') -c Release -r win-x64 --self-contained `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o $dest
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed ($LASTEXITCODE)" }
# Native Skia/HarfBuzz symbol files ship in the NuGet packages and are not needed at runtime.
Get-ChildItem $dest -Filter *.pdb | Remove-Item

$shell = New-Object -ComObject WScript.Shell
$link = $shell.CreateShortcut($shortcut)
$link.TargetPath = $exe
$link.WorkingDirectory = $dest
$link.Description = 'Islet'
$link.Save()

if ($StartWithWindows) {
    Set-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name Islet -Value "`"$exe`""
}

Start-Process $exe
Write-Output "Installed to $dest"
