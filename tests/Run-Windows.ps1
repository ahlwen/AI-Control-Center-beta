param([switch]$UseExistingBuild)
$ErrorActionPreference='Stop'
$project=Split-Path $PSScriptRoot
if (!$UseExistingBuild) { & (Join-Path $project 'Build-Windows.ps1') }
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$fixtureDir=Join-Path $env:TEMP ('ACC fixture & 100% -'+[guid]::NewGuid())
New-Item -ItemType Directory $fixtureDir | Out-Null
$previousPath=$env:PATH
$previousTestDir=$env:ACC_TEST_DIR
try {
    $env:ACC_TEST_DIR=$fixtureDir
    $env:PATH="$fixtureDir;$previousPath"
    & $compiler '/nologo' '/platform:x64' "/out:$fixtureDir\ollama.exe" "$PSScriptRoot\Fixture.cs"
    if($LASTEXITCODE){throw 'Fixture compilation failed.'}
    & $compiler '/nologo' '/platform:x64' "/out:$fixtureDir\VpnFixture.exe" "$PSScriptRoot\VpnFixture.cs"
    if($LASTEXITCODE){throw 'VPN fixture compilation failed.'}
    & $compiler '/nologo' '/platform:x64' '/target:winexe' "/out:$fixtureDir\TrayFixture.exe" "$PSScriptRoot\TrayFixture.cs"
    if($LASTEXITCODE){throw 'Tray fixture compilation failed.'}
    & $compiler /nologo /platform:x64 /target:winexe "/out:$fixtureDir\WorkflowFixture.exe" "$PSScriptRoot\WorkflowFixture.cs"
    & $compiler /nologo /platform:x64 /target:winexe "/out:$fixtureDir\RisuFixture.exe" /reference:System.Windows.Forms.dll "$PSScriptRoot\RisuFixture.cs"
    if($LASTEXITCODE){throw "RisuAI fixture build failed"}
    if($LASTEXITCODE){throw "Workflow fixture compilation failed"}
    Copy-Item "$fixtureDir\ollama.exe" "$fixtureDir\python.exe"
    Copy-Item "$project\publish\AIControlCenter.exe","$project\publish\AIControlCenter.exe.config" $fixtureDir
    Set-Content "$fixtureDir\main.py" '# simulated by Fixture.cs'
    Set-Content "$fixtureDir\Start.bat" "@echo off`r`nnode server.js %*"
    $js=@'
const fs=require('fs');
fs.appendFileSync('tavern.count','1\n');
const port=Number(process.argv[process.argv.indexOf('--port')+1]);
require('http').createServer((req,res)=>res.end('fixture')).listen(port,'127.0.0.1',()=>fs.writeFileSync(port+'.pid',String(process.pid)));
'@
    Set-Content "$fixtureDir\server.js" $js
    Set-Content "$fixtureDir\different.js" $js
    & $compiler '/nologo' '/platform:x64' "/reference:$fixtureDir\AIControlCenter.exe" /reference:System.Net.Http.dll '/reference:System.Windows.Forms.dll' '/reference:System.Drawing.dll' "/out:$fixtureDir\Integration.exe" "$PSScriptRoot\Integration.cs" "$PSScriptRoot\Features.cs" "$PSScriptRoot\WorkflowChecks.cs" "$PSScriptRoot\Portability.cs" "$PSScriptRoot\SecurityChecks.cs"
    if($LASTEXITCODE){throw 'Test harness compilation failed.'}
    & "$fixtureDir\Integration.exe" $fixtureDir
    if($LASTEXITCODE){throw "Integration tests failed. Fixture folder: $fixtureDir"}
} finally {
    $env:PATH=$previousPath
    $env:ACC_TEST_DIR=$previousTestDir
}
