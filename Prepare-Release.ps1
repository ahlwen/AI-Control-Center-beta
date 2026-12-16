param(
    [Parameter(Mandatory=$true)][ValidatePattern('^v(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$')][string]$Tag,
    [Parameter(Mandatory=$true)][string]$Destination,
    [switch]$UseExistingBuild
)
$ErrorActionPreference='Stop'
if (!$UseExistingBuild) { & (Join-Path $PSScriptRoot Build-Windows.ps1) }
$exe=Join-Path $PSScriptRoot 'publish/AIControlCenter.exe'
$id=[Reflection.AssemblyName]::GetAssemblyName($exe)
if($id.Name -ne 'AIControlCenter' -or $id.Version.Revision -ne 0 -or ('v'+$id.Version.ToString(3)) -cne $Tag){throw 'Release tag does not match the compiled application.'}
$folder=New-Item -Force -ItemType Directory $Destination
$name="AI-Control-Center-$Tag-Windows-x64.zip"
$zip=Join-Path $folder.FullName $name
if((Test-Path $zip) -or (Test-Path ($zip+'.sha256'))){throw 'Choose an empty release destination.'}
& (Join-Path $PSScriptRoot Package-Public.ps1) -Destination $zip
$hash=(Get-FileHash -Algorithm SHA256 -LiteralPath $zip).Hash.ToLowerInvariant()
[IO.File]::WriteAllText($zip+'.sha256',"$hash  $name"+[Environment]::NewLine,[Text.Encoding]::ASCII)
Write-Output "$hash  $name"

