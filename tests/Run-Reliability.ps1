param([Parameter(Mandatory=$true)][string]$Python, [switch]$UseExistingBuild)
$ErrorActionPreference='Stop'
$project=Split-Path $PSScriptRoot
$folder=Join-Path $env:TEMP ('ACC-reliability-'+[guid]::NewGuid())
New-Item -ItemType Directory $folder | Out-Null
if (!$UseExistingBuild) { & (Join-Path $project 'Build-Windows.ps1') }
Copy-Item "$project/publish/AIControlCenter.exe*" $folder
$csc=Join-Path $env:windir 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
& $csc /nologo /platform:x64 "/out:$folder\Integration.exe" "/reference:$folder\AIControlCenter.exe" /reference:System.Windows.Forms.dll /reference:System.Net.Http.dll "$PSScriptRoot\ReliabilityChecks.cs"
if($LASTEXITCODE){throw 'Reliability fixture build failed'}
$previousTestDir=$env:ACC_TEST_DIR
try {
    $env:ACC_TEST_DIR=$folder
    & "$folder\Integration.exe" $folder $Python
    if($LASTEXITCODE){throw 'Reliability checks failed'}
} finally { $env:ACC_TEST_DIR=$previousTestDir }
