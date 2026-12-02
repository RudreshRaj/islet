# Registers the sparse package that gives the installed app a package identity (notifications, calendar).
# First run creates a self-signed code-signing certificate and asks once for admin rights to trust it.
# Re-run after changing packaging\sparse\AppxManifest.xml. Undo: Get-AppxPackage Islet | Remove-AppxPackage
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$install = Join-Path $env:LOCALAPPDATA 'Programs\Islet'
$work = Join-Path $root 'artifacts\package'
$signing = Join-Path $env:LOCALAPPDATA 'Islet\signing'
$subject = 'CN=Islet Dev'
$sdk = Get-ChildItem 'C:\Program Files (x86)\Windows Kits\10\bin' -Directory | Sort-Object Name -Descending |
    ForEach-Object { Join-Path $_.FullName 'x64' } | Where-Object { Test-Path (Join-Path $_ 'makeappx.exe') } | Select-Object -First 1
if (-not $sdk) { throw 'Windows SDK (makeappx.exe, signtool.exe) not found.' }
if (-not (Test-Path (Join-Path $install 'Islet.exe'))) { throw 'Install the app first (scripts\install.ps1).' }

# Certificate: kept outside the repo; the public part goes into Trusted People so Windows accepts the package.
New-Item -ItemType Directory -Force $signing | Out-Null
$pfx = Join-Path $signing 'Islet.pfx'
$cer = Join-Path $signing 'Islet.cer'
$password = ConvertTo-SecureString -String 'islet-local' -Force -AsPlainText
if (-not (Test-Path $pfx)) {
    $cert = New-SelfSignedCertificate -Type CodeSigningCert -Subject $subject -CertStoreLocation Cert:\CurrentUser\My `
        -KeyUsage DigitalSignature -FriendlyName 'Islet local signing' -NotAfter (Get-Date).AddYears(5) `
        -TextExtension @('2.5.29.37={text}1.3.6.1.5.5.7.3.3', '2.5.29.19={text}')
    Export-PfxCertificate -Cert $cert -FilePath $pfx -Password $password | Out-Null
    Export-Certificate -Cert $cert -FilePath $cer | Out-Null
}
$thumb = (Get-PfxCertificate -FilePath $cer).Thumbprint
if (-not (Get-ChildItem Cert:\LocalMachine\TrustedPeople | Where-Object Thumbprint -eq $thumb)) {
    'Asking for admin rights once to trust the signing certificate...'
    Start-Process powershell -Verb RunAs -Wait -ArgumentList "-NoProfile -Command Import-Certificate -FilePath '$cer' -CertStoreLocation Cert:\LocalMachine\TrustedPeople"
    if (-not (Get-ChildItem Cert:\LocalMachine\TrustedPeople | Where-Object Thumbprint -eq $thumb)) { throw 'Certificate was not trusted.' }
}

# Package layout: manifest plus logos generated from the app icon.
if (Test-Path $work) { Remove-Item $work -Recurse -Force }
New-Item -ItemType Directory -Force (Join-Path $work 'layout\Assets') | Out-Null
Copy-Item (Join-Path $root 'packaging\sparse\AppxManifest.xml') (Join-Path $work 'layout')
Add-Type -AssemblyName System.Drawing
$ico = Join-Path $root 'src\Islet.App\Assets\app.ico'
foreach ($logo in @(@{ Name = 'StoreLogo.png'; Size = 50 }, @{ Name = 'Square150.png'; Size = 150 }, @{ Name = 'Square44.png'; Size = 44 })) {
    $icon = New-Object System.Drawing.Icon $ico, 256, 256
    $source = $icon.ToBitmap()
    $bitmap = New-Object System.Drawing.Bitmap $source, $logo.Size, $logo.Size
    $bitmap.Save((Join-Path $work "layout\Assets\$($logo.Name)"), [System.Drawing.Imaging.ImageFormat]::Png)
    $bitmap.Dispose(); $source.Dispose(); $icon.Dispose()
}

$msix = Join-Path $work 'Islet.msix'
& (Join-Path $sdk 'makeappx.exe') pack /d (Join-Path $work 'layout') /p $msix /nv /o | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'makeappx failed.' }
& (Join-Path $sdk 'signtool.exe') sign /fd SHA256 /f $pfx /p 'islet-local' $msix | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'signtool failed.' }

Get-AppxPackage Islet | Remove-AppxPackage
Add-AppxPackage -Path $msix -ExternalLocation $install
"Registered: $((Get-AppxPackage Islet).PackageFullName)"
