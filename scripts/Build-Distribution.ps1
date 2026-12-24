#requires -Version 7.2
[CmdletBinding()]
param(
    [ValidatePattern('^\d{1,3}\.\d{1,3}\.\d{1,5}$')][string]$Version = '0.11.0',
    [string]$VcRedist = (Join-Path $PSScriptRoot '../artifacts/setup-tools/vc_redist.x64.exe'),
    [switch]$NoRestore,
    [ValidatePattern('^[0-9a-fA-F]{40}$')][string]$SigningThumbprint,
    [uri]$TimestampServer
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if (!$IsWindows -or ![Environment]::Is64BitProcess) { throw 'Usare PowerShell 7 x64 su Windows.' }
$v = [version]$Version
if ($v.Major -gt 255 -or $v.Minor -gt 255 -or $v.Build -gt 65534 -or $v.ToString() -ne $Version) {
    throw 'Versione MSI non valida. Formato richiesto major.minor.build.'
}
if ($SigningThumbprint) {
    if (!$TimestampServer) { throw 'Specificare TimestampServer per la firma.' }
    $certificate = Get-Item "Cert:\CurrentUser\My\$SigningThumbprint"
}
function Sign-ReleaseFile([string]$Path) {
    if ($SigningThumbprint) {
        $result = Set-AuthenticodeSignature -FilePath $Path -Certificate $certificate -HashAlgorithm SHA256 -TimestampServer $TimestampServer.AbsoluteUri
        if ($result.Status -ne 'Valid') { throw "Firma non valida: $Path" }
    }
}
$root = (Resolve-Path "$PSScriptRoot/..").Path
$VcRedist = (Resolve-Path -LiteralPath $VcRedist).Path
$signature = Get-AuthenticodeSignature -LiteralPath $VcRedist
if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -notmatch '^CN=Microsoft Corporation,' -or
    (Get-FileHash -LiteralPath $VcRedist).Hash -ne '7ACA0477C32519E54D888102ECF02495C8C05F83D61858A73BF75958DDC29835') {
    throw 'Verificare firma e SHA-256 del redistributable Microsoft x64 previsto (14.52.37025.0).'
}
$stage = Join-Path $root "artifacts/distribution/$Version-$([guid]::NewGuid().ToString('N'))"
$app = Join-Path $stage 'app'
$null = New-Item -ItemType Directory -Path $app
Write-Output "Stage: $stage"
$publish = @('publish',"$root/src/RistoManager.UI/RistoManager.UI.csproj",'-c','Release','-r','win-x64',
    '--self-contained','true','-p:PublishSingleFile=false','-p:PublishTrimmed=false','-p:DebugType=None',
    '-p:DebugSymbols=false',"-p:Version=$Version",'-p:UseSharedCompilation=false','-m:1','-nodeReuse:false','-o',$app)
if ($NoRestore) { $publish += '--no-restore' }
& dotnet @publish
if ($LASTEXITCODE) { throw 'Pubblicazione non riuscita.' }

$required = @('RistoManager.UI.exe','RistoManager.UI.dll','appsettings.json','coreclr.dll','hostfxr.dll',
    'hostpolicy.dll','PresentationFramework.dll','e_sqlite3.dll','tesseract.exe','tesseract55.dll',
    'leptonica-1.87.0.dll','tessdata/ita.traineddata','tessdata/LICENSE','licenses/tesseract.txt','licenses/leptonica.txt')
foreach ($file in $required) {
    if (!(Test-Path -LiteralPath "$app/$file" -PathType Leaf)) { throw "File mancante: $file" }
}
$config = Get-Content "$app/appsettings.json" -Raw | ConvertFrom-Json -AsHashtable
if ($config.Database.Contains('RootDirectory')) { throw 'La distribuzione deve usare ProgramData.' }
$frameworks = (Get-Content "$app/RistoManager.UI.runtimeconfig.json" -Raw | ConvertFrom-Json).runtimeOptions.includedFrameworks
$packages = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { "$HOME/.nuget/packages" }
foreach ($framework in @('Microsoft.NETCore.App','Microsoft.WindowsDesktop.App')) {
    $runtime = $frameworks | Where-Object name -eq $framework
    if (!$runtime -or $runtime.version -notlike '10.*') { throw "Runtime autonomo mancante: $framework" }
    $pack = Join-Path $packages "$framework.runtime.win-x64/$($runtime.version)"
    foreach ($notice in Get-ChildItem -LiteralPath $pack -File | Where-Object Name -Match '^(LICENSE|THIRD-PARTY)') {
        Copy-Item -LiteralPath $notice.FullName -Destination "$app/licenses/$framework-$($notice.BaseName).txt"
    }
}
$deps = (Get-Content "$app/RistoManager.UI.deps.json" -Raw | ConvertFrom-Json -AsHashtable).libraries
$notices = foreach ($key in $deps.Keys) {
    if ($deps[$key].type -ne 'package') { continue }
    $folder = Join-Path $packages $deps[$key].path
    $spec = Get-ChildItem -LiteralPath $folder -Filter '*.nuspec' | Select-Object -First 1
    $xml = [xml](Get-Content -LiteralPath $spec.FullName -Raw)
    $meta = $xml.package.metadata
    $license = $meta.SelectSingleNode("*[local-name()='license']")
    $copyright = $meta.SelectSingleNode("*[local-name()='copyright']")
    "$key  https://www.nuget.org/packages/$key"
    if ($license) { $license.InnerText }
    if ($copyright) { $copyright.InnerText }
    foreach ($notice in Get-ChildItem -LiteralPath $folder -File | Where-Object Name -Match '^(LICENSE|NOTICE|THIRD-PARTY)') {
        Get-Content -LiteralPath $notice.FullName -Raw
    }
}
$notices | Set-Content "$app/licenses/Packages.txt" -Encoding utf8
$unexpected = Get-ChildItem $app -Recurse -File | Where-Object {
    $_.Extension -notin @('.dll','.exe','.json','.txt','.traineddata','') -or
    ($_.Extension -eq '' -and $_.Name -notlike '*LICENSE') -or
    ($_.Extension -eq '.exe' -and $_.Name -notin @('createdump.exe','RistoManager.UI.exe','tesseract.exe')) -or
    ($_.Extension -eq '.json' -and $_.Name -notin @('RistoManager.UI.deps.json','RistoManager.UI.runtimeconfig.json','appsettings.json'))
}
if ($unexpected) { throw "File inattesi: $($unexpected.FullName -join ', ')" }
Sign-ReleaseFile "$app/RistoManager.UI.exe"
& "$PSHOME/pwsh.exe" -NoProfile -File "$root/installer/New-Msi.ps1" -Stage $stage -Version $Version
if ($LASTEXITCODE) { throw 'Creazione MSI fallita.' }
Sign-ReleaseFile "$stage/RistoManager.msi"
$setup = "$stage\RistoManager-$Version-win-x64-Setup.exe"
(Get-Content "$root\installer\Setup.cs" -Raw).Replace('VERSION_VALUE',$Version) | Set-Content "$stage\Setup.cs" -Encoding utf8BOM
& "$env:windir/Microsoft.NET/Framework64/v4.0.30319/csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /warnaserror+ "/out:$setup" "/win32manifest:$root\installer\Setup.manifest" "/resource:$stage\RistoManager.msi,RistoManager.msi" "/resource:$VcRedist,vc_redist.x64.exe" "/resource:$root\scripts\Set-RistoManagerDataAccess.ps1,Set-RistoManagerDataAccess.ps1" /reference:System.Windows.Forms.dll /reference:System.Drawing.dll "$stage\Setup.cs"
if ($LASTEXITCODE) { throw 'Compilazione setup fallita.' }
Sign-ReleaseFile $setup
"$((Get-FileHash -LiteralPath $setup).Hash)  $([IO.Path]::GetFileName($setup))" | Set-Content "$setup.sha256" -Encoding ascii
& "$PSHOME/pwsh.exe" -NoProfile -File "$root/installer/Test-Distribution.ps1" -Stage $stage -Version $Version
if ($LASTEXITCODE) { throw 'Verifica pacchetto fallita.' }
if (!$SigningThumbprint) { Write-Warning 'Build di prova non firmata. Non distribuire ai clienti.' }
Write-Output $setup
