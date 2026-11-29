param([Parameter(Mandatory=$true)][string]$SourceSettings)
$ErrorActionPreference='Stop'
$project=Split-Path $PSScriptRoot
$folder=Join-Path $env:TEMP ('ACC-migration-'+[guid]::NewGuid())
New-Item -ItemType Directory $folder | Out-Null
$copy=Join-Path $folder 'settings.xml'
Copy-Item -LiteralPath $SourceSettings -Destination $copy
$originalHash=(Get-FileHash $copy).Hash
[xml]$before=Get-Content -LiteralPath $copy -Raw
$asm=[Reflection.Assembly]::LoadFrom((Join-Path $project 'publish\AIControlCenter.exe'))
$type=$asm.GetType('AIControlCenter.MainForm',$true)
$ctor=$type.GetConstructor([Reflection.BindingFlags]'Instance,NonPublic',$null,[type[]]@([string]),$null)
$form=$ctor.Invoke([object[]]@([string]$copy))
try {
    [xml]$after=Get-Content -LiteralPath $copy -Raw
    foreach($entry in $before.DocumentElement.ChildNodes) {
        if($entry.NodeType -ne 'Element'){continue}
        if($after.DocumentElement[$entry.Name].InnerText -cne $entry.InnerText){throw "Changed preference: $($entry.Name)"}
    }
    foreach($key in 'IncludeTavern','IncludeOllama','IncludeComfy','IncludeTailscale'){
        if(!$before.DocumentElement[$key]){
            $expected=if($key -eq 'IncludeComfy'){'false'}else{'true'}
            if($after.DocumentElement[$key].InnerText -ne $expected){throw "Incorrect migration for $key"}
        }
    }
    if((Get-FileHash $SourceSettings).Hash -ne $originalHash){throw 'Source settings changed'}
    if((Test-Path ($copy+'.pre-v1.4.bak')) -and (Get-FileHash ($copy+'.pre-v1.4.bak')).Hash -ne $originalHash){throw 'Pre-migration backup mismatch'}
    Write-Output 'PASS migrated a copy, preserved every existing preference, verified defaults and backup'
} finally { $form.Dispose() }

