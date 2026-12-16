# GitHub's Windows runner is an administrator. The production recovery worker
# requires an ordinary token, including when it runs inside a disposable fixture.
param([string]$ResultDirectory, [switch]$VerifyRelease)
$ErrorActionPreference = 'Stop'
$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$elevated = ([Security.Principal.WindowsPrincipal]$identity).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
$test = Join-Path $PSScriptRoot 'Run-Updates.ps1'

$options = @('-UseExistingBuild')
if ($VerifyRelease) { $options += '-VerifyRelease' }
if ($ResultDirectory) {
    # runas starts asynchronously. Publish the result only after the log is closed.
    $code = 1
    $log = Join-Path $ResultDirectory 'fixture.log'
    try {
        if ($elevated) { throw 'The update fixture still has administrator privileges.' }
        & "$PSHOME\powershell.exe" -NoProfile -NonInteractive -File $test @options *> $log
        $code = $LASTEXITCODE
    } catch {
        $_ | Out-File -FilePath $log -Append
    }
    Set-Content -LiteralPath "$ResultDirectory\exit.tmp" -Value $code
    Move-Item -LiteralPath "$ResultDirectory\exit.tmp" -Destination "$ResultDirectory\exit.txt"
    exit $code
}

if (!$elevated) {
    & $test -UseExistingBuild -VerifyRelease:$VerifyRelease
    return
}

$dir = (New-Item -ItemType Directory -Path (Join-Path $env:RUNNER_TEMP ([guid]::NewGuid().ToString('N')))).FullName
# Windows SAFER 0x20000 is the standard-user trust level. Retain the runner's
# identity so the fixture can access its own workspace and private temp files.
$command = 'powershell.exe -NoProfile -NonInteractive -File \"{0}\" -ResultDirectory \"{1}\"' -f $PSCommandPath,$dir
if ($VerifyRelease) { $command += ' -VerifyRelease' }
& "$env:WINDIR\System32\runas.exe" /trustlevel:0x20000 $command
if ($LASTEXITCODE) { throw "Could not start the standard-user update fixture ($LASTEXITCODE)." }
$deadline = [DateTime]::UtcNow.AddMinutes(5)
while (!(Test-Path -LiteralPath "$dir\exit.txt") -and [DateTime]::UtcNow -lt $deadline) {
    Start-Sleep -Seconds 1
}
if (Test-Path -LiteralPath "$dir\fixture.log") { Get-Content -LiteralPath "$dir\fixture.log" }
if (!(Test-Path -LiteralPath "$dir\exit.txt")) { throw 'Standard-user update fixture timed out.' }
if ((Get-Content -LiteralPath "$dir\exit.txt" -Raw).Trim() -ne '0') { throw 'Standard-user update fixture failed.' }
