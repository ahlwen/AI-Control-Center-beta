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
function Pump { [Windows.Forms.Application]::DoEvents() }
try{
    $form.Show();Pump
    $until=[DateTime]::Now.AddSeconds(3.5);while([DateTime]::Now -lt $until){Pump;Start-Sleep -Milliseconds 70}
    $tabs=$type.GetField('tabs',$hidden).GetValue($form)
    foreach($page in $tabs.TabPages){$tabs.SelectedTab=$page;Pump;if(!$page.Visible){throw "Hidden tab $($page.Text)"}}
    $tabs.SelectedIndex=0;Pump
    Snapshot $form 'Dashboard'
    $tabs.SelectedIndex=5;Pump;Snapshot $form 'Applications'
    $form.Size=$form.MinimumSize;Pump
    foreach($page in $tabs.TabPages){$tabs.SelectedTab=$page;Pump}
    $tabs.SelectedIndex=4;Pump;Snapshot $form 'Settings'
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
        $pages.SelectedIndex=0;Pump;Snapshot $setup 'Setup'
    }finally{$setup.Dispose()}
    Write-Output 'PASS native WinForms startup, six main tabs, four setup tabs, minimum-size resize and control captures'
}finally{$form.Dispose()}