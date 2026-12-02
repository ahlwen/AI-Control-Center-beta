param([Parameter(Mandatory=$true)][string]$Output)
$ErrorActionPreference='Stop'
$project=Split-Path $PSScriptRoot
$dir=New-Item -ItemType Directory (Join-Path $Output ('support-'+[guid]::NewGuid()))
Copy-Item "$project/publish/AIControlCenter.exe*" $dir
$csc=Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
& $csc /nologo /platform:x64 "/out:$dir\Integration.exe" "/reference:$dir\AIControlCenter.exe" /reference:System.IO.Compression.dll /reference:System.Windows.Forms.dll /reference:System.Drawing.dll (Join-Path $PSScriptRoot SupportChecks.cs)
if($LASTEXITCODE){throw 'Support harness build failed'}
& "$dir\Integration.exe" $dir.FullName "$project/assets/branding/cottage.jpg"
if($LASTEXITCODE){throw 'Backup and diagnostics checks failed'}
