$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
$project=Split-Path $PSScriptRoot
$asm=[Reflection.Assembly]::LoadFrom((Join-Path $project 'publish/AIControlCenter.exe'))
$internal=[Reflection.BindingFlags]'Static,NonPublic'
$type=$asm.GetType('AIControlCenter.RegisteredApp')
$tmp=New-Item -ItemType Directory (Join-Path $env:TEMP ('ACC shortcut '+[guid]::NewGuid()))
$target=Join-Path $tmp.FullName 'sample program.exe'
Copy-Item (Join-Path $project 'publish/AIControlCenter.exe') $target
$shell=New-Object -ComObject WScript.Shell
$link=$shell.CreateShortcut((Join-Path $tmp.FullName 'sample.lnk'))
$link.TargetPath=$target
$link.WorkingDirectory=$tmp.FullName
$link.Arguments='--preview'
$link.Save()
$app=$type.GetMethod('FromShortcut',$internal).Invoke($null,[object[]]@([string](Join-Path $tmp.FullName 'sample.lnk')))
if($app.Target -ne $target -or $app.Arguments -ne '--preview' -or $app.Directory -ne $tmp.FullName){throw 'Shortcut did not import its local target, arguments and working directory'}
Write-Output 'PASS imported local Windows shortcut for review without executing it'
$app.Name='Editor fixture'
$app.Mode='Process'
$app.Timeout=333
$editor=$asm.GetType('AIControlCenter.WorkflowEditor')
function Descendants($parent){
    foreach($child in $parent.Controls){$child;Descendants $child}
}
$timer=New-Object Windows.Forms.Timer
$timer.Interval=150
$script:editorProblem=''
$timer.Add_Tick({
    $timer.Stop()
    $dialog=[Windows.Forms.Application]::OpenForms | Where-Object Text -eq 'Custom application' | Select-Object -First 1
    try {
        if(!$dialog){throw 'Editor missing'}
        $controls=@(Descendants $dialog)
        $advanced=$controls | Where-Object Text -eq 'Show advanced options'
        $timeout=$controls | Where-Object AccessibleName -eq 'Startup timeout (s)'
        $mode=$controls | Where-Object AccessibleName -eq 'Monitoring method'
        if($timeout.Visible){throw 'Advanced options visible in simple mode'}
        $advanced.Checked=$true
        if(!$timeout.Visible -or $timeout.Value -ne 333 -or $mode.SelectedItem.ToString() -ne 'Process'){throw 'Advanced values lost'}
        $advanced.Checked=$false
        $dialog.AcceptButton.PerformClick()
    } catch {$script:editorProblem=$_.Exception.Message;if($dialog){$dialog.Close()}}
})
try {
    $timer.Start()
    if(!$editor.GetMethod('Application',$internal).Invoke($null,[object[]]@($null,$app.PSObject.BaseObject)) -or $script:editorProblem){throw "Editor failed. $script:editorProblem"}
    if($app.Timeout -ne 333 -or $app.Mode -ne 'Process'){throw 'Saving simple mode discarded advanced values'}
    Write-Output 'PASS native Simple and Advanced modes preserve configured values when saving'
} finally {$timer.Dispose()}
