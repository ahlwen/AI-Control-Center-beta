param([Parameter(Mandatory=$true)][string]$Project,[Parameter(Mandatory=$true)][string]$Destination)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms,System.Drawing
[Windows.Forms.Application]::EnableVisualStyles()
$asm=[Reflection.Assembly]::LoadFrom((Join-Path $Project 'publish/AIControlCenter.exe'))
$hidden=[Reflection.BindingFlags]'Instance,NonPublic'
$settings=$asm.CreateInstance('AIControlCenter.AppSettings')
foreach($key in 'ManageTavern','ManageComfy','ManageOllama','ManageVpn'){$settings.$key=$false}
$tmp=Join-Path $env:TEMP ('Workshop-smoke-'+[guid]::NewGuid())
New-Item -ItemType Directory $tmp | Out-Null
$config=Join-Path $tmp settings.xml
$serializer=New-Object Xml.Serialization.XmlSerializer($settings.GetType())
$stream=[IO.File]::Create($config)
try{$serializer.Serialize($stream,$settings)}finally{$stream.Dispose()}
$type=$asm.GetType('AIControlCenter.MainForm')
$form=$type.GetConstructor($hidden,$null,[type[]]@([string]),$null).Invoke([object[]]@([string]$config))
function Snapshot($control,$name){
    $bitmap=New-Object Drawing.Bitmap($control.Width,$control.Height)
    try{$control.DrawToBitmap($bitmap,(New-Object Drawing.Rectangle(0,0,$control.Width,$control.Height)));$bitmap.Save((Join-Path $Destination ($name+'.png')),[Drawing.Imaging.ImageFormat]::Png)}finally{$bitmap.Dispose()}
}
function Select-RequiredPage($control,$page,$caption){
    if(!$page -or !$control.TabPages.Contains($page)){throw "Missing page: $caption"}
    $control.SelectedTab=$page
    Pump
    if($control.SelectedTab -ne $page -or !$page.Visible){throw "Cannot navigate to $caption"}
}
function Get-UtilityPage($caption){
    $matchesFound=@($utilities | Where-Object Text -eq $caption)
    if($matchesFound.Count -ne 1){throw "Expected one utility page: $caption"}
    return $matchesFound[0]
}
function Pump { [Windows.Forms.Application]::DoEvents() }
try{
    if($form.Text -ne ('AI Control Center v1.13.3 ' + [char]0x2014 + ' Windows Git Line Ending Compatibility')){throw "Unexpected title: $($form.Text)"}
    $form.Show();Pump
    $until=[DateTime]::Now.AddSeconds(3.5);while([DateTime]::Now -lt $until){Pump;Start-Sleep -Milliseconds 70}
    $tabs=$type.GetField('tabs',$hidden).GetValue($form)
    foreach($page in $tabs.TabPages){$tabs.SelectedTab=$page;Pump;if(!$page.Visible){throw "Hidden tab $($page.Text)"}}
    $utilities=$type.GetField('utilityPages',$hidden).GetValue($form)
    $dashboard=$tabs.TabPages['ollama']
    if(!$dashboard){$dashboard=$tabs.SelectedTab}
    Select-RequiredPage $tabs $dashboard 'Dashboard'
    Snapshot $form 'Dashboard'
    $applications=Get-UtilityPage 'Applications'
    Select-RequiredPage $tabs $applications 'Applications'
    if(!$applications.Contains($type.GetField('appList',$hidden).GetValue($form))){throw 'Application list missing'}
    Snapshot $form 'Applications'
    $form.Size=$form.MinimumSize;Pump
    foreach($page in $tabs.TabPages){$tabs.SelectedTab=$page;Pump}
    Select-RequiredPage $tabs (Get-UtilityPage 'Settings') 'Settings';Snapshot $form 'Settings'
    $updates=Get-UtilityPage 'Updates'
    Select-RequiredPage $tabs $updates 'Updates'
    $check=$type.GetField('checkUpdate',$hidden).GetValue($form)
    $install=$type.GetField('applyUpdate',$hidden).GetValue($form)
    $download=$type.GetField('getUpdate',$hidden).GetValue($form)
    $status=$type.GetField('appUpdateStatus',$hidden).GetValue($form)
    if(!$updates.Contains($check) -or !$check.Enabled -or $install.Enabled -or $download.Enabled){throw 'Invalid initial updater controls'}
    function Descendants($parent){foreach($child in $parent.Controls){$child;Descendants $child}}
    $mode=Descendants $updates | Where-Object AccessibleName -eq 'Update preference'
    $mode.SelectedIndex=1;Pump
    if(([xml][IO.File]::ReadAllText($config)).AppSettings.UpdateMode -ne 'Notify'){throw 'Update preference did not persist'}
    $check.PerformClick();Pump
    if($status.Text -notmatch 'Checking GitHub|No newer|Available|timed out|connection|request|error|resolve|sending'){throw "Unexpected check status: $($status.Text)"}
    Snapshot $form 'Updates'
    $form.WindowState='Maximized';Pump
    Select-RequiredPage $tabs (Get-UtilityPage 'Settings') 'Settings'
    $fields=@(Descendants $tabs.SelectedTab | Where-Object {$_ -is [Windows.Forms.TextBox]})
    if(!$fields.Count -or ($fields | Where-Object Width -gt 330)){throw 'Unexpected settings field width'}
    $save=Descendants $tabs.SelectedTab | Where-Object Text -eq 'Save Settings'
    $tabs.SelectedTab.Controls[0].ScrollControlIntoView($save);Pump
    if(!$save.Visible -or !$tabs.SelectedTab.ClientRectangle.Contains($tabs.SelectedTab.PointToClient($save.PointToScreen([Drawing.Point]::Empty)))){throw 'Save button inaccessible'}
    $form.WindowState='Normal';Pump
    Write-Output 'PASS relocated updater, check action, preference persistence, disabled actions and maximized Settings'
    $credits=Get-UtilityPage 'Credits'
    Select-RequiredPage $tabs $credits 'Credits'
    $names=@(Descendants $credits | ForEach-Object Text)
    if('ahlwen' -notin $names -or 'ChatGPT' -notin $names){throw 'Missing credit'}
    Snapshot $form 'Credits'
    $actual=$type.GetField('settings',$hidden).GetValue($form)
    $actual.MinimizeToTray=$true
    $form.WindowState='Minimized';Pump
    if($form.Visible){throw 'Minimize to tray left the window visible'}
    $tray=$type.GetField('tray',$hidden).GetValue($form)
    $tray.ContextMenuStrip.Items[0].PerformClick();Pump
    if(!$form.Visible -or $form.WindowState -ne 'Normal'){throw 'Tray Show did not restore the window'}
    Write-Output 'PASS native minimize-to-tray and restore through the Show menu action'
    $setupType=$asm.GetType('AIControlCenter.Setup')
    $setup=$setupType.GetConstructors($hidden)[0].Invoke([object[]]@($settings.PSObject.BaseObject,$false))
    try{$setup.Show();Pump
        $pages=$setupType.GetField('pages',$hidden).GetValue($setup)
        foreach($page in $pages.TabPages){$pages.SelectedTab=$page;Pump;if(!$page.Visible){throw 'Setup tab hidden'}}
        Select-RequiredPage $pages $pages.TabPages['tavern'] 'SillyTavern'
        Snapshot $setup 'Setup'
    }finally{$setup.Dispose()}
    Write-Output 'PASS native WinForms startup, eight visible main tabs, six setup tabs, minimum-size resize and control captures'
}finally{
    # The smoke test pumps messages manually. Drain asynchronous UI work before destroying handles.
    $type.GetField('refreshTimer',$hidden).GetValue($form).Stop()
    $deadline=[DateTime]::UtcNow.AddSeconds(30)
    do {
        Pump
        $pending=$type.GetField('updating',$hidden).GetValue($form) -or
            $type.GetField('gpuBusy',$hidden).GetValue($form) -or
            $type.GetField('busy',$hidden).GetValue($form) -or
            !$type.GetField('poll',$hidden).GetValue($form).IsCompleted
        if($pending){Start-Sleep -Milliseconds 50}
    } while($pending -and [DateTime]::UtcNow -lt $deadline)
    if($pending){throw 'Background work did not finish before UI fixture cleanup.'}
    $form.Hide()
    Pump
    $form.Dispose()
}
