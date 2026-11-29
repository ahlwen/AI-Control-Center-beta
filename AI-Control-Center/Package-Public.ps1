param([Parameter(Mandatory=$true)][string]$Destination)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$files=@('publish/AIControlCenter.exe','publish/AIControlCenter.exe.config','distribution/README.txt','distribution/CHANGELOG.txt','LICENSE')
$target=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Destination)
$temporary=$target+'.'+[Guid]::NewGuid().ToString('N')+'.tmp'
try {
$archive=[IO.Compression.ZipFile]::Open($temporary,'Create')
try {
    foreach($file in $files){
        $source=Join-Path $PSScriptRoot $file
        [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive,$source,[IO.Path]::GetFileName($source)) | Out-Null
    }
} finally { $archive.Dispose() }
[IO.File]::Move($temporary,$target)
} finally {
    if ([IO.File]::Exists($temporary)) { [IO.File]::Delete($temporary) }
}

