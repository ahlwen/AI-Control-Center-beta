using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace AIControlCenter {
    internal sealed partial class WorkflowEditor {
        static Label Summary(string text){
            return new Label{Text=text,AutoSize=true,MaximumSize=new Size(345,0),UseMnemonic=false};
        }
        internal static string MonitoringSummary(RegisteredApp app){
            string mode=app.LaunchOnly?"Launch only":app.Mode==MonitorMode.Port?"Port only (identity unverified)":
                app.Mode==MonitorMode.ProcessAndPort?"Process and port":"Process";
            if(app.UsesPort)mode+=" "+app.Port+(app.HealthPath==""?"":" with HTTP health check");
            if(app.Mode==MonitorMode.Automatic)mode+=" (automatic)";
            string control=app.LaunchOnly?"Launch guard":"Existing process detection";
            string close=MainForm.SupportsOwnedClose(app)?"May close its own window only":
                app.AllowClose?"Close requested but unsupported":"No close permission";
            return mode+". "+control+(app.Detect?" on. ":" off. ")+close+". Preset delay "+app.Delay+"s."+
                (app.LaunchOnly?"":" Startup timeout "+app.Timeout+"s.");
        }
        internal static string PresetSummary(Workflows plan,StartupPreset preset){
            var names=new Dictionary<string,string>{{"tavern","SillyTavern"},{"comfy","ComfyUI"},{"ollama","Ollama"},{"tailscale","Tailscale"}};
            foreach(var app in plan.Applications)names[app.Id]=app.Name;
            return preset.Name+(preset.Id==plan.ActiveId?" (active)":"")+(preset.Id==plan.DefaultId?" (default)":"")+
                " — "+(preset.Members.Count==0?"No members":String.Join(", ",preset.Members.Select(id=>names[id])))+
                " · "+preset.Dependencies.Count+" rules";
        }
        internal static bool ReviewProfile(IWin32Window owner,PortableProfile p,bool restore){
            using(var editor=new WorkflowEditor(restore?"Review restore":"Review portable backup")){
                var edits=new List<Action>();
                Action<string,object,string[]> strings=(prefix,item,names)=>{
                    foreach(var key in names){
                        var f=item.GetType().GetField(key);var box=editor.Input(prefix+" "+key,(string)f.GetValue(item)??"",false);
                        edits.Add(()=>f.SetValue(item,box.Text));
                    }
                };
                editor.Row("Contents",new Label{AutoSize=true,Text=p.Plan.Applications.Count+" custom apps, "+p.Plan.Presets.Count+" presets, "+
                    p.Plan.Presets.Sum(x=>x.Dependencies.Count)+" dependency rules, "+p.Themes().Length+" custom themes"},false);
                editor.Row("Source",new Label{AutoSize=true,Text="AI Control Center "+p.SourceVersion},false);
                foreach(string key in new[]{"tavern","comfy","ollama","tailscale"}){
                    var reason=p.Settings.Problem(key);
                    editor.Row(key,new Label{AutoSize=true,MaximumSize=new Size(350,0),Text=reason??"Configured paths found"},false);
                }
                strings("",p.Settings,new[]{"TavernDirectory","TavernStartup","TavernWork","TavernArgs","TavernHost","ComfyDirectory","PythonPath","ComfyWork","ComfyArgs","ComfyHost","OllamaDirectory","OllamaExe","OllamaWork","OllamaArgs","VpnDirectory","VpnCli","VpnWork","VpnTray","VpnTrayArgs"});
                if(restore){
                    editor.Row("Startup",Summary("Automatic starts and the Tailscale connection are paused for the first session. Later launches use the options below. Startup timeout "+p.Settings.StartupTimeoutSeconds+"s."),false);
                    editor.Row("Closing",Summary((p.Settings.MinimizeToTray?"Close minimizes to tray. ":"Close exits. ")+
                        "Shutdown timeout "+p.Settings.ShutdownTimeoutSeconds+"s. Stop and disconnect options apply on exit."),false);
                    editor.Row("SillyTavern",Summary(p.Settings.OpenTavernWhenReady?"Open frontend when auto-start is ready.":"Do not open frontend after auto-start."),false);
                }
                foreach(string key in new[]{"ManageTavern","ManageComfy","ManageOllama","ManageVpn","AutoStartTavern","AutoStartComfy","AutoStartOllama","AutoConnectTailscale","DisconnectTailscaleOnExit","StopOnExit"}){
                    var field=typeof(AppSettings).GetField(key);var check=new CheckBox{Checked=(bool)field.GetValue(p.Settings)};
                    string caption=key;
                    if(restore){
                        switch(key){
                            case "ManageTavern":caption="Manage SillyTavern";break;
                            case "ManageComfy":caption="Manage ComfyUI";break;
                            case "ManageOllama":caption="Manage Ollama";break;
                            case "ManageVpn":caption="Manage Tailscale";break;
                            case "AutoStartTavern":caption="Auto-start SillyTavern";break;
                            case "AutoStartComfy":caption="Auto-start ComfyUI";break;
                            case "AutoStartOllama":caption="Auto-start Ollama";break;
                            case "AutoConnectTailscale":caption="Auto-connect Tailscale";break;
                            case "DisconnectTailscaleOnExit":caption="Disconnect Tailscale on exit";break;
                            case "StopOnExit":caption="Stop managed servers on exit";break;
                        }
                    }
                    editor.Row(caption,check,false);edits.Add(()=>field.SetValue(p.Settings,check.Checked));
                }
                foreach(var app in p.Plan.Applications){
                    var missing=new List<string>();if(!Safety.PlainLocal(app.Target))missing.Add("target");
                    if(!Safety.PlainLocal(app.WorkingDirectory))missing.Add("working directory");
                    if(app.ProcessPath!=""&&!Safety.PlainLocal(app.ProcessPath))missing.Add("process path");
                    editor.Row("Custom app",new Label{Text=app.Name+(missing.Count==0?"":" (missing or linked: "+String.Join(", ",missing)+")"),AutoSize=true},false);
                    if(!restore){strings("",app,new[]{"Target","Directory","ProcessPath","Arguments","HealthPath"});continue;}
                    var preview=app.Copy();
                    var summary=Summary(MonitoringSummary(preview));
                    editor.Row("Monitoring",summary,false);
                    foreach(string key in new[]{"Target","Directory","ProcessPath","Arguments","HealthPath"}){
                        var field=typeof(RegisteredApp).GetField(key);
                        var input=editor.Input(key,(string)field.GetValue(app),false);
                        input.TextChanged+=delegate{
                            field.SetValue(preview,input.Text);
                            try{summary.Text=MonitoringSummary(preview);}
                            catch(ArgumentException){summary.Text="Correct the application path to preview monitoring.";}
                        };
                        edits.Add(()=>field.SetValue(app,input.Text));
                    }
                }
                editor.Row("More launch options",new Label{AutoSize=true,MaximumSize=new Size(350,0),Text="Service ports: "+p.Settings.TavernPort+" / "+p.Settings.ComfyPort+" / "+p.Settings.OllamaPort+". Review all paths before applying."},false);
                editor.Row("Preferences",new Label{Text="Theme: "+p.Settings.SelectedTheme+" / Updates: "+p.Settings.UpdateMode,AutoSize=true},false);
                if(restore)editor.Row("Start All",Summary("The active preset controls Start All. Membership is separate from automatic startup and tab visibility."),false);
                foreach(var preset in p.Plan.Presets)editor.Row("Preset",restore?Summary(PresetSummary(p.Plan,preset)):new Label{AutoSize=true,Text=preset.Name+" ("+preset.Members.Count+" members, "+preset.Dependencies.Count+" rules)"},false);
                editor.Commit(()=>{foreach(var change in edits)change();p.Plan.Validate();
                    if(restore && MessageBox.Show(editor,"Trust these program paths, arguments and monitoring settings on this PC? Applying replaces the saved profile and custom theme collection. Automatic startup is paused for the first session.",
                        "Apply reviewed configuration",MessageBoxButtons.OKCancel,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.OK)
                        throw new OperationCanceledException("Restore has not been scheduled.");});
                return editor.ShowDialog(owner)==DialogResult.OK;
            }
        }
        internal static bool SelectReport(IWin32Window owner,SupportReport report){
            using(var f=new Form{Text="Review diagnostic report",Size=new Size(760,520),StartPosition=FormStartPosition.CenterParent}){
                var rows=new CheckedListBox{Dock=DockStyle.Fill,CheckOnClick=true,HorizontalScrollbar=true,AccessibleName="Included report rows"};
                foreach(var row in report.Rows)rows.Items.Add(row,true);
                var ok=Button("Export selected rows...");ok.DialogResult=DialogResult.OK;
                var cancel=Button("Cancel");cancel.DialogResult=DialogResult.Cancel;
                var bar=new FlowLayoutPanel{Dock=DockStyle.Bottom,AutoSize=true};bar.Controls.AddRange(new Control[]{ok,cancel});
                var note=new Label{Dock=DockStyle.Top,AutoSize=true,Text="Uncheck any row to remove it from every exported file. Nothing is uploaded."};
                f.Controls.Add(rows);f.Controls.Add(note);f.Controls.Add(bar);f.CancelButton=cancel;ArcaneTheme.Apply(f);
                if(f.ShowDialog(owner)!=DialogResult.OK)return false;
                report.Rows=rows.CheckedItems.Cast<ReportRow>().ToList();return true;
            }
        }
    }
    public partial class MainForm {
        readonly SupportEvents events=new SupportEvents();
        readonly Stopwatch uptime=Stopwatch.StartNew();
        internal void RecordReview(bool recovered,bool restored){if(recovered||restored)events.Record(Area.Profile,restored?Decision.Restored:Decision.Recovered,true);}
        static Area Subject(string key){return key=="tavern"?Area.Tavern:key=="comfy"?Area.Comfy:key=="ollama"?Area.Ollama:Area.Custom;}
        internal enum RestoreChoice { Review, Retry, Keep, UndoOnly, DiscardOnly }
        internal static bool RestoreGate(string profile,bool handshake,Func<RestoreChoice,DialogResult> decide,out bool reviewed,Func<PortableProfile,bool> review=null,Func<string,bool> recover=null){
            reviewed=false;string dir=Path.GetDirectoryName(profile);
            if(!PortableProfile.NeedsReview(dir))return true;
            if(handshake)return false;
            bool partial=PortableProfile.Present(Path.Combine(dir,"restore.active"));
            if(partial && !PortableProfile.ValidArchive(Path.Combine(dir,PortableProfile.Previous)))
                throw new InvalidDataException("Restore paused. Recover previous-profile.accbackup from a trusted copy before continuing.");
            bool complete=partial && PortableProfile.Completed(dir);
            bool staged=!complete && PortableProfile.ValidArchive(Path.Combine(dir,PortableProfile.Pending));
            var mode=complete?RestoreChoice.Keep:partial?(staged?RestoreChoice.Retry:RestoreChoice.UndoOnly):
                (staged?RestoreChoice.Review:RestoreChoice.DiscardOnly);
            var choice=decide(mode);
            if(choice==DialogResult.No)PortableProfile.Finish(dir,true);
            else if(choice!=DialogResult.Yes)return false;
            else if(complete)PortableProfile.KeepInstalled(dir);
            else if(!staged)return false;
            else {
                bool repaired;
                if(!partial && !ProfileFiles.Review(profile,recover??(message=>MessageBox.Show(message,"Configuration recovery before restore",MessageBoxButtons.OKCancel,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)==DialogResult.OK),out repaired,true))return false;
                using(var candidate=PortableProfile.Read(Path.Combine(dir,PortableProfile.Pending))){
                    if(!(review??(p=>WorkflowEditor.ReviewProfile(null,p,true)))(candidate))return false;
                    PortableProfile.Finish(dir,false,null,candidate);
                }
            }
            reviewed=true;return true;
        }
        void Backup(bool restore){
            string profile=Path.GetDirectoryName(settingsPath);
            if(restore){
                if(updating||staged)throw new IOException("Finish the pending application update before restoring.");
                using(var pick=new OpenFileDialog{Filter="Control Center backup|*.accbackup"}){
                    if(pick.ShowDialog(this)!=DialogResult.OK)return;
                    using(var p=PortableProfile.Read(pick.FileName)){
                        if(MessageBox.Show(this,"Stage "+p.Plan.Presets.Count+" presets, "+p.Plan.Applications.Count+" custom applications and "+p.Themes().Length+
                            " themes for review at next startup? You can edit paths or discard the restore before anything becomes active.","Stage configuration backup",
                            MessageBoxButtons.OKCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.OK)return;
                        if(PortableProfile.NeedsReview(profile))throw new IOException("Restart to finish the previous restore.");
                        p.Write(Path.Combine(profile,PortableProfile.Pending));events.Record(Area.Profile,Decision.Validated,true);
                    }
                    MessageBox.Show(this,"The backup is staged. Reopen AI Control Center to review its settings and paths before applying it. Current services will keep running.","Restore configuration");
                    allowClose=true;Close();
                }
            }else{
                var answer=MessageBox.Show(this,"Include private fields and artwork for a full personal backup? Paths, names, arguments, addresses, health paths and artwork can expose credentials or identify you. Yes retains them. No replaces machine-specific strings and labels and omits images. You can reconnect programs in restore review.",
                    "Private backup fields",MessageBoxButtons.YesNoCancel,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2);
                if(answer==DialogResult.Cancel)return;
                using(var p=PortableProfile.Current(profile,answer==DialogResult.Yes)){
                    if(!WorkflowEditor.ReviewProfile(this,p,false))return;
                    using(var save=new SaveFileDialog{Filter="Control Center backup|*.accbackup",FileName="AI-Control-Center.accbackup"})
                        if(save.ShowDialog(this)==DialogResult.OK)p.Write(save.FileName);
                }
            }
        }
        static string SafeState(string state){
            string[] labels={"Starting","Checking","Running","Ready","Offline","Unresponsive","Port Conflict","Unknown","Stopped","Connected","Disconnected","Not Installed","Not Configured","Sign-in required","Device approval required","Connecting","Launch sent","Error"};
            if(state!=null && state.StartsWith("Error:",StringComparison.Ordinal))return "Error";
            if(state=="Launch sent (unmonitored)" || state=="Launch only" || state=="Stopping")return state;
            return labels.FirstOrDefault(x=>String.Equals(x,state,StringComparison.OrdinalIgnoreCase))??"Unavailable";
        }
        static string VersionOf(string path){
            if(!Safety.PlainLocal(path)||!File.Exists(path)||!path.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))return "Unavailable";
            try{var v=FileVersionInfo.GetVersionInfo(path);return v.FileMajorPart==0&&v.FileMinorPart==0?"Unavailable":v.FileMajorPart+"."+v.FileMinorPart+"."+v.FileBuildPart;}
            catch(IOException){return "Unavailable";}catch(UnauthorizedAccessException){return "Unavailable";}catch(System.ComponentModel.Win32Exception){return "Unavailable";}
        }
        internal SupportReport SnapshotReport(){
            var report=new SupportReport();
            report.Add("Windows",Environment.OSVersion.Version+" / "+(Environment.Is64BitOperatingSystem?"64-bit":"32-bit"));
            report.Add("Uptime",((int)uptime.Elapsed.TotalSeconds)+" s");
            foreach(var s in services.Values){
                var label=Subject(s.Key).ToString();report.Add(label,initialized?Caption(s.Status):"Observation unavailable");
                report.Add(label,settings.Managed(s.Key)?"Management enabled":"Management disabled");
                report.Add(label,settings.Problem(s.Key)==null?"Configured paths available":"Configuration incomplete or disabled");
                report.Add(label,"Service version: "+(s.Key=="ollama"?VersionOf(settings.ProgramPath(s.Key)):SupportReport.ServiceVersion(settings.Root(s.Key),s.Key=="tavern")));
                if(s.Key=="comfy")report.Add(label,"Python version: "+VersionOf(settings.ProgramPath(s.Key)));
            }
            report.Add("Tailscale",SafeState(vpnIndicator.Text));report.Add("Tailscale","CLI version: "+VersionOf(settings.ProgramPath("tailscale")));
            int i=0;foreach(var app in workflows.Applications)report.Add("Custom app "+(++i),SafeState(Runtime(app).Status)+" / "+app.Mode);
            report.Add("Updater",settings.UpdateMode+" / "+(updating?"busy":staged?"package staged":offered!=null?"update offered":"idle"));
            report.Add("Estimated free VRAM (last monitored GPU)",vramBar.Maximum>1 && vramLabel.Text!="VRAM -" ?(vramBar.Maximum-vramBar.Value)+" MiB at last sample":"Unavailable");
            report.Add("Debug session",events.Status);
            foreach(var entry in events.Recent())report.Add("Recent",entry);
            foreach(var entry in events.Session())report.Add("Debug",entry);
            return report;
        }
        Task<string[]> hardwareTask;
        async Task ReviewReport(){
            var report=SnapshotReport();
            if(hardwareTask==null)hardwareTask=Task.Run(()=>new[]{
                SupportReport.ReadHardware("SELECT Name FROM Win32_Processor","Name",false),
                SupportReport.ReadHardware("SELECT Capacity FROM Win32_PhysicalMemory","Capacity",false),
                SupportReport.ReadHardware("SELECT Name FROM Win32_VideoController","Name",true)});
            string[] values={"Unavailable","Unavailable","Unavailable"};
            if(await Task.WhenAny(hardwareTask,Task.Delay(3000))==hardwareTask){
                try{values=await hardwareTask;}catch(Exception){hardwareTask=null;}
            }
            report.Add("CPU",values[0]);report.Add("Installed RAM",values[1]);report.Add("GPU",values[2]);
            if(IsDisposed||!WorkflowEditor.SelectReport(this,report))return;
            using(var save=new SaveFileDialog{Filter="Troubleshooting ZIP|*.zip",FileName="AI-Control-Center-Diagnostics.zip"})
                if(save.ShowDialog(this)==DialogResult.OK)report.Write(save.FileName);
        }
        void AddSupport(TableLayoutPanel grid){
            Section(grid,"Backup & Diagnostics");
            var panel=new FlowLayoutPanel{Dock=DockStyle.Fill,AutoSize=true};
            int row=grid.RowCount++;grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));grid.Controls.Add(panel,0,row);grid.SetColumnSpan(panel,2);
            Action<string,Func<Task>> add=(label,fn)=>{var button=WorkflowEditor.Button(label);panel.Controls.Add(button);button.Click+=async delegate{await Run(fn);};};
            add("Export configuration",()=>{Backup(false);return Task.FromResult(0);});
            add("Import / Restore Configuration",()=>{Backup(true);return Task.FromResult(0);});
            add("Review / export diagnostic report",ReviewReport);
            var toggle=WorkflowEditor.Button("Start debug session");var status=new Label{AutoSize=true};panel.Controls.Add(toggle);panel.Controls.Add(status);
            Action sync=()=>{toggle.Text=events.Active?"Stop debug session":"Start debug session";status.Text="Debug: "+events.Status;};
            toggle.Click+=delegate{if(events.Active)events.Stop();else events.Start();sync();};
            var timer=new System.Windows.Forms.Timer{Interval=2000};timer.Tick+=delegate{sync();if(!events.Active)timer.Stop();};
            toggle.Click+=delegate{if(events.Active)timer.Start();};Disposed+=delegate{timer.Dispose();events.Clear();};sync();
            add("Delete debug session",()=>{events.Clear();sync();return Task.FromResult(0);});
            add("Report an issue",()=>{Process.Start(new ProcessStartInfo("https://github.com/ahlwen/AI-Control-Center-beta/issues/new/choose"){UseShellExecute=true});return Task.FromResult(0);});
        }
    }
}
