#requires -Version 7.2
# Inspect embedded resources and MSI with read-only APIs. Never run Setup or custom actions.
param([Parameter(Mandatory)][string]$Stage, [Parameter(Mandatory)][version]$Version)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$Stage = (Resolve-Path -LiteralPath $Stage).Path
$setup = "$Stage/RistoManager-$Version-win-x64-Setup.exe"
$msi = "$Stage/RistoManager.msi"
[string]$verify = Join-Path $Stage ("verify-" + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $verify
$assembly = [Reflection.Assembly]::LoadFile($setup)
$hashes = @{
    'RistoManager.msi' = (Get-FileHash -LiteralPath $msi).Hash
    'Set-RistoManagerDataAccess.ps1' = (Get-FileHash -LiteralPath "$PSScriptRoot/../scripts/Set-RistoManagerDataAccess.ps1").Hash
    'vc_redist.x64.exe' = '7ACA0477C32519E54D888102ECF02495C8C05F83D61858A73BF75958DDC29835'
}
foreach ($key in $hashes.Keys) {
    $stream = $assembly.GetManifestResourceStream($key)
    try {
        if ((Get-FileHash -InputStream $stream).Hash -ne $hashes[$key]) { throw "Risorsa non valida: $key" }
    } finally { $stream.Dispose() }
}
if ((Get-Content "$setup.sha256" -Raw).Trim() -ne "$((Get-FileHash $setup).Hash)  $([IO.Path]::GetFileName($setup))") {
    throw 'SHA-256 setup non valido'
}
Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
public static class ReadOnlyMsi {
    [DllImport("msi.dll", CharSet=CharSet.Unicode)] static extern uint MsiOpenDatabase(string path, IntPtr mode, out uint handle);
    [DllImport("msi.dll", CharSet=CharSet.Unicode)] static extern uint MsiDatabaseOpenView(uint db, string sql, out uint view);
    [DllImport("msi.dll")] static extern uint MsiViewExecute(uint view, uint record);
    [DllImport("msi.dll")] static extern uint MsiViewFetch(uint view, out uint record);
    [DllImport("msi.dll")] static extern uint MsiRecordReadStream(uint record, uint field, [Out] byte[] buffer, ref uint size);
    [DllImport("msi.dll")] static extern uint MsiCloseHandle(uint handle);
    static void Check(uint result) { if (result != 0) throw new IOException("MSI error " + result); }
    public static void ExtractCabinet(string path, string target) {
        uint db = 0, view = 0, record = 0;
        try {
            Check(MsiOpenDatabase(path,IntPtr.Zero,out db));
            Check(MsiDatabaseOpenView(db,"SELECT Data FROM _Streams WHERE Name='payload.cab'",out view));
            Check(MsiViewExecute(view,0));
            Check(MsiViewFetch(view,out record));
            using(var file = new FileStream(target,FileMode.CreateNew)) {
                var buffer = new byte[65536];
                while (true) {
                    uint size = (uint)buffer.Length;
                    Check(MsiRecordReadStream(record,1,buffer,ref size));
                    if (size==0) break;
                    file.Write(buffer,0,(int)size);
                }
            }
        } finally { MsiCloseHandle(record); MsiCloseHandle(view); MsiCloseHandle(db); }
    }
}
'@
[ReadOnlyMsi]::ExtractCabinet($msi,"$verify/payload.cab")
& "$env:windir/System32/expand.exe" '-F:*' "$verify/payload.cab" $verify > "$verify/expand.log"
if ($LASTEXITCODE) { throw 'Archivio CAB non leggibile' }

$installer = New-Object -ComObject WindowsInstaller.Installer
# OpenPackage with IgnoreMachineState plus costing only. No InstallInitialize or execution.
$session = $installer.GetType().InvokeMember('OpenPackage','InvokeMethod',$null,$installer,@($msi,1))
foreach ($action in 'CostInitialize','FileCost','CostFinalize') {
    if ($session.GetType().InvokeMember('DoAction','InvokeMethod',$null,$session,@($action)) -ne 1) {
        throw "Calcolo MSI non riuscito: $action"
    }
}
foreach ($pair in @{
    AppDir = (Join-Path ([Environment]::GetFolderPath('ProgramFiles')) 'RistoManager')
    ProductVersion = $Version.ToString()
    ALLUSERS = '1'
    UpgradeCode = '{78FFD75E-37C4-489C-BBDE-DB80763C6B1E}'
}.GetEnumerator()) {
    $value = $session.GetType().InvokeMember('Property','GetProperty',$null,$session,@($pair.Key))
    if ($value.TrimEnd('\') -ne $pair.Value) { throw "Proprietà MSI non valida: $($pair.Key) = $value" }
}
$db = $installer.GetType().InvokeMember('OpenDatabase','InvokeMethod',$null,$installer,@($msi,0))
foreach ($table in 'File','Property','Upgrade','Component','Directory','InstallExecuteSequence','Shortcut','LaunchCondition','Media','FeatureComponents') {
    $db.GetType().InvokeMember('Export','InvokeMethod',$null,$db,@($table,$verify,"$table.idt"))
    $actual = Get-Content "$verify/$table.idt" | Select-Object -Skip 3
    $expected = Get-Content "$Stage/tables/$table.idt" | Select-Object -Skip 3
    if (Compare-Object $expected $actual) { throw "Tabella MSI inattesa: $table" }
}
$payload = Get-ChildItem "$Stage/app" -File -Recurse | Sort-Object FullName
$rows = @(Get-Content "$verify/File.idt" | Select-Object -Skip 3)
if ($rows.Count -ne $payload.Count) { throw 'Numero file non valido' }
foreach ($row in $rows) {
    $values = $row.Split([char]9)
    $item = $payload[[int]$values[7]-1]
    if ($values[2].Split('|')[-1] -ne $item.Name -or (Get-FileHash "$verify/$($values[0])").Hash -ne (Get-FileHash $item.FullName).Hash) {
        throw "Contenuto non valido: $($item.Name)"
    }
}
Write-Output "Setup, risorse, tabelle MSI e $($rows.Count) file CAB verificati."
