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
    [string]$ApplicationDirectory = (Join-Path $env:ProgramData 'RistoManager'),

    [Parameter()]
    [ValidateNotNullOrEmpty()]
    [string]$GroupName = 'RistoManagerDataUsers',

    [Parameter(Mandatory = $true)]
    [ValidateNotNullOrEmpty()]
    [string[]]$Member
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$principal = [Security.Principal.WindowsPrincipal]::new($identity)
if (-not $WhatIfPreference -and -not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Eseguire il provisioning dei permessi da un processo elevato, normalmente avviato dall''installer.'
}

Import-Module Microsoft.PowerShell.LocalAccounts -ErrorAction Stop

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

foreach ($account in $Member) {
    if (-not $groupWillExist) {
        continue
    }

    if ($WhatIfPreference -and $null -eq $localGroup) {
        $null = $PSCmdlet.ShouldProcess($account, "Aggiungere l'account al gruppo $GroupName")
        continue
    }

    $accountSid = ([Security.Principal.NTAccount]::new($account)).Translate(
        [Security.Principal.SecurityIdentifier])
    $isMember = Get-LocalGroupMember -Group $GroupName -ErrorAction Stop |
        Where-Object { $_.SID.Value -eq $accountSid.Value } |
        Select-Object -First 1

    if ($null -eq $isMember -and $PSCmdlet.ShouldProcess($account, "Aggiungere l'account al gruppo $GroupName")) {
        Add-LocalGroupMember -Group $GroupName -Member $account
    }
}

$dataAndLogDirectories = @(
    (Join-Path $ApplicationDirectory 'Data'),
    (Join-Path $ApplicationDirectory 'Logs')
)

foreach ($directory in $dataAndLogDirectories) {
    if (-not (Test-Path -LiteralPath $directory -PathType Container)) {
        if ($PSCmdlet.ShouldProcess($directory, 'Creare la directory applicativa')) {
            $null = New-Item -ItemType Directory -Path $directory -Force
        }
    }

    $qualifiedGroupName = "$env:COMPUTERNAME\$GroupName"
    $grant = "${qualifiedGroupName}:(OI)(CI)M"
    if ($PSCmdlet.ShouldProcess($directory, "Assegnare Modify a $qualifiedGroupName")) {
        & "$env:SystemRoot\System32\icacls.exe" $directory '/grant' $grant '/T' '/C' '/Q'
        if ($LASTEXITCODE -ne 0) {
            throw "icacls non è riuscito ad assegnare i permessi a '$directory' (codice $LASTEXITCODE)."
        }
    }
}
