$ErrorActionPreference='Stop'
$project=Split-Path $PSScriptRoot
$temp=New-Item -ItemType Directory (Join-Path $env:TEMP ('ACC-cycles-'+[guid]::NewGuid()))
Copy-Item "$project/publish/AIControlCenter.exe*" $temp
$csc=Join-Path $env:windir 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
& $csc /nologo /platform:x64 "/out:$temp/Integration.exe" "/reference:$temp/AIControlCenter.exe" /reference:System.IO.Compression.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll (Join-Path $PSScriptRoot "CyclesChecks.cs")
if($LASTEXITCODE){throw 'Cycles harness failed to compile'}
& "$temp/Integration.exe" "$temp"
if($LASTEXITCODE){throw 'Cycles checks failed'}
