#requires -Version 7.4
# Launch only the published application, never the installer, with an isolated root for DB, backups and logs.
param([Parameter(Mandatory)][string]$Stage)
$ErrorActionPreference = 'Stop'
$app = (Resolve-Path -LiteralPath "$Stage/app").Path
$exe = Join-Path $app 'RistoManager.UI.exe'
$root = [IO.Directory]::CreateTempSubdirectory('RistoManager-Published-')
Write-Output "Test root: $($root.FullName)"
$db = Join-Path $root.FullName 'RistoManager/Data/ristomanager.db'
$settings = @{
    RistoManager__Database__RootDirectory = $root.FullName
    DOTNET_ROOT = $root.FullName
    DOTNET_ROOT_X64 = $root.FullName
    DOTNET_MULTILEVEL_LOOKUP = '0'
}
foreach ($attempt in 1,2) {
    $process = Start-Process -FilePath $exe -WorkingDirectory $root.FullName -Environment $settings -WindowStyle Hidden -PassThru
    try {
        $timer = [Diagnostics.Stopwatch]::StartNew()
        do {
            Start-Sleep -Milliseconds 250
            $process.Refresh()
            if ($process.HasExited) { throw "Chiusura inattesa: $($process.ExitCode)" }
            if ($timer.Elapsed.TotalSeconds -ge 40) { throw "Finestra non pronta: $($process.MainWindowTitle)" }
        } until ($process.MainWindowTitle -eq 'RistoManager' -and (Test-Path -LiteralPath $db))
        $core = $process.Modules | Where-Object ModuleName -eq 'coreclr.dll'
        if ($core.FileName -ne "$app\coreclr.dll") { throw 'Runtime locale non utilizzato' }
        if (!(Get-ChildItem "$($root.FullName)/RistoManager/Logs" -Filter 'log-*.txt')) { throw 'Log isolato assente' }
        Start-Sleep -Seconds 2
        if (!$process.CloseMainWindow() -or !$process.WaitForExit(15000) -or $process.ExitCode -ne 0) {
            throw 'Chiusura non riuscita'
        }
        if ($attempt -eq 1) { $created = (Get-Item $db).CreationTimeUtc }
        elseif ((Get-Item $db).CreationTimeUtc -ne $created) { throw 'Database sostituito alla riapertura' }
        Write-Output "Avvio $attempt OK. CoreCLR locale, database e log isolati."
    } finally {
        if (!$process.HasExited) { $process.Kill(); $process.WaitForExit() }
        $process.Dispose()
    }
}
if ($root.Parent.FullName -eq [IO.Path]::GetTempPath().TrimEnd('\') -and $root.Name.StartsWith('RistoManager-Published-') -and
    !($root.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
    $root.Delete($true)
}
