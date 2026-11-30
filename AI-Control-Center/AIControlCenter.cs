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
[assembly: System.Reflection.AssemblyVersion("1.5.2.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.5.2.0")]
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
        public bool StopOnExit = false;
        public int StartupTimeoutSeconds = 120;
        public int ShutdownTimeoutSeconds = 20;
    }

    public partial class MainForm : Form
    {
        enum State { Offline, Starting, Online, Stopping, Error }
        class Service
        {
            public string Key, Name, Url, WorkingDirectory, Executable, Arguments;
            public int Port;
            public State Status = State.Offline;
            public Process Root;
            public Button Start, Stop, Restart;
            public DateTime? WaitSince;
            public bool Free, Verified;
            public string Error = "";
            public TextBox Log;
            public Label StatusLabel;
            public Label Detail;
        }

        AppSettings settings;
        readonly Dictionary<string, Service> services = new Dictionary<string, Service>();
        
        readonly TabControl tabs = new TabControl();
        readonly Label gpuLabel = new Label();
        readonly ProgressBar vramBar = new ProgressBar();
        readonly Label vramLabel = new Label();
        readonly NotifyIcon tray = new NotifyIcon();
        readonly System.Windows.Forms.Timer refreshTimer = new System.Windows.Forms.Timer();
        readonly string settingsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AIControlCenter", "settings.xml");
        

        readonly bool fresh;
        public MainForm() : this(null) {}
        internal MainForm(string configPath)
        {
            if(configPath!=null) settingsPath=configPath;
            fresh=!File.Exists(settingsPath); settings = LoadSettings(); LocateVpn=ConfiguredVpn;
            Icon = Branding.ApplicationIcon;
            Text = "AI Control Center v1.5.2"; MinimumSize = new Size(860, 620); Size = new Size(1000, 720);
            StartPosition = FormStartPosition.CenterScreen; BackColor = Color.FromArgb(20, 23, 29); ForeColor = Color.FromArgb(230, 234, 240);
            Font = new Font("Segoe UI", 9F); BuildServices(); ApplyServiceSettings(); BuildUI(); ControlsForState();
            refreshTimer.Interval=2500;
            refreshTimer.Tick+=async delegate { await Tick(); };
            Shown+=async delegate {
                if(fresh && !Configure(true,false)){allowClose=true;Close();return;}
                await Run(async delegate { await RefreshStates(); await StartGroup(true); });
                refreshTimer.Start();
            };
            Resize+=delegate { if(settings.MinimizeToTray && WindowState==FormWindowState.Minimized) Hide(); };
            FormClosing += OnClosing;
        }

        AppSettings LoadSettings()
        {
            if (File.Exists(settingsPath)) {
                try {
                    using (var reader=Safety.SettingsReader(settingsPath)) {
                        var config=(AppSettings)new XmlSerializer(typeof(AppSettings)).Deserialize(reader);
                        if(config.StartupTimeoutSeconds<2 || config.StartupTimeoutSeconds>900 ||
                           config.ShutdownTimeoutSeconds<2 || config.ShutdownTimeoutSeconds>300)
                            throw new InvalidDataException("Timeout outside the supported range.");
                        return config;
                    }
                } catch(Exception ex) { throw new InvalidDataException("Cannot safely load settings.xml. Restore a trusted backup or rename the file to use first-time setup. "+ex.GetBaseException().Message,ex); }
            }
            return new AppSettings();
        }
        void SaveSettings()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(settingsPath));
            string temp=settingsPath+"."+Guid.NewGuid().ToString("N")+".tmp";
            try { using (FileStream f=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)) new XmlSerializer(typeof(AppSettings)).Serialize(f,settings);
                if(File.Exists(settingsPath))File.Replace(temp,settingsPath,null);else File.Move(temp,settingsPath);
            } finally {if(File.Exists(temp))File.Delete(temp);}
        }
        void BuildServices()
        {
            services["ollama"]=new Service{Key="ollama",Name="Ollama"};
            services["comfy"]=new Service{Key="comfy",Name="ComfyUI"};
            services["tavern"]=new Service{Key="tavern",Name="SillyTavern"};
        }
        void BuildUI()
        {
            var root = new TableLayoutPanel { Dock=DockStyle.Fill, ColumnCount=1, RowCount=4, Padding=new Padding(16), BackColor=BackColor };
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 70)); root.RowStyles.Add(new RowStyle(SizeType.Absolute, 64)); root.RowStyles.Add(new RowStyle(SizeType.Absolute, 40)); root.RowStyles.Add(new RowStyle(SizeType.Percent,100)); Controls.Add(root);
            var header = new Panel { Dock=DockStyle.Fill };
            var title = new Label { Text="AI Control Center", Font=new Font("Segoe UI Semibold",20F), ForeColor=Color.White, AutoSize=true, Location=new Point(0,2) }; header.Controls.Add(title); header.Controls.Add(systemMetrics); RefreshSystem();
            var gpuPanel=new Panel{Dock=DockStyle.Right,Width=330}; header.Controls.Add(gpuPanel);
            gpuLabel.Text="GPU: checking…"; gpuLabel.AutoSize=true; gpuLabel.Anchor=AnchorStyles.Top|AnchorStyles.Left; gpuLabel.Location=new Point(0,12); gpuPanel.Controls.Add(gpuLabel);
            vramBar.Width=150; vramBar.Height=16; vramBar.Anchor=AnchorStyles.Top|AnchorStyles.Left; vramBar.Location=new Point(180,10); gpuPanel.Controls.Add(vramBar);
            vramLabel.Text="VRAM —"; vramLabel.AutoSize=true; vramLabel.Anchor=AnchorStyles.Top|AnchorStyles.Left; vramLabel.Location=new Point(180,32); gpuPanel.Controls.Add(vramLabel); root.Controls.Add(header,0,0);
            var actions = new FlowLayoutPanel { Dock=DockStyle.Fill, WrapContents=false, Padding=new Padding(0,16,0,0) };
            allStart=MakeButton("Start All",Color.FromArgb(36,129,91),112); allStart.Click+=async delegate { await Run(()=>StartGroup(false)); }; actions.Controls.Add(allStart);
            allStop=MakeButton("Stop All",Color.FromArgb(145,61,66),112); allStop.Click+=async delegate { await Run(async delegate { if(ConfirmStop("all servers and Tailscale remote access")) await StopAllManaged(); }); }; actions.Controls.Add(allStop);
            Button openT=MakeButton("Open SillyTavern",Color.FromArgb(53,75,112),154); openT.Click+=delegate { OpenFrontend(services["tavern"]); }; actions.Controls.Add(openT);
            Button openC=MakeButton("Open ComfyUI",Color.FromArgb(53,75,112),135); openC.Click+=delegate { OpenFrontend(services["comfy"]); }; actions.Controls.Add(openC);
            Button settingsButton=MakeButton("Settings",Color.FromArgb(61,67,79),100); settingsButton.Click+=delegate { tabs.SelectedIndex=4; }; actions.Controls.Add(settingsButton); root.Controls.Add(actions,0,1);
            tabs.Dock=DockStyle.Fill; tabs.Appearance=TabAppearance.Normal; AddDashboard(root); root.Controls.Add(tabs,0,3);
            AddServiceTab(services["ollama"]); AddServiceTab(services["comfy"]); AddServiceTab(services["tavern"]); AddVpnTab(); AddSettingsTab();
            tray.Icon=Branding.ApplicationIcon; tray.Text="AI Control Center"; tray.Visible=true; var menu=new ContextMenuStrip(); menu.Items.Add("Show",null,delegate { Show(); WindowState=FormWindowState.Normal; Activate(); }); menu.Items.Add("Exit",null,delegate { explicitExit=true; Close(); }); tray.ContextMenuStrip=menu; tray.DoubleClick+=delegate { Show(); WindowState=FormWindowState.Normal; Activate(); };
        }
        Button MakeButton(string text,Color color,int width) { return new Button { Text=text, Width=width, Height=38, FlatStyle=FlatStyle.Flat, BackColor=color, ForeColor=Color.White, Font=new Font("Segoe UI Semibold",9F), Margin=new Padding(0,0,10,0), Cursor=Cursors.Hand }; }
        void AddServiceTab(Service s)
        {
            var page=new TabPage(s.Name) { BackColor=Color.FromArgb(25,29,36), ForeColor=ForeColor }; tabs.TabPages.Add(page);
            var panel=new TableLayoutPanel { Dock=DockStyle.Fill, Padding=new Padding(16), ColumnCount=1, RowCount=4 }; panel.RowStyles.Add(new RowStyle(SizeType.Absolute,66)); panel.RowStyles.Add(new RowStyle(SizeType.Absolute,42)); panel.RowStyles.Add(new RowStyle(SizeType.Absolute,34)); panel.RowStyles.Add(new RowStyle(SizeType.Percent,100)); page.Controls.Add(panel);
            var line=new FlowLayoutPanel { Dock=DockStyle.Fill, WrapContents=false, Padding=new Padding(0,12,0,0) };
            s.StatusLabel=new Label { Text="● Offline", AutoSize=true, Font=new Font("Segoe UI Semibold",13F), ForeColor=Color.Silver, Margin=new Padding(0,0,32,0) }; line.Controls.Add(s.StatusLabel);
            Button start=s.Start=MakeButton("Start",Color.FromArgb(36,129,91),82); start.Click+=async delegate { await Run(()=>StartService(s)); }; line.Controls.Add(start);
            Button stop=s.Stop=MakeButton("Stop",Color.FromArgb(145,61,66),82); stop.Click+=async delegate { await Run(async delegate { if(ConfirmStop(s.Name)) await StopService(s); }); }; line.Controls.Add(stop);
            Button restart=s.Restart=MakeButton("Restart",Color.FromArgb(80,91,111),92); restart.Click+=async delegate { await Run(async delegate { if(ConfirmStop(s.Name) && await StopService(s)) await StartService(s); }); }; line.Controls.Add(restart); panel.Controls.Add(line,0,0);
            s.Detail=new Label { Text="127.0.0.1:"+s.Port, AutoSize=true, ForeColor=Color.Silver, Dock=DockStyle.Fill }; panel.Controls.Add(s.Detail,0,1);
            var logTitle=new Label { Text="Service log",AutoSize=true,ForeColor=Color.FromArgb(185,195,210),Dock=DockStyle.Fill }; panel.Controls.Add(logTitle,0,2);
            s.Log=new TextBox { Dock=DockStyle.Fill, Multiline=true, ReadOnly=true, ScrollBars=ScrollBars.Vertical, BackColor=Color.FromArgb(14,17,22), ForeColor=Color.FromArgb(210,218,228), BorderStyle=BorderStyle.FixedSingle, Font=new Font("Consolas",9F) }; panel.Controls.Add(s.Log,0,3);
        }
        void AddSettingsTab()
        {
            var page=new TabPage("Settings") { BackColor=Color.FromArgb(25,29,36), ForeColor=ForeColor }; tabs.TabPages.Add(page);
            var outer=new Panel { Dock=DockStyle.Fill, AutoScroll=true, Padding=new Padding(18) }; page.Controls.Add(outer);
            var grid=new TableLayoutPanel { AutoSize=true, Dock=DockStyle.Top, ColumnCount=2, Padding=new Padding(0), Width=860 }; grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,250)); grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,560)); outer.Controls.Add(grid);
            var scan=MakeButton("Scan for Installations",Color.FromArgb(36,129,91),185);
            var configure=MakeButton("Configure services…",Color.FromArgb(53,75,112),180);
            scan.Click+=async delegate{await Run(async delegate{Configure(false,true);await RefreshStates();});};
            configure.Click+=async delegate{await Run(async delegate{Configure(false,false);await RefreshStates();});};
            grid.RowCount=1;grid.RowStyles.Add(new RowStyle(SizeType.Absolute,48));grid.Controls.Add(scan,0,0);grid.Controls.Add(configure,1,0);
            AddTextSetting(grid,"Ollama keep-alive",()=>settings.OllamaKeepAlive,v=>settings.OllamaKeepAlive=v);
            AddTextSetting(grid,"Startup timeout (seconds)",()=>settings.StartupTimeoutSeconds.ToString(),v=>settings.StartupTimeoutSeconds=ParseRange(v,120,5,900));
            AddTextSetting(grid,"Shutdown timeout (seconds)",()=>settings.ShutdownTimeoutSeconds.ToString(),v=>settings.ShutdownTimeoutSeconds=ParseRange(v,20,2,300));
            AddTextSetting(grid,"SillyTavern frontend address",()=>settings.TavernHost,v=>settings.TavernHost=v);
            AddTextSetting(grid,"ComfyUI frontend address",()=>settings.ComfyHost,v=>settings.ComfyHost=v);
            AddCheckSetting(grid,"Open SillyTavern as a Chrome app",()=>settings.TavernAppMode,v=>settings.TavernAppMode=v);
            AddCheckSetting(grid,"Open ComfyUI as a Chrome app",()=>settings.ComfyAppMode,v=>settings.ComfyAppMode=v);
            AddCheckSetting(grid,"Start Ollama with app",()=>settings.AutoStartOllama,v=>settings.AutoStartOllama=v);
            AddCheckSetting(grid,"Start ComfyUI with app",()=>settings.AutoStartComfy,v=>settings.AutoStartComfy=v);
            AddCheckSetting(grid,"Start SillyTavern with app",()=>settings.AutoStartTavern,v=>settings.AutoStartTavern=v);
            AddCheckSetting(grid,"Open SillyTavern when ready",()=>settings.OpenTavernWhenReady,v=>settings.OpenTavernWhenReady=v);
            AddCheckSetting(grid,"Connect Tailscale when Control Center opens",()=>settings.AutoConnectTailscale,v=>settings.AutoConnectTailscale=v);
            AddCheckSetting(grid,"Disconnect Tailscale when Control Center exits",()=>settings.DisconnectTailscaleOnExit,v=>settings.DisconnectTailscaleOnExit=v);
            AddCheckSetting(grid,"Minimize to system tray",()=>settings.MinimizeToTray,v=>settings.MinimizeToTray=v);
            AddCheckSetting(grid,"Stop managed servers on exit",()=>settings.StopOnExit,v=>settings.StopOnExit=v);
            var save=MakeButton("Save Settings",Color.FromArgb(53,75,112),130); save.Margin=new Padding(0,12,0,0); save.Click+=delegate { try { Frontend.Address(settings.TavernHost,settings.TavernPort); Frontend.Address(settings.ComfyHost,settings.ComfyPort); SaveSettings(); } catch(Exception ex){MessageBox.Show(this,ex.Message,Text);return;} ApplyServiceSettings(); MessageBox.Show("Settings saved.","AI Control Center",MessageBoxButtons.OK,MessageBoxIcon.Information); }; int saveRow=grid.RowCount++;grid.RowStyles.Add(new RowStyle(SizeType.Absolute,60));grid.Controls.Add(save,0,saveRow);grid.SetColumnSpan(save,2); MaintenanceLayout(grid);
        }
        void AddTextSetting(TableLayoutPanel g,string label,Func<string> read,Action<string> write)
        { int r=g.RowCount++; g.RowStyles.Add(new RowStyle(SizeType.Absolute,38)); var l=new Label { Text=label,AutoSize=true,Anchor=AnchorStyles.Left,TextAlign=ContentAlignment.MiddleLeft }; var t=new TextBox { Text=read(),Width=530,BackColor=Color.FromArgb(15,18,23),ForeColor=Color.White,BorderStyle=BorderStyle.FixedSingle }; t.TextChanged+=delegate { write(t.Text); }; g.Controls.Add(l,0,r);g.Controls.Add(t,1,r); }
        void AddCheckSetting(TableLayoutPanel g,string label,Func<bool> read,Action<bool> write)
        { int r=g.RowCount++;g.RowStyles.Add(new RowStyle(SizeType.Absolute,34));var c=new CheckBox { Text=label,Checked=read(),AutoSize=true,ForeColor=ForeColor };c.CheckedChanged+=delegate { write(c.Checked); };g.Controls.Add(c,0,r);g.SetColumnSpan(c,2); }
        int ParsePort(string x,int d) { int n; return Int32.TryParse(x,out n)&&n>0&&n<65536?n:d; }
        int ParseRange(string x,int d,int min,int max) { int n; return Int32.TryParse(x,out n)&&n>=min&&n<=max?n:d; }
        void ApplyServiceSettings()
        {
            foreach(Service svc in services.Values)
            {
                string k=svc.Key;
                svc.Port=settings.Port(k);
                svc.Url="http://127.0.0.1:"+svc.Port+(k=="ollama"?"/api/tags":k=="comfy"?"/system_stats":"");
                try {
                    svc.WorkingDirectory=settings.Work(k);
                    svc.Executable=k=="tavern"?Path.Combine(Environment.SystemDirectory,"cmd.exe"):settings.ProgramPath(k);
                    string args=k=="comfy"?settings.ComfyArgs:k=="ollama"?settings.OllamaArgs:settings.TavernArgs;
                    svc.Arguments=(k=="comfy"?"\""+Path.Combine(settings.ComfyDirectory??"","main.py")+"\" ":"")+(args??"").Replace("{port}",svc.Port.ToString());
                } catch(ArgumentException){svc.Executable="";svc.WorkingDirectory="";}
            }
        }
        bool Configure(bool first,bool scan)
        {
            using(var editor=new Setup(settings,first)){
                if(scan)editor.BeginScan();
                if(editor.ShowDialog(this)!=DialogResult.OK)return false;
                var previous=settings;settings=editor.Result;
                try{SaveSettings();}catch(Exception ex){settings=previous;MessageBox.Show(this,ex.Message,Text);return false;}
                ApplyServiceSettings();
                restoringSwitch=true;
                try{
                    switches["tavern"].Checked=settings.IncludeTavern;switches["comfy"].Checked=settings.IncludeComfy;
                    switches["ollama"].Checked=settings.IncludeOllama;switches["tailscale"].Checked=settings.IncludeTailscale;
                }finally{restoringSwitch=false;}
                ControlsForState();return true;
            }
        }
        void SetState(Service s,State state,string detail)
        { s.Status=state;if(s.StatusLabel!=null){s.StatusLabel.Text="● "+state.ToString();s.StatusLabel.ForeColor=state==State.Online?Color.LightGreen:state==State.Error?Color.Salmon:state==State.Starting||state==State.Stopping?Color.Khaki:Color.Silver;}if(s.Detail!=null)s.Detail.Text="127.0.0.1:"+s.Port+(String.IsNullOrEmpty(detail)?"":"   •   "+detail); }
        async Task RefreshGpu()
        {
            try { var psi=new ProcessStartInfo(Safety.Tool("nvidia-smi.exe"),"--query-gpu=temperature.gpu,utilization.gpu,memory.used,memory.total,power.draw --format=csv,noheader,nounits") {UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true}; using(Process p=Process.Start(psi)){var read=Safety.ReadLimited(p.StandardOutput,16384);var drain=Safety.ReadLimited(p.StandardError,8192);if(!await Task.Run(()=>p.WaitForExit(2000))){p.Kill();throw new TimeoutException();}string line=await read;await drain;string[] a=line.Trim().Split(',');if(a.Length>=4){int temp=Int32.Parse(a[0].Trim()),util=Int32.Parse(a[1].Trim()),used=Int32.Parse(a[2].Trim()),total=Int32.Parse(a[3].Trim());gpuLabel.Text="GPU  "+temp+"°C   "+util+"%"+(a.Length>4?"   "+a[4].Trim()+" W":"");vramBar.Maximum=Math.Max(1,total);vramBar.Value=Math.Min(used,vramBar.Maximum);vramLabel.Text=(used/1024.0).ToString("0.0")+" / "+(total/1024.0).ToString("0.0")+" GB VRAM";return;}} }catch{} gpuLabel.Text="GPU monitoring unavailable";vramLabel.Text="VRAM —";vramBar.Value=0;
        }
        void Log(Service s,string line) { if(s.Log==null||s.Log.IsDisposed)return; if(line.Length>4096)line=line.Substring(0,4096); if(s.Log.InvokeRequired){try{s.Log.Invoke(new Action<Service,string>(Log),s,line);}catch{}return;} if(s.Log.TextLength>90000)s.Log.Text=s.Log.Text.Substring(45000); s.Log.AppendText("["+DateTime.Now.ToString("HH:mm:ss")+"] "+line+Environment.NewLine); }
        void OpenUrl(string url) { try{Process.Start(new ProcessStartInfo(url){UseShellExecute=true});}catch(Exception ex){MessageBox.Show("Could not open browser: "+ex.Message,"AI Control Center",MessageBoxButtons.OK,MessageBoxIcon.Error);} }
    }
    static class Program
    { [STAThread] static void Main(){Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);bool first; using(var gate=new Mutex(true,@"Local\AIControlCenter-v1.1",out first)) { if(first) {try {Application.Run(new MainForm());}catch(InvalidDataException ex){MessageBox.Show(ex.Message,"AI Control Center settings");}} else MessageBox.Show("AI Control Center is already running."); }} }
}
