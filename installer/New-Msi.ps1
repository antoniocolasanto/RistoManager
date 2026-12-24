# Called in a separate process so COM releases the Windows Installer database before embedding.
param([Parameter(Mandatory)][string]$Stage, [Parameter(Mandatory)][version]$Version)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$Stage = (Resolve-Path -LiteralPath $Stage).Path
$source = Join-Path $Stage 'app'
$work = Join-Path $Stage 'tables'
$null = New-Item -ItemType Directory -Path $work
$msi = Join-Path $Stage 'RistoManager.msi'
$upgrade = '{78FFD75E-37C4-489C-BBDE-DB80763C6B1E}'
function Get-StableId([string]$Key) {
    $bytes = [Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes("RistoManager/win-x64/$Key"))
    return ([guid]::new([byte[]]$bytes[0..15])).ToString('B').ToUpperInvariant()
}
function Invoke-InstallerMethod($Object, [string]$Name, [object[]]$Parameters = @()) {
    for ($n = 0; $n -lt $Parameters.Length; $n++) { $Parameters[$n] = $Parameters[$n].PSObject.BaseObject }
    $Object.GetType().InvokeMember($Name, 'InvokeMethod', $null, $Object, $Parameters)
}
$installer = New-Object -ComObject WindowsInstaller.Installer
$db = Invoke-InstallerMethod $installer OpenDatabase @($msi, 3)
function Write-MsiTable([string]$Name, [string]$Columns, [string]$Types, [string]$Keys, [string[]]$Rows) {
    $lines = @(($Columns -replace ' ',[char]9), ($Types -replace ' ',[char]9), ("$Name $Keys" -replace ' ',[char]9))
    $lines += $Rows | ForEach-Object { $_.Replace('|', [char]9).Replace('~','|') }
    [IO.File]::WriteAllLines("$work\$Name.idt", [string[]]$lines, [Text.Encoding]::ASCII)
    Invoke-InstallerMethod $db Import @($work,"$Name.idt")
}

$product = Get-StableId "version/$Version"
Write-MsiTable Property 'Property Value' 's72 l0' Property @(
    "ProductCode|$product","UpgradeCode|$upgrade","ProductVersion|$Version",'ProductLanguage|1040',
    'ProductName|RistoManager','Manufacturer|RistoManager','ALLUSERS|1','ARPNOMODIFY|1','ARPNOREPAIR|1',
    'SecureCustomProperties|RM_OLDER;RM_NEWER;RM_SETUP'
)
Write-MsiTable Upgrade 'UpgradeCode VersionMin VersionMax Language Attributes Remove ActionProperty' 's38 S20 S20 S255 i4 S255 s72' 'UpgradeCode VersionMin VersionMax Language Attributes' @(
    "$upgrade||$Version||0||RM_OLDER", "$upgrade|$Version|||2||RM_NEWER"
)
Write-MsiTable LaunchCondition 'Condition Description' 's255 l255' Condition @(
    'Installed OR (VersionNT64 AND RM_SETUP = "1")|Usare Setup.exe su Windows x64.',
    'Installed OR NOT RM_NEWER|Una versione piu recente risulta gia installata.'
)

$dirs = [Collections.Generic.List[string]]::new()
$dirs.Add('TARGETDIR||SourceDir')
$dirs.Add('ProgramFiles64Folder|TARGETDIR|.')
$dirs.Add('ProgramMenuFolder|TARGETDIR|.')
$dirs.Add('AppDir|ProgramFiles64Folder|RISTOMGR~RistoManager')
$ids = @{''='AppDir'}
$components = [Collections.Generic.List[string]]::new()
$features = [Collections.Generic.List[string]]::new()
$files = [Collections.Generic.List[string]]::new()
$ddf = [Collections.Generic.List[string]]::new()
foreach ($line in @('.OPTION EXPLICIT','.Set Cabinet=ON','.Set Compress=ON','.Set CompressionType=MSZIP',
    '.Set CabinetNameTemplate=payload.cab','.Set DiskDirectoryTemplate=.','.Set MaxDiskSize=0',
    '.Set MaxCabinetSize=0','.Set FolderSizeThreshold=0')) { $ddf.Add($line) }
$index = 0
foreach ($item in Get-ChildItem -LiteralPath $source -File -Recurse | Sort-Object FullName) {
    $index++
    $relative = [IO.Path]::GetRelativePath($source, $item.FullName)
    if ($relative -notmatch '^[a-zA-Z0-9_\\.-]+$') { throw "Nome non previsto: $relative" }
    $folder = [IO.Path]::GetDirectoryName($relative)
    if (!$ids.ContainsKey($folder)) {
        $parent = [IO.Path]::GetDirectoryName($folder)
        if (!$ids.ContainsKey($parent)) { throw "Directory mancante: $parent" }
        $id = "D$($ids.Count)"
        $ids[$folder] = $id
        $dirs.Add("$id|$($ids[$parent])|$id~$([IO.Path]::GetFileName($folder))")
    }
    $key = "F$index"
    if ($relative -eq 'RistoManager.UI.exe') { $key = 'MainExe' }
    $component = "C$index"
    $guid = Get-StableId "file/$($relative.ToLowerInvariant())"
    $components.Add("$component|$guid|$($ids[$folder])|256||$key")
    $features.Add("Complete|$component")
    $files.Add("$key|$component|R$index~$($item.Name)|$($item.Length)|||512|$index")
    $ddf.Add('"..\app\' + $relative + '" ' + $key)
    if ($key -eq 'MainExe') { $main = $component }
}
Write-MsiTable Directory 'Directory Directory_Parent DefaultDir' 's72 S72 l255' Directory $dirs
Write-MsiTable Component 'Component ComponentId Directory_ Attributes Condition KeyPath' 's72 S38 s72 i2 S255 S72' Component $components
Write-MsiTable Feature 'Feature Feature_Parent Title Description Display Level Directory_ Attributes' 's38 S38 L64 L255 I2 i2 S72 i2' Feature @('Complete||RistoManager||1|1|AppDir|0')
Write-MsiTable FeatureComponents 'Feature_ Component_' 's38 s72' 'Feature_ Component_' $features
Write-MsiTable File 'File Component_ FileName FileSize Version Language Attributes Sequence' 's72 s72 l255 i4 S72 S20 I2 i2' File $files
Write-MsiTable Media 'DiskId LastSequence DiskPrompt Cabinet VolumeLabel Source' 'i2 i2 L64 S255 S32 S72' DiskId @("1|$index||#payload.cab||")
Write-MsiTable Shortcut 'Shortcut Directory_ Name Component_ Target Arguments Description Hotkey Icon_ IconIndex ShowCmd WkDir' 's72 s72 l128 s72 s72 S255 L255 I2 S72 I2 I2 S72' Shortcut @(
    "Launch|ProgramMenuFolder|RISTOMGR~RistoManager|$main|[#MainExe]||RistoManager||||1|AppDir")
Write-MsiTable InstallExecuteSequence 'Action Condition Sequence' 's72 S255 I2' Action @(
    'FindRelatedProducts||25','LaunchConditions||100','ValidateProductID||700','CostInitialize||800',
    'FileCost||900','CostFinalize||1000','InstallValidate||1400','InstallInitialize||1500',
    'RemoveExistingProducts|RM_OLDER|1501','ProcessComponents||1600','UnpublishFeatures||1800',
    'RemoveShortcuts||3200','RemoveFiles||3500','RemoveFolders||3600','CreateFolders||3700',
    'InstallFiles||4000','CreateShortcuts||4500','RegisterUser||6000','RegisterProduct||6100',
    'PublishFeatures||6300','PublishProduct||6400','InstallFinalize||6600')
Write-MsiTable InstallUISequence 'Action Condition Sequence' 's72 S255 I2' Action @(
    'FindRelatedProducts||25','LaunchConditions||100','CostInitialize||800','FileCost||900',
    'CostFinalize||1000','ExecuteAction||1300')

$ddf | Set-Content "$work\files.ddf" -Encoding oem
Push-Location $work
try {
    & "$env:SystemRoot\System32\makecab.exe" /F files.ddf > makecab.log
    if ($LASTEXITCODE -or !(Test-Path payload.cab)) { throw "makecab: consultare $work\makecab.log" }
} finally { Pop-Location }
$view = Invoke-InstallerMethod $db OpenView @('INSERT INTO _Streams (Name, Data) VALUES (?, ?)')
$record = Invoke-InstallerMethod $installer CreateRecord @(2)
$record.GetType().InvokeMember('StringData','SetProperty',$null,$record,@(1,'payload.cab'))
Invoke-InstallerMethod $record SetStream @(2,"$work\payload.cab")
Invoke-InstallerMethod $view Execute @($record)
Invoke-InstallerMethod $view Close
$summary = $db.GetType().InvokeMember('SummaryInformation','GetProperty',$null,$db,@(15))
$props = @{ 1=1252; 2='Installation Database'; 3='RistoManager'; 4='RistoManager'; 7='x64;1040';
    9=([guid]::NewGuid().ToString('B').ToUpperInvariant()); 14=500; 15=2; 18='RistoManager Build'; 19=2 }
foreach ($kv in $props.GetEnumerator()) {
    $summary.GetType().InvokeMember('Property','SetProperty',$null,$summary,@($kv.Key,$kv.Value))
}
Invoke-InstallerMethod $summary Persist
Invoke-InstallerMethod $db Commit
Write-Output "MSI $Version - $index file - ProductCode $product"
