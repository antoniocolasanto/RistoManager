# .SYNOPSIS
# Provisions the local group and directory permissions used by RistoManager.
#
# .DESCRIPTION
# Run elevated from the Windows installer. Grants Modify to the named local
# group only on the Data and Logs trees; it does not grant write access to
# BUILTIN\Users. Every authorized account must be passed explicitly.
#
# .EXAMPLE
# .\Set-RistoManagerDataAccess.ps1 -Member 'CONTOSO\restaurant-user'
#
# .EXAMPLE
# .\Set-RistoManagerDataAccess.ps1 -Member 'CONTOSO\restaurant-user' -WhatIf
[CmdletBinding(SupportsShouldProcess = $true, ConfirmImpact = 'Medium')]
param(
    [Parameter()]
    [ValidateNotNullOrEmpty()]
    [string]$ApplicationDirectory = (Join-Path ([Environment]::GetFolderPath('CommonApplicationData')) 'RistoManager'),

    [Parameter()]
    [ValidateSet('RistoManagerDataUsers')]
    [string]$GroupName = 'RistoManagerDataUsers',

    [Parameter(Mandatory = $true)]
    [ValidateNotNullOrEmpty()]
    [string[]]$Member
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Assert-RistoManagerPath {
    param([string]$Path)
    $entry = Get-Item -LiteralPath $Path -Force
    if (($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
        (!$entry.PSIsContainer -and $entry.LinkType -eq 'HardLink')) {
        throw "Percorso collegato non ammesso: $Path"
    }
}

$expected = Join-Path ([Environment]::GetFolderPath('CommonApplicationData')) 'RistoManager'
if ($ApplicationDirectory -ne $expected) {
    throw "La configurazione dei permessi e' limitata a $expected."
}
if (Test-Path -LiteralPath $expected) { Assert-RistoManagerPath $expected }

$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$principal = [Security.Principal.WindowsPrincipal]::new($identity)
if (-not $WhatIfPreference -and -not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Eseguire il provisioning dei permessi da un processo elevato, normalmente avviato dall''installer.'
}

Import-Module Microsoft.PowerShell.LocalAccounts -ErrorAction Stop

# Resolve every account and inspect both trees before changing group membership or ACLs.
$localGroupSids = @(Get-LocalGroup | ForEach-Object { $_.SID.Value })
$accounts = foreach ($account in $Member) {
    if ($account -notmatch '^[^\\"]+\\[^\\"]+$') { throw 'Usare PC\utente o DOMINIO\utente.' }
    $sid = ([Security.Principal.NTAccount]::new($account)).Translate([Security.Principal.SecurityIdentifier])
    if (!$sid.IsAccountSid() -or $sid.Value -in $localGroupSids) {
        throw "Account non ammesso: $account"
    }
    $sid
}
$dataAndLogDirectories = @(
    (Join-Path $ApplicationDirectory 'Data'),
    (Join-Path $ApplicationDirectory 'Logs')
)
foreach ($directory in $dataAndLogDirectories) {
    if (!(Test-Path -LiteralPath $directory)) { continue }
    if (!(Test-Path -LiteralPath $directory -PathType Container)) { throw "Cartella non valida: $directory" }
    $queue = [Collections.Generic.Queue[string]]::new()
    $queue.Enqueue($directory)
    while ($queue.Count -gt 0) {
        $current = $queue.Dequeue()
        Assert-RistoManagerPath $current
        foreach ($entry in Get-ChildItem -LiteralPath $current -Force) {
            Assert-RistoManagerPath $entry.FullName
            if ($entry.PSIsContainer) { $queue.Enqueue($entry.FullName) }
        }
    }
}

$localGroup = Get-LocalGroup -Name $GroupName -ErrorAction SilentlyContinue
$groupWillExist = $null -ne $localGroup
if (-not $groupWillExist) {
    if ($PSCmdlet.ShouldProcess($GroupName, 'Creare il gruppo Windows locale')) {
        $localGroup = New-LocalGroup -Name $GroupName -Description 'Account autorizzati a usare i dati locali di RistoManager.'
        $groupWillExist = $true
    }
    else {
        $groupWillExist = $WhatIfPreference
    }
}

foreach ($accountSid in $accounts) {
    $account = $accountSid.Translate([Security.Principal.NTAccount]).Value
    if (-not $groupWillExist) {
        continue
    }

    if ($WhatIfPreference -and $null -eq $localGroup) {
        $null = $PSCmdlet.ShouldProcess($account, "Aggiungere l'account al gruppo $GroupName")
        continue
    }

    $isMember = Get-LocalGroupMember -Group $GroupName -ErrorAction Stop |
        Where-Object { $_.SID.Value -eq $accountSid.Value } |
        Select-Object -First 1

    if ($null -eq $isMember -and $PSCmdlet.ShouldProcess($account, "Aggiungere l'account al gruppo $GroupName")) {
        Add-LocalGroupMember -Group $GroupName -Member $accountSid.Value
    }
}

if (-not $groupWillExist) { return }

# Replace the DACL only in the two installer-managed trees. A deny for Users
# would also block authorized users who belong to both groups.
foreach ($directory in $dataAndLogDirectories) {
    if (-not $PSCmdlet.ShouldProcess($directory, "Configurare ACL dedicate per $GroupName e ripristinare l'ereditarieta' dei discendenti")) {
        continue
    }
    $null = [IO.Directory]::CreateDirectory($directory)
    Assert-RistoManagerPath $directory
    $pending = [Collections.Generic.Queue[string]]::new()
    $pending.Enqueue($directory)
    while ($pending.Count -gt 0) {
        $path = $pending.Dequeue()
        Assert-RistoManagerPath $path
        $acl = Get-Acl -LiteralPath $path
        $isRoot = $path -eq $directory
        $acl.SetAccessRuleProtection($isRoot, $false)
        foreach ($rule in $acl.GetAccessRules($true, $false, [Security.Principal.SecurityIdentifier])) {
            $acl.RemoveAccessRuleSpecific($rule)
        }
        if ($isRoot) {
            foreach ($sid in @('S-1-5-18', 'S-1-5-32-544', $localGroup.SID.Value)) {
                $rights = if ($sid -eq $localGroup.SID.Value) { 'Modify' } else { 'FullControl' }
                $acl.AddAccessRule([Security.AccessControl.FileSystemAccessRule]::new(
                    [Security.Principal.SecurityIdentifier]::new($sid), $rights,
                    'ContainerInherit, ObjectInherit', 'None', 'Allow'))
            }
        }
        Set-Acl -LiteralPath $path -AclObject $acl
        if (Test-Path -LiteralPath $path -PathType Container) {
            foreach ($child in Get-ChildItem -LiteralPath $path -Force) {
                $pending.Enqueue($child.FullName)
            }
        }
    }
}
