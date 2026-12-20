$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) {
    throw 'The .NET Framework C# compiler was not found. Install Visual Studio Build Tools or the .NET Framework developer tools.'
}
$outDir = Join-Path $projectRoot 'publish'
New-Item -ItemType Directory -Force -Path $outDir | Out-Null
$icon = Join-Path $projectRoot 'assets\branding\ai-control-center.ico'
$compilerArgs = @(
    ('/win32icon:' + $icon), ('/resource:' + $icon + ',AIControlCenter.ico'),
    ('/resource:' + (Join-Path $projectRoot 'assets\branding\arcane-workshop.jpg') + ',ArcaneWorkshop.jpg'),
    ('/win32manifest:' + (Join-Path $projectRoot 'app.manifest')),
    ('/resource:' + (Join-Path $projectRoot 'assets/branding/orbital.jpg') + ',orbital.jpg'), ('/resource:' + (Join-Path $projectRoot 'assets/branding/cottage.jpg') + ',cottage.jpg'),
    '/nologo', '/target:winexe', '/platform:x64', '/optimize+',
    ('/out:' + (Join-Path $outDir 'AIControlCenter.exe')),
    '/reference:System.IO.Compression.dll', '/reference:Microsoft.CSharp.dll', '/reference:System.Runtime.Serialization.dll', '/reference:System.ServiceProcess.dll', '/reference:System.dll', '/reference:System.Core.dll', '/reference:System.Drawing.dll',
    '/reference:System.Windows.Forms.dll', '/reference:System.Management.dll', '/reference:System.Net.Http.dll',
    (Join-Path $projectRoot 'VisualTheme.cs'), (Join-Path $projectRoot 'ThemePainting.cs'), (Join-Path $projectRoot 'Personalization.cs'), (Join-Path $projectRoot 'ThemeEditor.cs'), (Join-Path $projectRoot 'ArcaneTheme.cs'), (Join-Path $projectRoot 'Workshop.cs'),
    (Join-Path $projectRoot 'ArcaneCyclesGame.cs'), (Join-Path $projectRoot 'ArcaneCyclesForm.cs'), (Join-Path $projectRoot 'ArcaneCyclesScore.cs'), (Join-Path $projectRoot 'ReleaseFeed.cs'), (Join-Path $projectRoot 'UpdateInstall.cs'), (Join-Path $projectRoot 'UpdatePanel.cs'), (Join-Path $projectRoot 'WorkflowEditor.cs'), (Join-Path $projectRoot 'WorkflowUI.cs'), (Join-Path $projectRoot 'ServiceTabs.cs'), (Join-Path $projectRoot 'TabManager.cs'), (Join-Path $projectRoot 'Workflows.cs'), (Join-Path $projectRoot 'WorkflowRuntime.cs'),
    (Join-Path $projectRoot 'PortableProfile.cs'), (Join-Path $projectRoot 'SupportReport.cs'), (Join-Path $projectRoot 'SupportUI.cs'), (Join-Path $projectRoot 'ProfileFiles.cs'), (Join-Path $projectRoot 'Safety.cs'), (Join-Path $projectRoot 'WindowsForChrome.cs'), (Join-Path $projectRoot 'Tailscale.cs'), (Join-Path $projectRoot 'Dashboard.cs'), (Join-Path $projectRoot 'VpnDesktop.cs'), (Join-Path $projectRoot 'Installations.cs'), (Join-Path $projectRoot 'Setup.cs'), (Join-Path $projectRoot 'Desktop.cs'), (Join-Path $projectRoot 'RisuAI.cs'), (Join-Path $projectRoot 'Maintenance.cs'), (Join-Path $projectRoot 'Identity.cs'), (Join-Path $projectRoot 'Lifecycle.cs'), (Join-Path $projectRoot 'AIControlCenter.cs')
)
& $compiler $compilerArgs
if ($LASTEXITCODE -ne 0) { throw "Compiler failed with exit code $LASTEXITCODE" }
Copy-Item -LiteralPath (Join-Path $projectRoot 'AIControlCenter.exe.config') -Destination $outDir -Force
Write-Host "Built: $(Join-Path $outDir 'AIControlCenter.exe')"
