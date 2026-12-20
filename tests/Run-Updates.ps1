param([switch]$UseExistingBuild, [switch]$VerifyRelease)
$ErrorActionPreference='Stop'
$project=Split-Path $PSScriptRoot
$temp=New-Item -ItemType Directory (Join-Path $env:TEMP ('ACC-update-tests-'+[guid]::NewGuid().ToString('N')))
$old=New-Item -ItemType Directory (Join-Path $temp old)
$fixture=New-Item -ItemType Directory (Join-Path $temp fixture)
if (!$UseExistingBuild) { & (Join-Path $project 'Build-Windows.ps1') }
$candidate=[Reflection.AssemblyName]::GetAssemblyName((Join-Path $project 'publish/AIControlCenter.exe')).Version
if ($VerifyRelease) {
    $baseline=Import-PowerShellDataFile "$PSScriptRoot/UpgradeBaseline.psd1"
    $prior=Join-Path $project "prior/AI-Control-Center-$($baseline.Tag)-Windows-x64.zip"
    if ((Get-FileHash -LiteralPath $prior -Algorithm SHA256).Hash -ne $baseline.Sha256) {
        throw 'Published baseline archive does not match the pinned GitHub release digest.'
    }
    Expand-Archive -LiteralPath $prior -DestinationPath $old.FullName
    $previous=[Reflection.AssemblyName]::GetAssemblyName((Join-Path $old 'AIControlCenter.exe')).Version
    if ("v$($previous.ToString(3))" -cne $baseline.Tag -or $previous -ge $candidate) { throw 'Incorrect upgrade baseline version.' }
    $package=Join-Path $project "artifacts/AI-Control-Center-v$($candidate.ToString(3))-Windows-x64.zip"
    $newer=Join-Path $project 'publish'
    if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted') {
        throw 'Release verification requires a disposable GitHub-hosted Windows profile.'
    }
    $localAppData=[Environment]::GetFolderPath([Environment+SpecialFolder]::LocalApplicationData)
    if ([string]::IsNullOrWhiteSpace($localAppData)) { throw 'Windows did not provide the runner LocalAppData folder.' }
    $profilePath=Join-Path $localAppData 'AIControlCenter'
    if (Test-Path -LiteralPath $profilePath) { throw 'Release verification requires a fresh runner AIControlCenter profile.' }
    $previewDir=New-Item -ItemType Directory -Path $profilePath
} else {
    $previewDir=New-Item -ItemType Directory (Join-Path $old 'fixture-profile')
    Copy-Item "$project/publish/AIControlCenter.exe*" $old
    Copy-Item "$project/*.cs","$project/*.config","$project/app.manifest","$project/Build-Windows.ps1" $fixture
    Copy-Item "$project/assets" $fixture -Recurse
    $main=Join-Path $fixture AIControlCenter.cs
    $text=[IO.File]::ReadAllText($main).Replace($candidate.ToString(3),"$($candidate.Major).$($candidate.Minor).$($candidate.Build+1)").Replace('string config=null;', 'string config=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"fixture-profile","settings.xml");').Replace('Local\AIControlCenter-v1.1','Local\ACC-fixture-'+[guid]::NewGuid())
    [IO.File]::WriteAllText($main,$text)
    & "$fixture/Build-Windows.ps1"
    $newer=Join-Path $fixture publish
}
$compiler=Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
& $compiler /nologo /platform:x64 "/out:$temp/ollama.exe" (Join-Path $project "tests\Fixture.cs")
if($LASTEXITCODE){throw 'Service fixture build failed'}
$socket=[Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback,0)
$socket.Start();$port=$socket.LocalEndpoint.Port;$socket.Stop()
$info=[Diagnostics.ProcessStartInfo]::new((Join-Path $temp ollama.exe),'serve')
$info.UseShellExecute=$false;$info.CreateNoWindow=$true
$info.EnvironmentVariables['OLLAMA_HOST']="127.0.0.1:$port"
$info.EnvironmentVariables['ACC_TEST_DIR']=$temp.FullName
$process=[Diagnostics.Process]::Start($info)
try{
    $asm=[Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Join-Path $old AIControlCenter.exe)))
    $settings=$asm.CreateInstance('AIControlCenter.AppSettings')
    $settings.ManageTavern=$false;$settings.ManageComfy=$false;$settings.ManageVpn=$false
    $settings.ManageOllama=$true;$settings.OllamaPort=$port;$settings.OllamaDirectory=$temp.FullName;$settings.OllamaExe=$info.FileName
    $settings.SelectedTheme='1234567890abcdef1234567890abcdef'
    $settings.StopOnExit=$true;$settings.AutoStartOllama=$true
    $stream=[IO.File]::Create((Join-Path $previewDir settings.xml))
    try{[Xml.Serialization.XmlSerializer]::new($settings.GetType()).Serialize($stream,$settings)}finally{$stream.Dispose()}
    [IO.File]::WriteAllText((Join-Path $previewDir workflows.xml),'<Workflows><Presets><StartupPreset><Id>fixture</Id><Name>Fixture</Name><Members><string>ollama</string></Members></StartupPreset></Presets><ActiveId>fixture</ActiveId><DefaultId>fixture</DefaultId></Workflows>')
    Copy-Item "$old/AIControlCenter.exe" $temp
    & $compiler /nologo /platform:x64 "/reference:$temp/AIControlCenter.exe" /reference:System.Windows.Forms.dll /reference:System.IO.Compression.dll /reference:System.Net.Http.dll /reference:System.Runtime.Serialization.dll "/out:$temp/Integration.exe" (Join-Path $project "tests\UpdateChecks.cs")
    if($LASTEXITCODE){throw 'Update harness build failed'}
    if ($VerifyRelease) {
        & "$temp/Integration.exe" $old.FullName $newer $previewDir.FullName $package
    } else {
        & "$temp/Integration.exe" $old.FullName $newer $previewDir.FullName
    }
    if($LASTEXITCODE){throw 'Update lifecycle checks failed'}
    if($process.HasExited -or @(Get-Content (Join-Path $temp ollama.count)).Count -ne 1){throw 'Service interrupted during update'}
    Write-Output 'PASS configured external Windows service fixture retained its original process through update and probe exit'
}finally{
    if(!$process.HasExited){$process.Kill();$process.WaitForExit()}
    $process.Dispose()
}

