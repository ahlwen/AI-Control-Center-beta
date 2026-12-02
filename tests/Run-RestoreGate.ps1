# Run after Run-Support.ps1, which prepares a disposable CLI that records any invocation.
param([Parameter(Mandatory=$true)][string]$Fixture,[Parameter(Mandatory=$true)][string]$Executable)
$ErrorActionPreference='Stop'
$homeBefore=$env:USERPROFILE
$localBefore=$env:LOCALAPPDATA
$roamingBefore=$env:APPDATA
try {
    $env:USERPROFILE=(New-Item -ItemType Directory (Join-Path (Split-Path $Fixture) ('g'+[guid]::NewGuid().ToString('N').Substring(0,4)))).FullName
    $env:LOCALAPPDATA=Join-Path $env:USERPROFILE 'AppData/Local'
    $env:APPDATA=Join-Path $env:USERPROFILE 'AppData/Roaming'
    [void][IO.Directory]::CreateDirectory($env:LOCALAPPDATA);$local=& "$env:WINDIR/System32/WindowsPowerShell/v1.0/powershell.exe" -NoProfile -Command '[Environment]::GetFolderPath([Environment+SpecialFolder]::LocalApplicationData,[Environment+SpecialFolderOption]::DoNotVerify)'
    if(!$local -or !$local.StartsWith($env:USERPROFILE+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Disposable Windows profile could not be verified'}
    $profileDir=New-Item -ItemType Directory "$local/AIControlCenter" -Force
    Copy-Item "$Fixture/origin/settings.xml","$Fixture/origin/workflows.xml" -Destination $profileDir
    Copy-Item "$Fixture/full.accbackup" "$profileDir/restore.pending"
    $exe=Get-Item $Executable
    foreach($probe in @($false,$true)){
        if($probe){$process=Start-Process $exe.FullName -WorkingDirectory $exe.DirectoryName -ArgumentList @('--update-probe',[guid]::NewGuid().ToString('N')) -PassThru -WindowStyle Hidden}
        else{$process=Start-Process $exe.FullName -WorkingDirectory $exe.DirectoryName -PassThru -WindowStyle Hidden}
        try{
            if($probe){
                if(!$process.WaitForExit(5000) -or $process.ExitCode -ne 1){throw 'Pending restore did not block updater startup handshake'}
            }else{
                for($i=0;$i -lt 100;$i++){Start-Sleep -Milliseconds 70;$process.Refresh();if($process.MainWindowTitle -eq 'Restore review'){break}}
                if($process.MainWindowTitle -ne 'Restore review'){throw 'Expected native restore review before dashboard creation'}
            }
            if((Test-Path "$Fixture/origin/invoked") -or !(Test-Path "$profileDir/restore.pending")){throw 'Fixture executed or pending configuration was activated'}
        }finally{if(!$process.HasExited){$process.Kill();$process.WaitForExit()};$process.Dispose()}
    }
    'PASS native production entry point stops at restore review with the configured CLI unexecuted'
    'PASS native updater startup handshake exits without activating a pending restore'
}finally{$env:USERPROFILE=$homeBefore;$env:LOCALAPPDATA=$localBefore;$env:APPDATA=$roamingBefore}
