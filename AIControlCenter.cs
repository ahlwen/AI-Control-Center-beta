using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Management;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Xml.Serialization;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Integration")]
[assembly: System.Reflection.AssemblyVersion("1.13.2.0")]
[assembly: System.Reflection.AssemblyInformationalVersion("1.13.2")]
[assembly: System.Reflection.AssemblyFileVersion("1.13.2.0")]
namespace AIControlCenter
{
    internal static class Branding
    {
        internal static readonly Icon ApplicationIcon = new Icon(
            typeof(Branding).Assembly.GetManifestResourceStream("AIControlCenter.ico"));
    }

    [Serializable]
    public partial class AppSettings
    {
        internal string Revision;
        internal static AppSettings ReadFile(string path)
        {
            try {
                string version;
                var config=ProfileFiles.Read<AppSettings>(path,out version);
                if(config.StartupTimeoutSeconds<2 || config.StartupTimeoutSeconds>900 ||
                   config.ShutdownTimeoutSeconds<2 || config.ShutdownTimeoutSeconds>300)
                    throw new InvalidDataException("Timeout outside the supported range.");
                config.ArtworkIntensity=Math.Max(0,Math.Min(100,config.ArtworkIntensity));
                config.Revision=version;
                return config;
            }catch(InvalidOperationException ex){throw new InvalidDataException("Invalid settings XML. "+ex.GetBaseException().Message,ex);}
             catch(System.Xml.XmlException ex){throw new InvalidDataException("Invalid settings XML. "+ex.Message,ex);}
        }
        public bool ShowArtwork = true;
        public int ArtworkIntensity = ArcaneTheme.DefaultIntensity;
        public string TavernDirectory = "";
        public string TavernHost="127.0.0.1", ComfyHost="localhost";
        public bool TavernAppMode=true, ComfyAppMode=true;
        public string TavernStartup = "Start.bat";
        public int TavernPort = 8000;
        public string ComfyDirectory = "";
        public string PythonPath = "";
        public int ComfyPort = 8188;
        public int OllamaPort = 11434;
        public string OllamaKeepAlive = "1m";
        public bool AutoStartOllama = false;
        public bool AutoStartComfy = false;
        public bool AutoStartTavern = false;
        public bool OpenTavernWhenReady = true;
        public bool MinimizeToTray = false;
        public bool AutoConnectTailscale, DisconnectTailscaleOnExit;
        public bool IncludeTavern=true, IncludeOllama=true, IncludeComfy=false, IncludeTailscale=true;
        public bool IncludeTalemate=false, IncludeRisuAI=false;
        public bool StopOnExit = false;
        public int StartupTimeoutSeconds = 120;
        public int ShutdownTimeoutSeconds = 20;
        public string TalemateDirectory=@"C:\AI\Talemate",TalemateStartup="start.bat",TalemateWork="";
        public int TalemateFrontendPort=8082,TalemateBackendPort=5050;
        public bool ManageTalemate=false,IncludeTalemateInStartAll=false;
        public string RisuAIExecutable="";
        public bool ManageRisuAI=false,IncludeRisuAIInStartAll=false;
    }

    public partial class MainForm : Form
    {
        internal enum State { Offline, Starting, Ready, Unresponsive, PortConflict, Unknown, Stopping, NotConfigured, NotInstalled, Error }
        class Service
        {
            public string Key, Name, Url, WorkingDirectory, Executable, Arguments;
            public int Port;
            public State Status = State.Offline;
            public Process Root;
            public Button Start, Stop, Restart;
            public readonly HealthHistory History=new HealthHistory();
            public string ConfigKey, StartupFailure, LastLogged, ExitDetail, Intent;
            public int LastPid;public long LastBirth, RootBirth;
            public bool WrapperExitLogged;
            public int ConfigGeneration;
            public ProbeOutcome? LastProbe;
            public bool Free, Verified;
            public bool CanStart { get { return Free && !LauncherAlive(this); } }
            public string Outcome="";
            public string Error = "";
            public TextBox Log;
            public readonly StringBuilder PendingOutput=new StringBuilder();
            public bool FlushPosted;
            public Label StatusLabel;
            public Label Detail;
        }

        AppSettings settings;
        readonly Dictionary<string, Service> services = new Dictionary<string, Service>();
        
        TabPage settingsPage, vpnPage;
        readonly TabControl tabs = new ArcaneTabControl();
        readonly Label gpuLabel = new Label();
        readonly ProgressBar vramBar = new ArcaneProgressBar();
        readonly Label vramLabel = new Label();
        readonly NotifyIcon tray = new NotifyIcon();
        readonly System.Windows.Forms.Timer refreshTimer = new System.Windows.Forms.Timer();
        readonly string settingsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AIControlCenter", "settings.xml");
        

        readonly bool fresh;
        internal bool RecoveryReviewed;
        public MainForm() : this(null) {}
        internal MainForm(string configPath)
        {
            if(configPath!=null) settingsPath=configPath;
            fresh=!File.Exists(settingsPath); settings = LoadSettings(); LoadTheme(); workflows=Workflows.Load(WorkflowPath,settings); LocateVpn=ConfiguredVpn;
            Icon = Branding.ApplicationIcon;
            Text = ReleaseTitle;
            MinimumSize = new Size(930, 660); Size = new Size(1080, 780);
            AutoScaleMode=AutoScaleMode.Font; StartPosition = FormStartPosition.CenterScreen; BackColor = ArcaneTheme.Background; ForeColor = ArcaneTheme.Text;
            Font = new Font("Segoe UI", 9F); BuildServices(); ApplyServiceSettings(); BuildUI(); ApplySurface(); ControlsForState();

            refreshTimer.Interval=2500;
            refreshTimer.Tick+=async delegate { await Tick(); };
            Shown+=async delegate {
                if(fresh && UpdateRestart){allowClose=true;Close();return;}
                if(fresh && !Configure(true,false)){allowClose=true;Close();return;}
                await Run(async delegate { await RefreshStates(); if(!UpdateRestart && !RecoveryReviewed)await StartGroup(true); });
                if(WindowClosed || exitRequested || allowClose)return;
                if(initialized && ConfirmStartup!=null)ConfirmStartup();
                if(WindowClosed || exitRequested || allowClose)return;
                refreshTimer.Start();
                if(!UpdateRestart && !RecoveryReviewed && settings.UpdateMode!=UpdatePreference.Manual)await UpdateAction(false,true);
            };
            Resize+=delegate { if(settings.MinimizeToTray && WindowState==FormWindowState.Minimized) Hide(); };
            FormClosing += OnClosing;
        }

        AppSettings LoadSettings()
        {
            return File.Exists(settingsPath)?AppSettings.ReadFile(settingsPath):new AppSettings();
        }
        readonly List<Action<AppSettings>> pendingSettings=new List<Action<AppSettings>>();
        internal void SaveSettings(){
            // Start with current live preferences and setup paths, then collect the form edits.
            var next=settings.Copy();
            foreach(var collect in pendingSettings)collect(next);
            if(next.ManageTalemate&&(next.TalemateFrontendPort<1||next.TalemateFrontendPort>65535))throw new ArgumentException("Talemate — frontend port: enter a value between 1 and 65535.");
            if(next.ManageTalemate&&(next.TalemateBackendPort<1||next.TalemateBackendPort>65535||next.TalemateFrontendPort==next.TalemateBackendPort))throw new ArgumentException("Talemate — backend port: enter a different value between 1 and 65535.");
            if(next.ManageTalemate&&!String.IsNullOrWhiteSpace(next.TalemateDirectory)&&!Safety.LocalPath(next.TalemateDirectory))throw new ArgumentException("Talemate — installation directory: choose a local path.");
            if(next.ManageRisuAI&&!String.IsNullOrWhiteSpace(next.RisuAIExecutable)&&(!Safety.LocalPath(next.RisuAIExecutable)||!Path.GetFileName(next.RisuAIExecutable).Equals("RisuAI.exe",StringComparison.OrdinalIgnoreCase)))throw new ArgumentException("RisuAI — desktop executable: choose the RisuAI.exe application.");
            Frontend.Address(next.TavernHost,next.TavernPort);
            Frontend.Address(next.ComfyHost,next.ComfyPort);
            WriteSettings(next);
            settings=next;
        }
        void WriteSettings(AppSettings snapshot)
        {
            if(settings.Revision!=snapshot.Revision)
                throw new IOException("Settings changed on disk. Reopen the application before saving.");
            try{settings.Revision=snapshot.Revision=ProfileFiles.Save(settingsPath,snapshot,snapshot.Revision,false);events.Record(Area.Profile,Decision.Validated,false);}catch{events.Record(Area.Profile,Decision.ValidationFailed,true);throw;}
        }
        void BuildServices()
        {
            services["ollama"]=new Service{Key="ollama",Name="Ollama"};
            services["comfy"]=new Service{Key="comfy",Name="ComfyUI"};
            services["tavern"]=new Service{Key="tavern",Name="SillyTavern"};
            services["talemate"]=new Service{Key="talemate",Name="Talemate"};
        }
        void BuildUI()
        {
            var root = themeRoot = new TableLayoutPanel { Dock=DockStyle.Fill, ColumnCount=1, RowCount=5, Padding=new Padding(16), BackColor=BackColor };
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 170)); root.RowStyles.Add(new RowStyle(SizeType.Absolute, 52)); root.RowStyles.Add(new RowStyle(SizeType.Absolute, 40)); root.RowStyles.Add(new RowStyle(SizeType.AutoSize)); root.RowStyles.Add(new RowStyle(SizeType.Percent,100)); Controls.Add(root);
            BuildWorkshopHeader(root);
            var toolbar=new TableLayoutPanel {Dock=DockStyle.Fill,RowCount=1,ColumnCount=2,Margin=Padding.Empty,Padding=new Padding(0,6,0,2)};
            toolbar.RowStyles.Add(new RowStyle(SizeType.Percent,100));toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var actions=new FlowLayoutPanel {WrapContents=false,Dock=DockStyle.Fill,Margin=Padding.Empty};
            var shortcuts=new FlowLayoutPanel {AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,WrapContents=false,Anchor=AnchorStyles.Top|AnchorStyles.Right,Margin=new Padding(12,0,0,0)};
            toolbar.Controls.Add(actions,0,0);toolbar.Controls.Add(shortcuts,1,0);root.Controls.Add(toolbar,0,1);
            allStart=MakeButton("Start All",ButtonRole.Primary,112); allStart.Click+=async delegate { if(presetCancel!=null){presetCancel.Cancel();return;}await Run(()=>StartGroup(false)); }; actions.Controls.Add(allStart);
            allStop=MakeButton("Stop All",ButtonRole.Danger,112); allStop.Click+=async delegate { await Run(async delegate { if(ConfirmStop("all servers and Tailscale remote access")) await StopAllManaged(); }); }; actions.Controls.Add(allStop);
            Button openT=MakeButton("Open SillyTavern",ButtonRole.Secondary,154); openT.Click+=delegate { OpenFrontend(services["tavern"]); }; shortcuts.Controls.Add(openT);
            Button openC=MakeButton("Open ComfyUI",ButtonRole.Secondary,135); openC.Click+=delegate { OpenFrontend(services["comfy"]); }; shortcuts.Controls.Add(openC);
            tabs.ItemSize=new Size(103,36); tabs.Dock=DockStyle.Fill; tabs.Appearance=TabAppearance.Normal; AddDashboard(root,actions); root.Controls.Add(tabPicker,0,3); root.Controls.Add(tabs,0,4);
            BuildServicePages();
            AddSettingsTab(); AddApplicationsTab(); AddUpdatesTab(); AddCreditsTab();
            utilityPages=tabs.TabPages.Cast<TabPage>().ToArray();
            BindWorkflows();
            tray.Icon=Branding.ApplicationIcon; tray.Text="AI Control Center - Arcane Workshop"; tray.Visible=true; var menu=ArcaneTheme.CreateMenu(); menu.Items.Add("Show",null,delegate { Show(); WindowState=FormWindowState.Normal; Activate(); }); menu.Items.Add("Exit",null,delegate { explicitExit=true; Close(); }); tray.ContextMenuStrip=menu; tray.DoubleClick+=delegate { Show(); WindowState=FormWindowState.Normal; Activate(); };
        }
        Button MakeButton(string text,ButtonRole role,int width)
        {
            var button=new ArcaneButton {Text=text,Width=width,Height=38,Font=new Font("Segoe UI Semibold",9),
                Margin=new Padding(0,0,10,0),Cursor=Cursors.Hand};
            button.SetRole(role);return button;
        }
        TabPage AddServiceTab(Service s)
        {
            var page=new TabPage(s.Name) { BackColor=Color.FromArgb(25,29,36), ForeColor=ForeColor };
            var panel=new TableLayoutPanel { Dock=DockStyle.Fill, Padding=new Padding(16), ColumnCount=1, RowCount=4 }; panel.RowStyles.Add(new RowStyle(SizeType.Absolute,66)); panel.RowStyles.Add(new RowStyle(SizeType.Absolute,42)); panel.RowStyles.Add(new RowStyle(SizeType.Absolute,34)); panel.RowStyles.Add(new RowStyle(SizeType.Percent,100)); page.Controls.Add(panel);
            var line=new FlowLayoutPanel { Dock=DockStyle.Fill, WrapContents=false, Padding=new Padding(0,12,0,0) };
            s.StatusLabel=new ArcaneStatusIndicator { Text="● Offline", AutoSize=true, Font=new Font("Segoe UI Semibold",13F), ForeColor=Color.Silver, Margin=new Padding(0,0,32,0) }; line.Controls.Add(s.StatusLabel);
            Button start=s.Start=MakeButton("Start",ButtonRole.Success,82); start.Click+=async delegate { await Run(()=>StartService(s)); }; line.Controls.Add(start);
            Button stop=s.Stop=MakeButton("Stop",ButtonRole.Danger,82); stop.Click+=async delegate { await Run(async delegate { if(ConfirmStop(s.Name)) await StopService(s); }); }; line.Controls.Add(stop);
            Button restart=s.Restart=MakeButton("Restart",ButtonRole.Secondary,92); restart.Click+=async delegate { await Run(async delegate { if(ConfirmStop(s.Name) && await StopWithIntent(s,"Controller restart requested")) await StartService(s); }); }; line.Controls.Add(restart); panel.Controls.Add(line,0,0);
            if(s.Key=="talemate"){var open=MakeButton("Open web interface",ButtonRole.Secondary,145);open.Click+=delegate{OpenUrl("http://localhost:"+settings.TalemateFrontendPort);};line.Controls.Add(open);}
            s.Detail=new Label { Text="127.0.0.1:"+s.Port, AutoSize=true, ForeColor=Color.Silver, Dock=DockStyle.Fill }; panel.Controls.Add(s.Detail,0,1);
            var logTitle=ArcaneTheme.Heading("Service log"); panel.Controls.Add(logTitle,0,2);
            s.Log=new ArcaneLogView { Dock=DockStyle.Fill, Multiline=true, ReadOnly=true, ScrollBars=ScrollBars.Vertical, BackColor=Color.FromArgb(14,17,22), ForeColor=Color.FromArgb(210,218,228), BorderStyle=BorderStyle.FixedSingle, Font=new Font("Consolas",9F) }; panel.Controls.Add(s.Log,0,3);
            return page;
        }
        TableLayoutPanel AddPageGrid(TabPage page)
        {
            var outer=new Panel {Dock=DockStyle.Fill,AutoScroll=true,Padding=new Padding(14,8,14,8)};
            var grid=new TableLayoutPanel {AutoSize=true,Dock=DockStyle.Top,ColumnCount=2,MaximumSize=new Size(800,0)};
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,226));grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            outer.Controls.Add(grid);page.Controls.Add(outer);return grid;
        }
        void Section(TableLayoutPanel grid,string title)
        {
            int row=grid.RowCount++;grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var heading=ArcaneTheme.Heading(title);heading.Margin=new Padding(0,10,0,6);
            grid.Controls.Add(heading,0,row);grid.SetColumnSpan(heading,2);
        }
        void AddCreditsTab()
        {
            var page=new TabPage("Credits");tabs.TabPages.Add(page);
            var grid=AddPageGrid(page);Section(grid,"Credits");
            foreach(var credit in new[]{new[]{"Creator","ahlwen"},new[]{"Code","ChatGPT"}}){
                int row=grid.RowCount++;grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                grid.Controls.Add(new Label{Text=credit[0],AutoSize=true,Margin=new Padding(0,5,0,5)},0,row);
                grid.Controls.Add(new Label{Text=credit[1],AutoSize=true,ForeColor=ArcaneTheme.Text,Margin=new Padding(0,5,0,5)},1,row);
            }
        }
        void AddUpdatesTab()
        {
            var page=new TabPage("Updates");tabs.TabPages.Add(page);
            var grid=AddPageGrid(page);AddUpdates(grid);MaintenanceLayout(grid);
        }
        void AddSettingsTab()
        {
            var page=settingsPage=new TabPage("Settings");tabs.TabPages.Add(page);
            var grid=AddPageGrid(page);
            Section(grid,"Service Configuration");
            var scan=MakeButton("Scan for Installations",ButtonRole.Success,185);
            var configure=MakeButton("Configure services…",ButtonRole.Secondary,180);
            scan.Click+=async delegate{await Run(async delegate{Configure(false,true);await RefreshStates();});};
            configure.Click+=async delegate{await Run(async delegate{Configure(false,false);await RefreshStates();});};
            int configRow=grid.RowCount++;grid.RowStyles.Add(new RowStyle(SizeType.Absolute,48));grid.Controls.Add(scan,0,configRow);grid.Controls.Add(configure,1,configRow);
            AddTabManagement(grid);
            AddSupport(grid);AddAppearance(grid);Section(grid,"Service and Connection Settings");
            AddTextSetting(grid,"Ollama keep-alive",()=>settings.OllamaKeepAlive,(draft,v)=>draft.OllamaKeepAlive=v);
            AddTextSetting(grid,"SillyTavern frontend address",()=>settings.TavernHost,(draft,v)=>draft.TavernHost=v);
            AddTextSetting(grid,"ComfyUI frontend address",()=>settings.ComfyHost,(draft,v)=>draft.ComfyHost=v);
            AddCheckSetting(grid,"Open SillyTavern as a Chrome app",()=>settings.TavernAppMode,(draft,v)=>draft.TavernAppMode=v);
            AddCheckSetting(grid,"Open ComfyUI as a Chrome app",()=>settings.ComfyAppMode,(draft,v)=>draft.ComfyAppMode=v);
            Section(grid,"Startup Behavior");
            AddTextSetting(grid,"Startup timeout (seconds)",()=>settings.StartupTimeoutSeconds.ToString(),(draft,v)=>draft.StartupTimeoutSeconds=ParseRange(v,5,900));
            AddCheckSetting(grid,"Start Ollama with app",()=>settings.AutoStartOllama,(draft,v)=>draft.AutoStartOllama=v);
            AddCheckSetting(grid,"Start ComfyUI with app",()=>settings.AutoStartComfy,(draft,v)=>draft.AutoStartComfy=v);
            AddCheckSetting(grid,"Start SillyTavern with app",()=>settings.AutoStartTavern,(draft,v)=>draft.AutoStartTavern=v);
            Section(grid,"Talemate");
            AddCheckSetting(grid,"Manage Talemate",()=>settings.ManageTalemate,(draft,v)=>draft.ManageTalemate=v);
            AddTextSetting(grid,"Talemate installation directory",()=>settings.TalemateDirectory,(draft,v)=>draft.TalemateDirectory=v);
            AddTextSetting(grid,"Talemate startup script",()=>settings.TalemateStartup,(draft,v)=>draft.TalemateStartup=v);
            AddTextSetting(grid,"Talemate frontend port",()=>settings.TalemateFrontendPort.ToString(),(draft,v)=>draft.TalemateFrontendPort=ParseOptionalRange(v,1,65535,draft.ManageTalemate,draft.TalemateFrontendPort,"Talemate — frontend port"));
            AddTextSetting(grid,"Talemate backend port",()=>settings.TalemateBackendPort.ToString(),(draft,v)=>draft.TalemateBackendPort=ParseOptionalRange(v,1,65535,draft.ManageTalemate,draft.TalemateBackendPort,"Talemate — backend port"));
            AddCheckSetting(grid,"Include Talemate in Start All",()=>settings.IncludeTalemateInStartAll,(draft,v)=>draft.IncludeTalemateInStartAll=v);
            Section(grid,"RisuAI");
            AddCheckSetting(grid,"Manage RisuAI",()=>settings.ManageRisuAI,(draft,v)=>draft.ManageRisuAI=v);
            AddTextSetting(grid,"RisuAI executable",()=>settings.RisuAIExecutable,(draft,v)=>draft.RisuAIExecutable=v);
            AddCheckSetting(grid,"Include RisuAI in Start All",()=>settings.IncludeRisuAIInStartAll,(draft,v)=>draft.IncludeRisuAIInStartAll=v);
            AddCheckSetting(grid,"Open SillyTavern when ready",()=>settings.OpenTavernWhenReady,(draft,v)=>draft.OpenTavernWhenReady=v);
            AddCheckSetting(grid,"Connect Tailscale when Control Center opens",()=>settings.AutoConnectTailscale,(draft,v)=>draft.AutoConnectTailscale=v);
            Section(grid,"Shutdown and System Tray Behavior");
            AddTextSetting(grid,"Shutdown timeout (seconds)",()=>settings.ShutdownTimeoutSeconds.ToString(),(draft,v)=>draft.ShutdownTimeoutSeconds=ParseRange(v,2,300));
            AddCheckSetting(grid,"Disconnect Tailscale when Control Center exits",()=>settings.DisconnectTailscaleOnExit,(draft,v)=>draft.DisconnectTailscaleOnExit=v);
            AddCheckSetting(grid,"Minimize to system tray",()=>settings.MinimizeToTray,(draft,v)=>draft.MinimizeToTray=v);
            AddCheckSetting(grid,"Stop managed servers on exit",()=>settings.StopOnExit,(draft,v)=>draft.StopOnExit=v);
            var save=MakeButton("Save Settings",ButtonRole.Secondary,130); save.Margin=new Padding(0,12,0,0); save.Click+=delegate { try { SaveSettings(); } catch(Exception ex){MessageBox.Show(this,ex.Message,Text);return;} ApplyServiceSettings(); MessageBox.Show("Settings saved.","AI Control Center",MessageBoxButtons.OK,MessageBoxIcon.Information); }; 
            var footer=new FlowLayoutPanel {Dock=DockStyle.Bottom,Height=50,Padding=new Padding(14,5,0,4)};
            save.Margin=Padding.Empty;footer.Controls.Add(save);page.Controls.Add(footer);footer.SendToBack();
        }
        void AddTextSetting(TableLayoutPanel g,string label,Func<string> read,Action<AppSettings,string> write)
        { int r=g.RowCount++; g.RowStyles.Add(new RowStyle(SizeType.Absolute,38)); var l=new Label { Text=label,AutoSize=true,Anchor=AnchorStyles.Left,TextAlign=ContentAlignment.MiddleLeft }; var t=new ArcaneTextBox { Text=read(),Width=label.EndsWith("address")?220:96,Anchor=AnchorStyles.Left,BackColor=Color.FromArgb(15,18,23),ForeColor=Color.White,BorderStyle=BorderStyle.FixedSingle }; t.Name=label; pendingSettings.Add(draft=>{if(t.Text!=read())write(draft,t.Text);}); g.Controls.Add(l,0,r);g.Controls.Add(t,1,r); }
        void AddCheckSetting(TableLayoutPanel g,string label,Func<bool> read,Action<AppSettings,bool> write)
        { int r=g.RowCount++;g.RowStyles.Add(new RowStyle(SizeType.Absolute,34));var c=new CheckBox { Text=label,Checked=read(),AutoSize=true,ForeColor=ForeColor };c.Name=label; pendingSettings.Add(draft=>{if(c.Checked!=read())write(draft,c.Checked);});g.Controls.Add(c,0,r);g.SetColumnSpan(c,2); }
        int ParseRange(string x,int min,int max) {
            int n;
            if(!Int32.TryParse(x,out n) || n<min || n>max)
                throw new ArgumentException("Enter a timeout between "+min+" and "+max+" seconds.");
            return n;
        }
        int ParseOptionalRange(string x,int min,int max,bool managed,int previous,string field){int n;if(Int32.TryParse(x,out n)&&n>=min&&n<=max)return n;if(!managed)return previous;throw new ArgumentException(field+": enter a value between "+min+" and "+max+".");}
        void ApplyServiceSettings()
        {
            CancelBackground();
            if(!Directory.Exists(settings.TalemateDirectory)){var detected=Discovery.Detect("talemate",settings);if(detected!=null){settings.TalemateDirectory=detected.Root;settings.TalemateStartup=detected.Program;}}
            if(String.IsNullOrWhiteSpace(settings.RisuAIExecutable)){var detected=Discovery.Detect("risuai",settings);if(detected!=null)settings.RisuAIExecutable=detected.Program;}
            foreach(Service svc in services.Values)
            {
                string k=svc.Key;
                svc.Port=settings.Port(k);
                svc.Url="http://127.0.0.1:"+svc.Port+(k=="ollama"?"/api/tags":k=="comfy"?"/system_stats":"");
                try {
                    svc.WorkingDirectory=settings.Work(k);
                    svc.Executable=k=="tavern"||k=="talemate"?Path.Combine(Environment.SystemDirectory,"cmd.exe"):settings.ProgramPath(k);
                    string args=k=="comfy"?settings.ComfyArgs:k=="ollama"?settings.OllamaArgs:k=="talemate"?"":""+settings.TavernArgs;
                    svc.Arguments=(k=="comfy"?"\""+Path.Combine(settings.ComfyDirectory??"","main.py")+"\" ":"")+(args??"").Replace("{port}",svc.Port.ToString());
                    if(k=="talemate")svc.Arguments="";
                } catch(ArgumentException){svc.Executable="";svc.WorkingDirectory="";}
                string signature=String.Join("\0",settings.Root(k),svc.Executable,svc.WorkingDirectory,svc.Arguments,svc.Url,settings.Managed(k).ToString(),k=="tavern"?settings.TavernStartup:k=="talemate"?settings.TalemateStartup:"");
                if(svc.ConfigKey!=signature){svc.ConfigKey=signature;svc.ConfigGeneration++;svc.History.Reset();svc.StartupFailure=null;svc.LastPid=0;svc.ExitDetail=null;svc.Intent=null;}
            }
        }
        bool Configure(bool first,bool scan)
        {
            using(var editor=new Setup(settings,first)){
                if(scan)editor.BeginScan();
                if(editor.ShowDialog(this)!=DialogResult.OK)return false;
                var draft=editor.Result;
                var next=workflows.Copy();
                foreach(var member in LegacyMember.Dashboard){
                    string key=member.Key;
                    if(!member.Included(draft))next.Active.Members.Remove(key);
                    else if(!next.Active.Members.Contains(key))next.Active.Members.Add(key);
                }
                if(!ConfirmRemovedRules(next))return false;
                try{ProfileFiles.Setup(settingsPath,WorkflowPath,draft,next);}
                catch(Exception ex){MessageBox.Show(this,"Could not complete setup. Reopen to review any pending save. "+ex.Message,Text);return false;}
                settings=draft;workflows=next;ApplyServiceSettings();BindWorkflows();ControlsForState();return true;
            }
        }
        void SetState(Service s,State state,string detail)
        {
            s.Status=state;
            s.Outcome="127.0.0.1:"+s.Port+(String.IsNullOrEmpty(detail)?"":"   •   "+detail);
            if(s.StatusLabel!=null){s.StatusLabel.Text=Caption(state);s.StatusLabel.ForeColor=ArcaneTheme.Status(s.StatusLabel.Text);s.StatusLabel.AccessibleDescription=detail;}
            if(s.Detail!=null)s.Detail.Text=s.Outcome;
        }
        volatile bool releasing;
        bool WindowClosed { get { return releasing || Disposing || IsDisposed; } }
        protected override void Dispose(bool disposing){
            if(disposing && !releasing){
                releasing=true;
                refreshTimer.Stop();refreshTimer.Dispose();
                CancelBackground();
                if(gpuCancel!=null)gpuCancel.Cancel();
                if(presetCancel!=null)presetCancel.Cancel();
                if(maintenanceCancel!=null)maintenanceCancel.Cancel();
                updateCancel.Cancel();
                var menu=tray.ContextMenuStrip;tray.Dispose();if(menu!=null)menu.Dispose();health.Dispose();
                // Releasing a process wrapper does not terminate a leave-running service.
                foreach(var service in services.Values)if(service.Root!=null)service.Root.Dispose();
                foreach(var state in customStates.Values)if(state.Owned!=null)state.Owned.Dispose();
            }
            base.Dispose(disposing);
        }
        internal virtual async Task<string> GpuSample(CancellationToken token){
            return await RunGpuQuery(Safety.Tool("nvidia-smi.exe"),token).ConfigureAwait(false);
        }
        internal static async Task<string> RunGpuQuery(string executable,CancellationToken token){
            var psi=new ProcessStartInfo(executable,
                "--query-gpu=name,utilization.gpu,memory.used,memory.total --format=csv,noheader,nounits"){
                UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
            using(Process p=Process.Start(psi)){
                var streams=Task.WhenAll(Safety.ReadLimited(p.StandardOutput,16384),Safety.ReadLimited(p.StandardError,8192));
                bool exited=await Task.Run(delegate{
                    var clock=Stopwatch.StartNew();
                    while(!p.WaitForExit(100)){
                        if(!token.IsCancellationRequested && clock.ElapsedMilliseconds<2000)continue;
                        try{p.Kill();}catch(InvalidOperationException){}
                        return false;
                    }
                    return true;
                }).ConfigureAwait(false);
                var output=await streams.ConfigureAwait(false);
                if(!exited && !token.IsCancellationRequested)throw new TimeoutException("nvidia-smi.exe timed out.");
                return exited?output[0]:null;
            }
        }
        internal sealed class GpuReading {
            internal string Name; internal int Utilization,Used,Total,DeviceCount;
        }
        internal static bool TryParseGpuOutput(string output,out GpuReading reading){
            reading=null;
            if(String.IsNullOrWhiteSpace(output))return false;
            string firstName=null;int count=0;long utilization=0,usedTotal=0,memoryTotal=0;
            foreach(string row in output.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries)){
                string[] fields=row.Split(',');int util,used,total;
                if(fields.Length<4 || String.IsNullOrWhiteSpace(fields[0]) ||
                    !Int32.TryParse(fields[1].Trim(),out util) || !Int32.TryParse(fields[2].Trim(),out used) ||
                    !Int32.TryParse(fields[3].Trim(),out total) || util<0 || util>100 || used<0 || total<=0 || used>total)continue;
                if(usedTotal+used>Int32.MaxValue || memoryTotal+total>Int32.MaxValue)continue;
                if(firstName==null)firstName=fields[0].Trim();
                count++;utilization+=util;usedTotal+=used;memoryTotal+=total;
            }
            if(count==0)return false;
            reading=new GpuReading{Name=firstName,Utilization=(int)(utilization/count),Used=(int)usedTotal,Total=(int)memoryTotal,DeviceCount=count};
            return true;
        }
        string gpuFailure;
        async Task RefreshGpu(CancellationToken token){
            try{
                string line=await GpuSample(token);
                if(token.IsCancellationRequested || WindowClosed)return;
                GpuReading sample;
                if(TryParseGpuOutput(line,out sample)){
                    gpuLabel.Text="GPU  "+sample.Utilization+"%";
                    vramBar.Maximum=sample.Total;vramBar.Value=sample.Used;vramBar.Invalidate();
                    vramLabel.Text=(sample.Used/1024.0).ToString("0.0")+" / "+(sample.Total/1024.0).ToString("0.0")+" GB VRAM";
                    if(gpuFailure!=null){System.Diagnostics.Debug.WriteLine("GPU monitoring recovered.");gpuFailure=null;}
                    return;
                }
                NoteGpuFailure(line==null?"sample timed out or was cancelled":"malformed or unsupported nvidia-smi output");
            }catch(OperationCanceledException){return;}
            catch(FileNotFoundException){NoteGpuFailure("nvidia-smi.exe not found in the standard NVIDIA location or PATH");}
            catch(TimeoutException){NoteGpuFailure("nvidia-smi.exe timed out");}
            catch(Exception ex){NoteGpuFailure("nvidia-smi.exe failed ("+ex.GetType().Name+")");}
            if(token.IsCancellationRequested || WindowClosed)return;
            gpuLabel.Text="GPU monitoring unavailable";vramLabel.Text="VRAM —";vramBar.Value=0;vramBar.Invalidate();
        }
        void NoteGpuFailure(string reason){
            if(gpuFailure==reason)return;
            gpuFailure=reason;
            System.Diagnostics.Debug.WriteLine("GPU monitoring: "+reason+".");
            if(events.Active)events.Record(Area.Controller,Decision.TransportFailure,false);
        }
        // A hidden service page may have no handle. Marshal output through the form.
        void Log(Service s,string line)
        {
            if(WindowClosed || !IsHandleCreated || s.Log==null)return;
            if(line.Length>4096)line=line.Substring(0,4096);
            bool worker=InvokeRequired;
            lock(s.PendingOutput){
                // Apply backpressure only to pipe readers. UI messages drain queued lines first.
                while(worker && s.PendingOutput.Length>=32768 && !WindowClosed)
                    Monitor.Wait(s.PendingOutput,100);
                if(WindowClosed)return;
                s.PendingOutput.Append("[").Append(DateTime.Now.ToString("HH:mm:ss")).Append("] ").AppendLine(line);
                if(worker){
                    if(s.FlushPosted)return;
                    s.FlushPosted=true;
                }
            }
            if(!worker){FlushOutput(s,false);return;}
            try{BeginInvoke(new Action(()=>FlushOutput(s,true)));}
            catch(InvalidOperationException){
                lock(s.PendingOutput){
                    s.FlushPosted=false;s.PendingOutput.Clear();Monitor.PulseAll(s.PendingOutput);
                }
            }
        }
        void FlushOutput(Service s,bool posted)
        {
            string block;
            lock(s.PendingOutput){
                if(posted)s.FlushPosted=false;
                block=s.PendingOutput.ToString();s.PendingOutput.Clear();
                Monitor.PulseAll(s.PendingOutput);
            }
            if(WindowClosed || block.Length==0 || s.Log.IsDisposed)return;
            if(s.Log.TextLength+block.Length>90000){
                string text=s.Log.Text;
                int cut=text.IndexOf('\n',45000);
                s.Log.Text="[Earlier output truncated]"+Environment.NewLine+text.Substring(cut<0?45000:cut+1);
            }
            s.Log.AppendText(block);
        }
        void OpenUrl(string url) { try{Process.Start(new ProcessStartInfo(url){UseShellExecute=true});}catch(Exception ex){MessageBox.Show("Could not open browser: "+ex.Message,"AI Control Center",MessageBoxButtons.OK,MessageBoxIcon.Error);} }
    }
    static class Program
    {
        static DialogResult DecideRestore(MainForm.RestoreChoice mode){
            if(mode==MainForm.RestoreChoice.UndoOnly || mode==MainForm.RestoreChoice.DiscardOnly){
                string action=mode==MainForm.RestoreChoice.UndoOnly?
                    "Restore the verified previous profile? This replaces the current files.":
                    "Discard the unreadable staged backup and retain the local profile?";
                return MessageBox.Show("The staged backup is missing or invalid. "+action+" Cancel exits without changes.",
                    "Restore review",MessageBoxButtons.OKCancel,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)
                    ==DialogResult.OK?DialogResult.No:DialogResult.Cancel;
            }
            string prompt=mode==MainForm.RestoreChoice.Keep?
                "Restore finished but cleanup was interrupted. Yes keeps the verified installed profile. No restores the previous local profile.":
                mode==MainForm.RestoreChoice.Retry?
                "Restore was interrupted. Yes reviews the staged settings again. No restores the previous local profile.":
                "Review the staged backup before applying it? No discards the pending restore.";
            return MessageBox.Show(prompt+" Cancel exits without activating this profile.",
                "Restore review",MessageBoxButtons.YesNoCancel,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button3);
        }
        internal static bool StartupGate(string profile,bool handshake,Func<string,bool> approve,out bool reviewed,out bool restored){
            reviewed=false;
            if(!MainForm.RestoreGate(profile,handshake,DecideRestore,out restored))return false;
            return ProfileFiles.Review(profile,message=>!handshake && approve(message),out reviewed);
        }
        [STAThread] static int Main(string[] args)
        {
            Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            if(args.Length>0 && (args[0]=="--install" || args[0]=="--recover" || args[0]=="--recover-only"))return UpdateInstall.WorkerMain(args);
            string config=null;
            bool first;
            string gateName=@"Local\AIControlCenter-v1.1";
            using(var gate=new Mutex(true,gateName,out first)){
                if(!first){if(args.Length==0)MessageBox.Show("AI Control Center is already running.");return 1;}
                try{
                    bool probe=args.Length>=2 && args[0]=="--update-probe";
                    bool handshake=probe || (args.Length>=2 && args[0]=="--update-start");
                    var install=new UpdateInstall(AppDomain.CurrentDomain.BaseDirectory);
                    if(File.Exists(install.Journal) && !handshake){install.Prepare(true);install.Begin(true,false);return 0;}
                    bool reviewed;
                    string profile=config??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AIControlCenter","settings.xml");
                    bool restored;
                    if(!StartupGate(profile,handshake,message=>MessageBox.Show(message,"Configuration recovery",
                        MessageBoxButtons.OKCancel,MessageBoxIcon.Warning)==DialogResult.OK,out reviewed,out restored))return 1;
                    using(var form=new MainForm(config)){
                        form.RecoveryReviewed=reviewed || restored;form.RecordReview(reviewed,restored);
                        form.UpdateRestart=handshake || Array.IndexOf(args,"--update-resume")>=0;
                        if(handshake){
                            Guid id;if(!Guid.TryParseExact(args[1],"N",out id))return 1;
                            using(var ready=EventWaitHandle.OpenExisting(UpdateInstall.Signal(id.ToString("N")))){
                                form.ConfirmStartup=delegate{ready.Set();if(probe)form.FinishUpdateProbe();};
                                if(probe){form.ShowInTaskbar=false;form.Opacity=0;}
                                Application.Run(form);
                            }
                        }else Application.Run(form);
                    }
                    return 0;
                }catch(Exception ex){if(args.Length==0)MessageBox.Show(ex.Message,"AI Control Center");return 1;}
            }
        }
    }
}
