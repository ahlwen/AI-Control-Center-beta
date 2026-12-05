param([Parameter(Mandatory=$true)][string]$Output)
$ErrorActionPreference='Stop'
$d=Split-Path $PSScriptRoot
$q=(New-Item -ItemType Directory (Join-Path $Output ('vpn-'+[guid]::NewGuid().ToString('N').Substring(0,8)))).FullName
$c="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
Copy-Item "$d/publish/AIControlCenter.exe*" $q
& $c /nologo "/out:$q\VpnFixture.exe" "$PSScriptRoot\VpnFixture.cs"
if($LASTEXITCODE){throw 'VPN fixture build failed'}
& $c /nologo "/out:$q\Integration.exe" "/reference:$q\AIControlCenter.exe" /reference:System.Windows.Forms.dll /reference:System.Drawing.dll "$PSScriptRoot\VpnExitChecks.cs"
if($LASTEXITCODE){throw 'VPN exit harness build failed'}
$previous=$env:ACC_TEST_DIR
try{$env:ACC_TEST_DIR=$q;foreach($mode in "corrected","window","tray","dialog"){& "$q/Integration.exe" $q $mode;if($LASTEXITCODE){throw "Tailscale shutdown checks failed for $mode"}}}
finally{$env:ACC_TEST_DIR=$previous}
