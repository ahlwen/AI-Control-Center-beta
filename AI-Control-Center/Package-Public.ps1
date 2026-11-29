param([Parameter(Mandatory=$true)][string]$Destination)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$files=@('publish/AIControlCenter.exe','publish/AIControlCenter.exe.config','distribution/README.txt','distribution/CHANGELOG.txt','LICENSE')
$archive=[IO.Compression.ZipFile]::Open($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Destination),'Create')
try {
    foreach($file in $files){
        $source=Join-Path $PSScriptRoot $file
        [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive,$source,[IO.Path]::GetFileName($source)) | Out-Null
    }
} finally { $archive.Dispose() }

