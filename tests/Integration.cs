using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;
using AIControlCenter;

class StopFixture:MainForm
{
    internal string[] Failures=new string[0];
    internal string Prompt="",Report="";
    internal int Calls,Disconnects;
    internal bool Approve,Success=true;
    internal StopFixture(string path):base(path){LocateVpn=()=>"fixture";}
    internal override Task<string> StopMember(string id){
        Calls++;return Task.FromResult(Failures.Contains(id)?"refused":null);
    }
    internal override Task<bool> DisconnectAfterStop(){Disconnects++;return Task.FromResult(Success);}
    internal override bool ConfirmDisconnectAfterFailure(string failures){Prompt=failures;return Approve;}
    internal override void ReportStopFailure(string message){Report=message;}
}

class HarnessForm:MainForm
{
    readonly string folder;
    readonly bool substitute;
    public HarnessForm(string path):base(path) {
        folder=Path.GetDirectoryName(path); LocateVpn=()=>Path.Combine(folder,"VpnFixture.exe");
        try { Identity.Listeners(0); } catch(System.ComponentModel.Win32Exception e) {
            if(e.NativeErrorCode!=5) throw;
            substitute=true;
            Console.WriteLine("Restricted host: fixture PID registration replaces Windows TCP table.");
        }
    }
    protected override Task<bool> Ready(string key,string url,System.Threading.CancellationToken token)
    {
        if(key=="custom" && WorkflowPort>0)return Task.FromResult(WorkflowHealthy);
        if(!substitute) return base.Ready(key,url,token);
        // Restricted-host transport: fixtures register only after successfully binding.
        if(key=="ollama" && File.Exists(Path.Combine(folder,"ollama.exit")))
            File.WriteAllText(Path.Combine(folder,"release"),"");
        return Task.FromResult(File.Exists(Path.Combine(folder,new Uri(url).Port+".pid")));
    }
    internal int WorkflowPort, WorkflowPid;internal bool WorkflowHealthy;
    public int[] Probe(int port) { return ListenerIds(port); }
    protected override int[] ListenerIds(int port) {
        if(port==WorkflowPort && WorkflowPort>0)return WorkflowPid==0?new int[0]:new[]{WorkflowPid};
        if(!substitute) return base.ListenerIds(port);
        string file=Path.Combine(folder,port+".pid");
        if(!File.Exists(file)) return new int[0];
        int id;
        if(!int.TryParse(File.ReadAllText(file),out id)) return new int[0];
        try { using(var p=Process.GetProcessById(id)) if(!p.HasExited) return new[]{id}; } catch(ArgumentException) {}
        return new int[0];
    }
    internal string Daemon="Stopped";
    internal override string ReadDaemon(){return Daemon;}
    internal override void StartDaemon(){Daemon="Running";}
    internal override string VpnDesktopPath(string cli){return cli==null?null:Path.Combine(folder,"TrayFixture.exe");}
    public bool AllowUpdate;
    protected override bool ConfirmUpdate(string text){ return AllowUpdate; }
    protected override bool ConfirmStop(string name) { return true; }
}

partial class Integration
{
    static readonly BindingFlags Hidden=BindingFlags.NonPublic|BindingFlags.Instance;
    static HarnessForm form;
    static string dir;
    static IDictionary servers;
    static object Field(string name) { return typeof(MainForm).GetField(name,Hidden).GetValue(form); }
    static Task Call(string name,params object[] args)
    { return (Task)typeof(MainForm).GetMethod(name,Hidden).Invoke(form,args); }
    static string State(string key)
    { object s=servers[key]; return s.GetType().GetField("Status").GetValue(s).ToString(); }
    static Button Button(string key,string name)
    { object s=servers[key]; return (Button)s.GetType().GetField(name).GetValue(s); }
    static void Check(bool ok,string note)
    { if(!ok) { foreach(string key in servers.Keys) { object svc=servers[key]; Console.WriteLine(key+" "+State(key)+" "+((Label)svc.GetType().GetField("Detail").GetValue(svc)).Text+" "+((TextBox)svc.GetType().GetField("Log").GetValue(svc)).Text); } throw new Exception(note); } Console.WriteLine("PASS "+note); }
    static int Count(string key) { return File.ReadAllLines(Path.Combine(dir,key+".count")).Length; }
    static int Port(string key) { object s=servers[key];return (int)s.GetType().GetField("Port").GetValue(s); }
    static Process External(string key,bool other)
    {
        var info=new ProcessStartInfo { WorkingDirectory=dir,UseShellExecute=false,CreateNoWindow=true };
        if(key=="tavern")
        {
            info.FileName="node.exe";
            info.Arguments=(other?"different.js":"server.js")+" --port "+Port(key);
        }
        else
        {
            info.FileName=Path.Combine(dir,key=="comfy"?"python.exe":"ollama.exe");
            info.Arguments=key=="comfy"?"main.py --port "+Port(key):"serve";
            info.EnvironmentVariables["OLLAMA_HOST"]="127.0.0.1:"+Port(key);
        }
        return Process.Start(info);
    }
    static async Task WaitState(string key,string state)
    {
        for(int i=0;i<30;i++)
        {
            await Call("RefreshStates");
            if(State(key)==state) return;
            await Task.Delay(120);
        }
        throw new Exception(key+" expected "+state+" got "+State(key));
    }
    static void CheckDynamicTabs(MainForm window)
    {
        var model=typeof(MainForm).GetField("workflows",Hidden);
        var original=(Workflows)model.GetValue(window);
        var tabs=(TabControl)typeof(MainForm).GetField("tabs",Hidden).GetValue(window);
        var picker=(ComboBox)typeof(MainForm).GetField("tabPicker",Hidden).GetValue(window);
        var previous=tabs.SelectedTab;
        var utilities=tabs.TabPages.Cast<TabPage>().Where(p=>p.Name=="").ToArray();
        var ollama=tabs.TabPages["ollama"];
        var vpn=tabs.TabPages["tailscale"];
        var plan=original.Copy();
        var script=new RegisteredApp{Name="Launcher & helper",Target="helper.cmd"};
        var tracked=new RegisteredApp{Name="Tracked",Target="tracked.exe",AllowClose=true};
        plan.Applications.AddRange(new[]{script,tracked});
        var members=plan.Active.Members.ToArray();
        Action bind=()=>typeof(MainForm).GetMethod("BindWorkflows",Hidden).Invoke(window,null);
        try {
            model.SetValue(window,plan);
            plan.ServiceTabs=new[]{new ServiceTab{Id=script.Id},new ServiceTab{Id="tailscale"},
                new ServiceTab{Id=tracked.Id},new ServiceTab{Id="ollama",Visible=false},
                new ServiceTab{Id="tavern",Visible=false},new ServiceTab{Id="comfy",Visible=false}};
            bind();
            Check(tabs.TabPages.Cast<TabPage>().Select(p=>p.Text).SequenceEqual(new[]{script.Name,"Tailscale",
                tracked.Name,"Settings","Applications","Updates","Credits"}),"visible service order followed by utility pages");
            Check(!ollama.IsDisposed && ollama.Parent==null && tabs.TabPages["tailscale"]==vpn &&
                plan.Active.Members.SequenceEqual(members),"hidden service controls retained and VPN page reused");
            var launcher=tabs.TabPages[script.Id];
            tabs.SelectedTab=launcher;
            ((Task)typeof(MainForm).GetMethod("ObserveCustom",Hidden).Invoke(window,new object[]{script})).GetAwaiter().GetResult();
            typeof(MainForm).GetMethod("UpdateAppControls",Hidden).Invoke(window,null);
            Check(launcher.Controls.Find("CustomStart",true).Single().Enabled &&
                !launcher.Controls.Find("CustomStop",true).Single().Visible &&
                launcher.Controls.Find("CustomReset",true).Single().Visible &&
                launcher.Controls.Find("CustomStatus",true).Single().Text.Contains("Launch only"),
                "launch-only tab shares runtime state and offers the launch guard");
            tabs.SelectedTab=tabs.TabPages[tracked.Id];
            var close=tabs.SelectedTab.Controls.Find("CustomStop",true).Single();
            Check(close.Visible && !close.Enabled && !tabs.SelectedTab.Controls.Find("CustomReset",true).Single().Visible,
                "graceful close waits for verified runtime capability");
            plan=plan.Copy();model.SetValue(window,plan);
            plan.Applications.Single(a=>a.Id==tracked.Id).Name="Renamed";
            bind();
            Check(tabs.SelectedTab.Text=="Renamed" && tabs.SelectedTab.Name==tracked.Id,"selection follows registration ID across edits");
            plan.Applications.RemoveAll(a=>a.Id==tracked.Id);
            bind();
            Check(close.IsDisposed && tabs.SelectedTab==launcher,"orphaned page removed with safe selection fallback");
            var many=Enumerable.Range(0,24).Select(i=>new RegisteredApp{Name="Long application name "+i,Target="example.exe"}).ToArray();
            plan.Applications.AddRange(many);
            plan.ServiceTabs=many.Select(a=>new ServiceTab{Id=a.Id}).ToArray();
            bind();
            picker.SelectedItem=utilities.Last();
            typeof(ComboBox).GetMethod("OnSelectionChangeCommitted",Hidden).Invoke(picker,new object[]{EventArgs.Empty});
            Check(picker.Visible && picker.Items.Count==tabs.TabCount && tabs.SelectedTab==utilities.Last(),
                "overflow selector reaches Credits");
            tabs.SelectedTab=tabs.TabPages[many.First().Id];
            Check(picker.SelectedItem==tabs.SelectedTab,"tab selection updates overflow selector");
            plan.ResetServiceTabs();
            foreach(var tab in plan.ServiceTabs)tab.Visible=false;
            bind();
            typeof(MainForm).GetMethod("ShowVpnTab",Hidden).Invoke(window,null);
            Check(tabs.TabPages.Cast<TabPage>().SequenceEqual(utilities) && tabs.SelectedTab.Text=="Settings",
                "all hidden leaves utilities accessible and VPN exit navigation safe");
        } finally {
            model.SetValue(window,original);
            bind();
            tabs.SelectedTab=previous;
        }
        Check(tabs.TabPages["ollama"]==ollama && tabs.TabPages["tailscale"]==vpn,"restored layout reuses built-in controls");
    }

    static void CheckNavigation(MainForm window,Setup setup)
    {
        var tabs=(TabControl)typeof(MainForm).GetField("tabs",Hidden).GetValue(window);
        var pages=(TabControl)typeof(Setup).GetField("pages",Hidden).GetValue(setup);
        var original=tabs.TabPages.Cast<TabPage>().ToArray();
        var selected=tabs.SelectedTab;
        var vpn=original.Single(p=>p.Text=="Tailscale");
        var settings=original.Single(p=>p.Text=="Settings");
        var toggle=settings.Controls.Find("ShowArtwork",true).Single();
        Check(selected.Text=="Ollama" && pages.SelectedTab.Text=="SillyTavern","default dashboard and setup pages");
        foreach(var page in original){
            tabs.SelectedTab=page;
            Check(tabs.SelectedTab==page,"select "+page.Text);
        }
        var busy=typeof(MainForm).GetField("busy",Hidden);
        var refresh=typeof(MainForm).GetMethod("ControlsForState",Hidden);
        try {
            tabs.TabPages.Remove(settings);
            tabs.TabPages.Remove(vpn);
            tabs.TabPages.Add(settings);
            tabs.TabPages.Add(vpn);
            tabs.SelectedTab=selected;
            typeof(MainForm).GetMethod("ShowVpnTab",Hidden).Invoke(window,null);
            Check(tabs.SelectedTab==vpn,"VPN navigation follows moved page");
            busy.SetValue(window,true);
            refresh.Invoke(window,null);
            Check(!toggle.Enabled,"busy state disables moved Settings");
            busy.SetValue(window,false);
            typeof(MainForm).GetMethod("BindWorkflows",Hidden).Invoke(window,null);
            Check(toggle.Enabled,"workflow binding restores moved Settings");
            var target=pages.TabPages["comfy"];
            pages.TabPages.Remove(target);
            pages.TabPages.Add(target);
            setup.SelectServicePage("comfy");
            Check(pages.SelectedTab==target && target.Text=="ComfyUI","setup validation follows service key");
        } finally {
            busy.SetValue(window,false);
            tabs.TabPages.Clear();
            tabs.TabPages.AddRange(original);
            tabs.SelectedTab=selected;
            refresh.Invoke(window,null);
        }
    }

    static async Task StopDecisions(){
        string folder=Directory.CreateDirectory(Path.Combine(dir,"stop-decisions")).FullName;
        string path=Path.Combine(folder,"settings.xml");
        var cfg=new AppSettings{ManageVpn=true};
        var plan=Workflows.Default(cfg);
        var app=new RegisteredApp{Name="Hidden editor",Target=Application.ExecutablePath};
        foreach(var tab in plan.ServiceTabs)tab.Visible=false;
        ProfileFiles.Setup(path,Path.Combine(folder,"workflows.xml"),cfg,plan);
        using(var window=new StopFixture(path)){
            ((Workflows)typeof(MainForm).GetField("workflows",Hidden).GetValue(window)).Applications.Add(app);
            await window.StopAllManaged();
            Check(window.Calls==6 && window.Disconnects==1 && window.Prompt=="","successful Stop All disconnects once");
            window.Failures=new[]{"comfy"};
            await window.StopAllManaged();
            Check(window.Prompt.Contains("ComfyUI") && window.Prompt.Contains("refused") && window.Disconnects==1,"hidden service refusal keeps VPN connected");
            window.Failures=new[]{app.Id,"ollama"};window.Approve=true;
            await window.StopAllManaged();
            Check(window.Prompt.Contains("Hidden editor") && window.Prompt.Contains("Ollama") && window.Disconnects==2 && window.Calls==18,"all failures shown before explicit disconnect");
            window.Failures=new string[0];window.Success=false;
            await window.StopAllManaged();
            Check(window.Report.Contains("could not be confirmed"),"VPN command failure reported");
            window.LocateVpn=()=>null;window.Failures=new[]{"tavern"};
            await window.StopAllManaged();
            Check(window.Report.Contains("SillyTavern") && window.Report.Contains("unavailable") && window.Disconnects==3,"missing CLI preserves failure report");
        }
    }

    static void SettingsIsolation(){
        string folder=Directory.CreateDirectory(Path.Combine(dir,"settings-isolation")).FullName;
        string path=Path.Combine(folder,"settings.xml");
        var initial=new AppSettings{StopOnExit=false,MinimizeToTray=false};
        ProfileFiles.Setup(path,Path.Combine(folder,"workflows.xml"),initial,Workflows.Default(initial));
        using(var window=new MainForm(path)){
            Func<AppSettings> active=()=>(AppSettings)typeof(MainForm).GetField("settings",Hidden).GetValue(window);
            ((CheckBox)window.Controls.Find("Stop managed servers on exit",true).Single()).Checked=true;
            ((CheckBox)window.Controls.Find("Minimize to system tray",true).Single()).Checked=true;
            using(var setup=new Setup(active(),false))
                Check(!setup.Result.StopOnExit && !setup.Result.MinimizeToTray,"setup ignores pending settings");
            Check(!active().StopOnExit && !active().MinimizeToTray && !AppSettings.ReadFile(path).StopOnExit,"unsaved edits isolated");
            bool failed=false;
            using(File.Open(Path.Combine(folder,"profile.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None)){
                try{window.SaveSettings();}catch(IOException){failed=true;}
            }
            var saved=AppSettings.ReadFile(path);
            Check(failed && !active().StopOnExit && !active().MinimizeToTray && !saved.StopOnExit && !saved.MinimizeToTray,"failed write leaves runtime and disk unchanged");
            window.SaveSettings();saved=AppSettings.ReadFile(path);
            Check(active().StopOnExit && active().MinimizeToTray && saved.StopOnExit && saved.MinimizeToTray,"successful save commits both decisions");
        }
    }

    static async Task Suite()
    {
        SettingsIsolation();
        await StopDecisions();
        Check(Object.ReferenceEquals(form.Icon, Branding.ApplicationIcon) &&
              Object.ReferenceEquals(((NotifyIcon)Field("tray")).Icon, form.Icon),
              "main window and notification area use the embedded application icon");
        using(var setup = new Setup((AppSettings)Field("settings"), false))
        {
            CheckNavigation(form,setup);
            Check(Object.ReferenceEquals(setup.Icon, form.Icon), "setup uses the application icon");
        }
        var appearance=(AppSettings)Field("settings");
        Check(appearance.ShowArtwork && appearance.ArtworkIntensity==35,"legacy settings receive workshop defaults");
        var artworkToggle=(CheckBox)form.Controls.Find("ShowArtwork",true)[0];
        var level=(NumericUpDown)form.Controls.Find("ArtworkIntensity",true)[0];
        var reset=(Button)form.Controls.Find("RestoreAppearance",true)[0];
        level.Value=70;artworkToggle.Checked=false;
        Check(!appearance.ShowArtwork && appearance.ArtworkIntensity==70 && !level.Enabled,"appearance editors update the model");
        typeof(MainForm).GetMethod("SaveSettings",Hidden).Invoke(form,null);
        var savedAppearance=(AppSettings)typeof(MainForm).GetMethod("LoadSettings",Hidden).Invoke(form,null);
        Check(!savedAppearance.ShowArtwork && savedAppearance.ArtworkIntensity==70,"custom appearance round trips through settings.xml");
        typeof(Button).GetMethod("OnClick",Hidden).Invoke(reset,new object[]{EventArgs.Empty});
        Check(artworkToggle.Checked && level.Value==35 && level.Enabled,"restore defaults updates both appearance editors");
        var hero=(ArcanePanel)Field("hero");
        using(var sample=new System.Drawing.Bitmap(hero.Width,hero.Height)){
            hero.SetAppearance(false,35);hero.DrawToBitmap(sample,hero.ClientRectangle);
            var plain=sample.GetPixel(hero.Width/2,hero.Height/2);
            hero.SetAppearance(true,35);hero.DrawToBitmap(sample,hero.ClientRectangle);
            Check(plain.ToArgb()==ArcaneTheme.Background.ToArgb() && plain!=sample.GetPixel(hero.Width/2,hero.Height/2),
                "artwork toggle renders the embedded scene and retains the plain theme");
        }
        Check(form.Text==MainForm.ReleaseTitle && ((AppSettings)Field("settings")).OllamaKeepAlive=="7m","existing settings loaded into release form");
        Check(Button("comfy","Start").Enabled && !Button("comfy","Stop").Enabled,"offline buttons");
        await Call("Run",new Func<Task>(()=>Call("StartGroup",false)));
        var toggles=(System.Collections.Generic.Dictionary<string,CheckBox>)Field("switches");
        Check(((Button)Field("allStart")).Text=="Start All (3)" && State("comfy")=="Offline" && Button("comfy","Start").Enabled,"default selection excludes ComfyUI");
        Check(State("ollama")=="Ready" && State("tavern")=="Ready" && form.Daemon=="Running","default Start All launches selected services and wakes daemon");
        await Call("LaunchTray");
        Check(File.ReadAllLines(Path.Combine(dir,"tray.starts")).Length==1,"real fixture tray launch and duplicate suppression");
        await Call("StartService",servers["comfy"]);
        Check(Count("comfy")==1 && State("comfy")=="Ready","manual start works for excluded service");
        await Call("StartService",servers["comfy"]);
        Check(Count("comfy")==1,"repeat start suppressed");
        await Call("StopService",servers["comfy"]);
        foreach(var toggle in toggles.Values)toggle.Checked=false;
        await Call("StartGroup",false);
        Check(!((Button)Field("allStart")).Enabled && ((Button)Field("allStart")).Text=="Start All (0)" && State("tavern")=="Ready" && Count("comfy")==1,"zero selection is inert");
        toggles["comfy"].Checked=true;
        using(var reopened=new HarnessForm(Path.Combine(dir,"settings.xml")))
        {
            var saved=(System.Collections.Generic.Dictionary<string,CheckBox>)typeof(MainForm).GetField("switches",Hidden).GetValue(reopened);
            Check(saved.Where(pair=>pair.Value.Checked).Single().Key=="comfy","new form restores persisted toggles");
        }
        var hiddenComfy=((Workflows)Field("workflows")).ServiceTabs.Single(t=>t.Id=="comfy");
        hiddenComfy.Visible=false;
        typeof(MainForm).GetMethod("RenderServiceTabs",Hidden).Invoke(form,null);
        Check(!((TabControl)Field("tabs")).TabPages.ContainsKey("comfy"),"ComfyUI page hidden before preset start");
        await Call("StartGroup",false);
        Check(Count("comfy")==2 && Count("tavern")==1 && Count("ollama")==1,"ComfyUI-only Start All");
        await Call("StopAllManaged");
        await Call("RefreshStates");
        Check(servers.Keys.Cast<string>().Where(k=>k!="talemate").All(k=>State(k)=="Offline") && State("talemate")=="NotConfigured","controller-launched servers stopped and absent optional Talemate stayed inactive");
        hiddenComfy.Visible=true;
        typeof(MainForm).GetMethod("RenderServiceTabs",Hidden).Invoke(form,null);
        foreach(var toggle in toggles.Values)toggle.Checked=true;
        File.WriteAllText(Path.Combine(dir,"delay-bind"),"");
        using(var warming=External("comfy",false))
        {
            try {
                await WaitState("comfy","Starting");
                Check(!Button("comfy","Start").Enabled && !Button("comfy","Stop").Enabled,"external pre-bind startup disables both controls");
                await Call("StartService",servers["comfy"]);
                Check(Count("comfy")==3 && State("comfy")=="Ready","no duplicate during external startup");
                await Call("StopService",servers["comfy"]);
            } finally { File.Delete(Path.Combine(dir,"delay-bind")); if(!warming.HasExited) warming.Kill(); }
        }
        using(var unrelated=External("tavern",true))
        {
            try {
                await WaitState("tavern","PortConflict");
                using(var client=new System.Net.Http.HttpClient(new System.Net.Http.HttpClientHandler{UseProxy=false})){
                    try{
                        string body=await client.GetStringAsync("http://127.0.0.1:"+Port("tavern")+"/");
                        Check(body=="fixture","unrelated listener serves successful loopback HTTP");
                    }catch(System.Net.Http.HttpRequestException ex){Console.WriteLine("Host restricted fixture HTTP transport: "+ex.GetBaseException().GetType().Name);}
                }
                await Call("StartService",servers["tavern"]);
                await Call("StopService",servers["tavern"]);
                Check(!unrelated.HasExited && !Button("tavern","Start").Enabled && !Button("tavern","Stop").Enabled,"unrelated Node listener protected");
            } finally { if(!unrelated.HasExited) unrelated.Kill(); unrelated.WaitForExit(); }
        }
        foreach(string k in new[]{"comfy","ollama","tavern"})
        using(var ext=External(k,false))
        {
            try {
                await WaitState(k,"Ready");
                await Call("StopService",servers[k]);
                Check(ext.WaitForExit(3000) && State(k)=="Offline","verified external stop: "+k);
            } finally { if(!ext.HasExited) ext.Kill(); }
        }
        using(var ext=External("comfy",false))
        {
            try {
                await WaitState("comfy","Ready");
                ext.Kill(); ext.WaitForExit();
                await WaitState("comfy","Offline");
                Check(Button("comfy","Start").Enabled,"external stop detected");
                Check(((Label)servers["comfy"].GetType().GetField("Detail").GetValue(servers["comfy"])).Text.Contains("no longer listening"),
                    "external disappearance reported without an exit code");
            } finally { if(!ext.HasExited) ext.Kill(); }
        }
        using(var ext=External("ollama",false))
        {
            try {
                await WaitState("ollama","Ready");
                File.WriteAllText(Path.Combine(dir,"ollama.exit"),"");
                await Call("StopService",servers["ollama"]);
                Check(ext.WaitForExit(3000) && State("ollama")=="Offline","exit during shutdown reconciled");
            } finally { if(!ext.HasExited) ext.Kill(); File.Delete(Path.Combine(dir,"ollama.exit")); File.Delete(Path.Combine(dir,"release")); }
        }
        var gate=new TaskCompletionSource<bool>();
        bool second=false;
        Task first=Call("Run",new Func<Task>(()=>gate.Task));
        await Call("Run",new Func<Task>(async ()=>{second=true; await Task.Yield();}));
        Check(!second && !((Button)Field("allStart")).Enabled,"overlapping operations blocked");
        gate.SetResult(true); await first;
        await Call("StartService",servers["ollama"]);
        var owned=(Process)servers["ollama"].GetType().GetField("Root").GetValue(servers["ollama"]);
        File.WriteAllText(Path.Combine(dir,"release"),"");
        Check(owned.WaitForExit(4000),"tracked fixture exits independently");
        File.Delete(Path.Combine(dir,"release"));await WaitState("ollama","Offline");
        Check(((Label)servers["ollama"].GetType().GetField("Detail").GetValue(servers["ollama"])).Text.Contains("Tracked service exited (code 0)"),
            "tracked process exit reported with verified exit code");
        await Call("StartService",servers["comfy"]);await Call("StopWithIntent",servers["comfy"],"Controller restart requested");
        Check(((Label)servers["comfy"].GetType().GetField("Detail").GetValue(servers["comfy"])).Text.Contains("Controller restart requested"),
            "requested restart intent survives target exit");
        await Call("StartGroup",false);
        typeof(MainForm).GetMethod("SaveSettings",Hidden).Invoke(form,null);
        Check(File.ReadAllText(Path.Combine(dir,"settings.xml")).Contains("<StopOnExit>true</StopOnExit>"),"saved v1 setting name retained");
        await WorkflowChecks();await SecurityChecks();
        await Features();
        await Portability();
        var config=(AppSettings)Field("settings");
        string stateFile=Path.Combine(dir,"vpn.state"), commands=Path.Combine(dir,"vpn.commands");
        Console.WriteLine(((TextBox)Field("vpnLog")).Text); Check(File.ReadAllLines(commands).SequenceEqual(new[]{"up","down","up"}),"Start All and Stop All use plain up/down once");
        Check(!config.AutoConnectTailscale && !config.DisconnectTailscaleOnExit,"older settings leave startup/exit VPN automation off");
        File.WriteAllText(stateFile,"Running");
        await Call("RefreshStates");
        Check(((Button)Field("vpnStop")).Enabled && !((Button)Field("vpnStart")).Enabled && ((Button)Field("copyRemote")).Enabled,"external VPN connection detected");
        Check(form.RemoteUrl()=="http://192.0.2.11:"+Port("tavern")+"/","remote URL uses self IPv4 and configured port");
        foreach(string state in new[]{"NeedsLogin","NeedsMachineAuth","Denied","Starting"})
        {
            File.WriteAllText(stateFile,state); await Call("RefreshStates");
            Check(!((Button)Field("copyRemote")).Enabled && !((Button)Field("vpnStart")).Enabled,"disabled stale URL and actions: "+state);
        }
        var locator=form.LocateVpn;form.LocateVpn=()=>null;
        await Call("RefreshStates");
        Check(((Label)Field("vpnDetail")).Text.Contains("missing"),"missing CLI explained");
        form.LocateVpn=locator;
        File.WriteAllText(stateFile,"Stopped");
        config.AutoConnectTailscale=true;
        await Call("StartGroup",true);
        Check(File.ReadAllText(stateFile)=="Running","auto-connect on launch selection");
        config.DisconnectTailscaleOnExit=true;
        form.Close();
    }
    [STAThread] static int Main(string[] args)
    {
        dir=args[0];
        var ports=new System.Collections.Generic.List<int>();
        while(ports.Count<3)
        {
            var l=new TcpListener(IPAddress.Loopback,0); l.Start();
            int n=((IPEndPoint)l.LocalEndpoint).Port; l.Stop(); if(!ports.Contains(n)) ports.Add(n);
        }
        string cfg=Path.Combine(dir,"settings.xml");
        var settings=new AppSettings { TavernDirectory=dir,ComfyDirectory=dir,PythonPath=Path.Combine(dir,"python.exe"),
            TavernPort=ports[0],ComfyPort=ports[1],OllamaPort=ports[2],StopOnExit=true,OpenTavernWhenReady=false,
            OllamaKeepAlive="7m",StartupTimeoutSeconds=8,ShutdownTimeoutSeconds=3 };
        using(var f=File.Create(cfg)) new System.Xml.Serialization.XmlSerializer(typeof(AppSettings)).Serialize(f,settings);
        var legacy=new System.Xml.XmlDocument();
        legacy.Load(cfg);
        foreach(string name in new[]{"ShowArtwork","ArtworkIntensity","TavernHost","ComfyHost","TavernAppMode","ComfyAppMode","AutoConnectTailscale","DisconnectTailscaleOnExit","IncludeTavern","IncludeOllama","IncludeComfy","IncludeTailscale"})
        {
            var node=legacy.DocumentElement.SelectSingleNode(name);
            legacy.DocumentElement.RemoveChild(node);
        }
        legacy.Save(cfg);
        form=new HarnessForm(cfg);
        servers=(IDictionary)Field("services");
        int result=0;
        form.Shown+=async delegate {
            try {
                while((bool)Field("busy")) await Task.Delay(50);
                ((Timer)Field("refreshTimer")).Stop();
                CheckDynamicTabs(form);
                form.Hide(); await Suite();
            } catch(Exception ex) {
                Console.WriteLine(ex); result=1; Application.ExitThread();
            }
        };
        Application.Run(form);
        if(result==0) foreach(int p in ports) Check(form.Probe(p).Length==0,"exit shutdown verified port "+p);
        if(result==0) Check(File.ReadAllText(Path.Combine(dir,"vpn.state"))=="Stopped","disconnect on exit confirmed");
        File.WriteAllText(Path.Combine(dir,"tray.exit"),"");
        return result;
    }
}
