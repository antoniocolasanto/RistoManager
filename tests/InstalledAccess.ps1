# Run only in a disposable Windows test VM, as a standard user after a fresh sign-in.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('Authorized','Unauthorized')][string]$Role,
    [Parameter(Mandatory)][switch]$TestMachine
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if (!$TestMachine -or ![Environment]::Is64BitProcess) { throw 'Usare Windows PowerShell x64 su VM di test.' }
$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$principal = [Security.Principal.WindowsPrincipal]::new($identity)
if ($principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { throw 'Accedere come utente standard.' }
$group = [Security.Principal.NTAccount]::new($env:COMPUTERNAME,'RistoManagerDataUsers').Translate(
    [Security.Principal.SecurityIdentifier])
$authorized = $Role -eq 'Authorized'
if ($principal.IsInRole($group) -ne $authorized) { throw 'Gruppo inatteso nel token Windows. Controllare account e sessione.' }
function Assert-ProbeAccess([string]$Folder, [bool]$Expected) {
    $path = Join-Path $Folder ("rm-access-" + [Guid]::NewGuid().ToString('N') + ".tmp")
    $allowed = $false
    try {
        $file = [IO.FileStream]::new($path, [IO.FileMode]::CreateNew, [IO.FileAccess]::ReadWrite,
            [IO.FileShare]::None, 4096, [IO.FileOptions]::DeleteOnClose)
        try { $file.WriteByte(1); $allowed = $true } finally { $file.Dispose() }
    }
    catch {
        if ($_.Exception.GetBaseException() -isnot [UnauthorizedAccessException]) { throw }
    }
    if ($allowed -ne $Expected) { throw "Accesso in scrittura inatteso: $Folder" }
}
$app = Join-Path ([Environment]::GetFolderPath('ProgramFiles')) 'RistoManager'
$root = Join-Path ([Environment]::GetFolderPath('CommonApplicationData')) 'RistoManager'
if (!(Test-Path -LiteralPath "$app\RistoManager.UI.exe")) { throw 'Programma non trovato' }
Assert-ProbeAccess $app $false
foreach ($name in 'Data','Logs') {
    $path = Join-Path $root $name
    Assert-ProbeAccess $path $authorized
    if ($authorized) {
        $acl = Get-Acl -LiteralPath $path
        $rules = @($acl.GetAccessRules($true,$true,[Security.Principal.SecurityIdentifier]))
        if (!$acl.AreAccessRulesProtected -or $rules.Count -ne 3) { throw "ACL inattesa: $path" }
        foreach ($sid in 'S-1-5-18','S-1-5-32-544',$group.Value) {
            $entries = @($rules | Where-Object { $_.IdentityReference.Value -eq $sid })
            $rights = if ($sid -eq $group.Value) { 'Modify' } else { 'FullControl' }
            $expected = [Security.AccessControl.FileSystemAccessRule]::new(
                [Security.Principal.SecurityIdentifier]::new($sid),$rights,'ContainerInherit, ObjectInherit','None','Allow')
            if ($entries.Count -ne 1 -or $entries[0].FileSystemRights -ne $expected.FileSystemRights -or
                $entries[0].AccessControlType -ne 'Allow' -or $entries[0].InheritanceFlags -ne $expected.InheritanceFlags) {
                throw "Regola mancante o errata: $path $sid"
            }
        }
    }
    else {
        try {
            $null = [IO.Directory]::GetFileSystemEntries($path)
            throw "Lettura directory non autorizzata consentita: $path"
        } catch {
            if ($_.Exception.GetBaseException() -isnot [UnauthorizedAccessException]) { throw }
        }
    }
}
Write-Output "Verifica account $Role completata."
