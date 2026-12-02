using System;
using System.Collections;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using AIControlCenter;

class ReliabilityChecks
{
    static readonly BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
    static int passed;
    static void Check(bool ok,string name){
        if(!ok)throw new Exception(name);
        Console.WriteLine("PASS "+name);passed++;
    }
    static void Reject(Action action,string name){
        try{action();}catch(IOException){Check(true,name);return;}catch(InvalidDataException){Check(true,name);return;}
        throw new Exception(name+" accepted");
    }
    static void Pump(Task task){
        while(!task.IsCompleted){Application.DoEvents();Thread.Sleep(10);}
        task.GetAwaiter().GetResult();
    }
    static void Config(string dir){
        string s=Path.Combine(dir,"settings.xml"),w=Path.Combine(dir,"workflows.xml");
        bool reviewed;
        Check(ProfileFiles.Review(s,m=>false,out reviewed) && !reviewed,"genuine new profile");
        var cfg=new AppSettings{TavernPort=8099,AutoStartTavern=true,UpdateMode=UpdatePreference.Notify,
            SelectedTheme=Guid.NewGuid().ToString("N"),ArtworkIntensity=58};
        var plan=Workflows.Default(cfg);
        var app=new RegisteredApp{Name="Fixture App",Target=Path.Combine(dir,"fixture.exe")};
        plan.Applications.Add(app);plan.Active.Members.Insert(0,app.Id);
        plan.Presets.Add(new StartupPreset{Name="Later"});plan.DefaultId=plan.Presets[1].Id;
        ProfileFiles.Setup(s,w,cfg,plan);
        string original=ProfileFiles.Revision(s),order=String.Join(",",plan.Active.Members);
        var stale=AppSettings.ReadFile(s);
        cfg.TavernPort=8100;cfg.Revision=ProfileFiles.Save(s,cfg,cfg.Revision,false);
        Reject(()=>ProfileFiles.Save(s,stale,stale.Revision,false),"stale settings refused");
        Check(ProfileFiles.Revision(s+".bak")==original,"validated previous settings retained");
        var competingA=AppSettings.ReadFile(s);var competingB=AppSettings.ReadFile(s);
        competingA.ComfyPort=8111;competingB.ComfyPort=8112;
        // Separate fixture isolates the concurrency test from recovery generation assertions.
        string concurrent=Path.Combine(dir,"competing.xml");
        competingA.Revision=ProfileFiles.Save(concurrent,competingA,null,false);
        competingB.Revision=competingA.Revision;
        competingA.ComfyPort=8113;
        var start=new ManualResetEventSlim();int commits=0;
        Action<AppSettings> save=value=>{start.Wait();try{ProfileFiles.Save(concurrent,value,value.Revision,false);
            Interlocked.Increment(ref commits);}catch(IOException){}};
        var first=Task.Run(()=>save(competingA));var second=Task.Run(()=>save(competingB));
        start.Set();Task.WaitAll(first,second);start.Dispose();
        Check(commits==1 && AppSettings.ReadFile(concurrent).ComfyPort!=8111,"simultaneous changed snapshots commit once");
        var invalid=cfg.Copy();invalid.TavernArgs=new string('x',270000);
        Reject(()=>ProfileFiles.Save(s,invalid,invalid.Revision,false),"oversized settings refused");
        invalid=cfg.Copy();invalid.ShutdownTimeoutSeconds=0;
        Reject(()=>ProfileFiles.Save(s,invalid,invalid.Revision,false),"invalid settings timeout refused");
        Check(ProfileFiles.Revision(s)==cfg.Revision && ProfileFiles.Revision(s+".bak")==original,"invalid saves preserve primary and backup bytes");
        var bad=plan.Copy();bad.Active.Members.Add("missing");
        Reject(()=>ProfileFiles.Save(w,bad,bad.Revision,true),"invalid temporary workflows rejected by loader");
        var stalePlan=plan.Copy();plan.Active.Name="Renamed";plan.Save(w);
        Reject(()=>stalePlan.Save(w),"stale workflows refused");
        string workflowHash=ProfileFiles.Revision(w);
        Directory.CreateDirectory(Path.Combine(dir,"themes"));
        string art=Path.Combine(dir,"themes",cfg.SelectedTheme+".acctheme");
        File.WriteAllText(art,"test damaged artwork archive");
        File.WriteAllText(s,"<damaged");
        Check(!ProfileFiles.Review(s,m=>false,out reviewed) && File.ReadAllText(s)=="<damaged","cancel leaves damaged primary in place");
        Check(ProfileFiles.Review(s,m=>true,out reviewed) && reviewed,"corrupted settings restored after review");
        var restored=AppSettings.ReadFile(s);
        Check(restored.TavernPort==8099 && restored.UpdateMode==UpdatePreference.Notify && restored.AutoStartTavern &&
            restored.ArtworkIntensity==58 && restored.SelectedTheme==cfg.SelectedTheme &&
            File.ReadAllText(art)=="test damaged artwork archive","settings recovery retains service, updater, appearance and artwork");
        Check(ProfileFiles.Revision(w)==workflowHash && File.ReadAllText(s+".damaged")=="<damaged","independent recovery retains workflows and damaged evidence");
        using(var form=new MainForm(s)){
            var settings=(AppSettings)typeof(MainForm).GetField("settings",Hidden).GetValue(form);
            Check(settings.SelectedTheme==cfg.SelectedTheme && ArcaneTheme.Current.Id=="Arcane Workshop","temporary theme fallback preserves preference");
        }
        File.Delete(w);ProfileFiles.Review(s,m=>true,out reviewed);
        var recovered=Workflows.ReadFile(w);
        Check(recovered.ActiveId==plan.ActiveId && recovered.DefaultId==plan.DefaultId &&
            recovered.Applications.Single().Id==app.Id && String.Join(",",recovered.Active.Members)==order,"missing workflows restore custom app, IDs and member order");
        string good=ProfileFiles.Revision(s+".bak");
        for(int n=0;n<3;n++){File.WriteAllText(s,"<broken"+n);ProfileFiles.Review(s,m=>true,out reviewed);}
        Check(ProfileFiles.Revision(s+".bak")==good && File.ReadAllText(s+".damaged")=="<broken2" &&
            Directory.GetFiles(dir,"settings.xml.damaged*").Length==1,"repeated failures preserve good backup and bound damaged copies");
        File.WriteAllText(w+".bak","<!DOCTYPE Workflows><Workflows/>");File.Delete(w);
        Check(!ProfileFiles.Review(s,m=>{Check(m.Contains("no usable primary"),"invalid backup rejected");return false;},out reviewed) && !File.Exists(w),"missing workflow reset requires review");
        File.WriteAllText(w,"<broken");
        ProfileFiles.Review(s,m=>true,out reviewed);
        Check(Workflows.ReadFile(w).Applications.Count==0 && File.ReadAllText(w+".damaged")=="<broken","explicit component reset preserves damaged original");
        Check(File.ReadAllText(w+".bak.damaged").Contains("DOCTYPE") &&
            Workflows.ReadFile(w+".bak").ActiveId==Workflows.ReadFile(w).ActiveId,
            "invalid backup quarantined and replacement backup validated");
        string beforeSetup=ProfileFiles.Revision(s);
        File.WriteAllText(s+".tmp","<incomplete");File.WriteAllText(w+".setup","<incomplete");
        Check(ProfileFiles.Review(s,m=>false,out reviewed) && !reviewed && ProfileFiles.Revision(s)==beforeSetup,
            "partial staging before commit intent leaves working files intact");
        File.Delete(w+".setup");
        // Simulate abrupt exit after workflows promotion but before settings replacement.
        string staged=Path.Combine(dir,"intended");Directory.CreateDirectory(staged);
        cfg=AppSettings.ReadFile(s);cfg.Revision=null;cfg.TavernPort=8177;
        plan.Revision=null;
        ProfileFiles.Setup(Path.Combine(staged,"settings.xml"),Path.Combine(staged,"workflows.xml"),cfg,plan);
        File.Copy(Path.Combine(staged,"workflows.xml"),w+".setup");
        File.Copy(Path.Combine(staged,"settings.xml"),s+".setup");
        File.Copy(w+".setup",w,true);
        Reject(()=>ProfileFiles.Save(s,cfg,ProfileFiles.Revision(s),false),"normal save blocked during interrupted setup");
        Check(!ProfileFiles.Review(s,m=>false,out reviewed) && File.Exists(s+".setup"),"cancel retains interrupted setup");
        ProfileFiles.Review(s,m=>true,out reviewed);
        Check(reviewed && AppSettings.ReadFile(s).TavernPort==8177 && Workflows.ReadFile(w).ActiveId==plan.ActiveId &&
            !File.Exists(s+".setup"),"interrupted paired save resumes consistently");
        Check(ProfileFiles.Review(s,m=>false,out reviewed) && !reviewed,"completed recovery is idempotent");
        string bothS=ProfileFiles.Revision(s),bothW=ProfileFiles.Revision(w);
        File.Copy(s,s+".setup");File.Copy(w,w+".setup");
        ProfileFiles.Review(s,m=>true,out reviewed);
        Check(ProfileFiles.Revision(s)==bothS && ProfileFiles.Revision(w)==bothW && !File.Exists(s+".setup"),
            "post-commit interruption finishes cleanup without rotating backups");
        File.Copy(s,s+".setup");File.WriteAllText(w+".setup","<incomplete");
        Reject(()=>{bool ignored;ProfileFiles.Review(s,m=>true,out ignored);},"damaged staged pair blocks startup");
        Check(ProfileFiles.Revision(s)==bothS && ProfileFiles.Revision(w)==bothW && File.Exists(s+".setup"),
            "unreadable staged pair preserves both working files and evidence");
    }

    static void StartupCheck(string dir){
        Directory.CreateDirectory(dir);
        string s=Path.Combine(dir,"settings.xml");
        File.WriteAllText(Path.Combine(dir,"server.js"),"");
        File.WriteAllText(Path.Combine(dir,"Start.bat"),"@echo called>unexpected-start.txt");
        var cfg=new AppSettings{TavernDirectory=dir,AutoStartTavern=true,StartupTimeoutSeconds=2,
            ManageOllama=false,ManageVpn=false,ManageComfy=false,OpenTavernWhenReady=false};
        ProfileFiles.Setup(s,Path.Combine(dir,"workflows.xml"),cfg,Workflows.Default(cfg));
        File.Delete(s);bool reviewed;
        ProfileFiles.Review(s,m=>true,out reviewed);
        using(var form=new ProbeForm(s)){
            form.RecoveryReviewed=reviewed;form.Probe=port=>new int[0];
            form.Show();
            var timer=(System.Windows.Forms.Timer)typeof(MainForm).GetField("refreshTimer",Hidden).GetValue(form);
            var limit=Stopwatch.StartNew();
            while(!timer.Enabled && limit.ElapsedMilliseconds<10000){Application.DoEvents();Thread.Sleep(10);}
            Check(timer.Enabled && !File.Exists(Path.Combine(dir,"unexpected-start.txt")),"recovered form completes startup without launching enabled fixture");
            form.Close();
        }
    }
    class ProbeForm:MainForm {
        internal Func<int,int[]> Probe;
        internal int HttpCalls;
        internal ProbeForm(string s):base(s){}
        protected override int[] ListenerIds(int port){return Probe(port);}
        protected override Task<bool> Ready(string key,string url){HttpCalls++;return Task.FromResult(true);}
        internal object Service(string key){return ((IDictionary)typeof(MainForm).GetField("services",Hidden).GetValue(this))[key];}
        internal Task Stop(string key){return (Task)typeof(MainForm).GetMethod("StopService",Hidden).Invoke(this,new[]{Service(key)});}
    }
    static Process Launch(string exe,string args,string dir){
        return Process.Start(new ProcessStartInfo(exe,args){WorkingDirectory=dir,UseShellExecute=false,CreateNoWindow=true});
    }
    static void WaitFile(string path){
        for(int i=0;i<500 && !File.Exists(path);i++)Thread.Sleep(20);
        if(!File.Exists(path))throw new IOException("Fixture did not register "+path);
    }
    static void Cleanup(Process p){if(!p.HasExited){p.Kill();p.WaitForExit(5000);}p.Dispose();}
    [DllImport("advapi32.dll",SetLastError=true)]
    static extern bool SetKernelObjectSecurity(IntPtr handle,int kind,byte[] descriptor);
    static void DenyInspection(Process owned){
        string sid=WindowsIdentity.GetCurrent().User.Value;
        var dacl=new RawSecurityDescriptor("D:P(D;;0x1010;;;"+sid+")(A;;GA;;;"+sid+")");
        var bytes=new byte[dacl.BinaryLength];dacl.GetBinaryForm(bytes,0);
        if(!SetKernelObjectSecurity(owned.Handle,4,bytes))throw new Win32Exception(Marshal.GetLastWin32Error());
    }
    static int FreePort(){
        var socket=new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback,0);
        socket.Start();try{return ((System.Net.IPEndPoint)socket.LocalEndpoint).Port;}finally{socket.Stop();}
    }
    static void IdentityChecks(string dir,string python){
        Directory.CreateDirectory(dir);
        string other=Directory.CreateDirectory(Path.Combine(dir,"other")).FullName;
        string node=Discovery.OnPath("node.exe");
        string js=Path.Combine(dir,"server.js"),py=Path.Combine(dir,"main.py");
        File.WriteAllText(py,"import os,time,socket,sys\nopen('entered','w').close()\nwhile os.path.exists('hold-bind') and not os.path.exists('release-bind'): time.sleep(.02)\ns=socket.socket()\ns.bind(('127.0.0.1',int(sys.argv[2])) )\ns.listen()\nopen('python.ready','w').close()\nopen(sys.argv[2]+'.bound','w').close()\nwhile not os.path.exists('move'): time.sleep(.02)\nos.chdir('other')\nopen('python.moved','w').close()\ntime.sleep(120)");
        File.WriteAllText(js,"const fs=require('fs');const net=require('net');const child=require('child_process').spawn(process.execPath,['-e','setInterval(()=>{},1000)'],{detached:true,stdio:'ignore'});child.unref();fs.writeFileSync('child.pid',String(child.pid));net.createServer().listen(Number(process.argv[3]),'127.0.0.1',()=>fs.writeFileSync('node.ready',''));setInterval(()=>{if(fs.existsSync('move')){process.chdir('other');fs.writeFileSync('node.moved','')}},50);");
        File.WriteAllText(Path.Combine(dir,"Start.bat"),"@exit /b");
        var cfg=new AppSettings{TavernDirectory=dir,ComfyDirectory=dir,PythonPath=python,
            TavernPort=FreePort(),ComfyPort=FreePort(),ManageOllama=false,ManageVpn=false,ShutdownTimeoutSeconds=2};
        var w=Workflows.Default(cfg);
        string s=Path.Combine(dir,"settings.xml");ProfileFiles.Setup(s,Path.Combine(dir,"workflows.xml"),cfg,w);
        var n=Launch(node,"server.js --port "+cfg.TavernPort,dir);
        Process p=null,child=null;
        try{
            WaitFile(Path.Combine(dir,"node.ready"));
            child=Process.GetProcessById(int.Parse(File.ReadAllText(Path.Combine(dir,"child.pid"))));
            p=Launch(python,"-B main.py --port "+cfg.ComfyPort,dir);WaitFile(Path.Combine(dir,"python.ready"));
            Check(Identity.Matches(n,"tavern",dir,"") && Identity.Matches(p,"comfy",dir,python),"external Node and Python relative entry points verified");
            Check(Identity.PendingServer("comfy",dir,python,cfg.ComfyPort)==p.Id &&
                Identity.PendingServer("comfy",dir,python,FreePort())!=p.Id && !p.HasExited,"matching interpreter with different explicit port excluded and survives");
            int alternatePort=FreePort();
            var alternate=Launch(python,"-B main.py --port "+alternatePort,dir);
            try{
                WaitFile(Path.Combine(dir,alternatePort+".bound"));
                Check(Identity.PendingServer("comfy",dir,python,cfg.ComfyPort)==p.Id &&
                    Identity.PendingServer("comfy",dir,python,alternatePort)==alternate.Id &&
                    !p.HasExited && !alternate.HasExited,"two simultaneous external servers distinguished by explicit port");
            }finally{Cleanup(alternate);}
            using(var form=new ProbeForm(s)){
                int observations=0;
                form.Probe=port=>new[]{++observations==1?n.Id:child.Id};
                Pump(form.Stop("tavern"));
                Check(observations>=2 && !n.HasExited && !child.HasExited,"listener handoff during shutdown protects both live fixtures");
                var obs=typeof(MainForm).GetNestedType("Observation",BindingFlags.NonPublic);
                var a=Activator.CreateInstance(obs);var b=Activator.CreateInstance(obs);
                obs.GetField("Pid").SetValue(a,n.Id);obs.GetField("Pid").SetValue(b,n.Id);
                obs.GetField("Birth").SetValue(a,10L);obs.GetField("Birth").SetValue(b,11L);
                var compare=typeof(MainForm).GetMethod("SameProcess",BindingFlags.Static|BindingFlags.NonPublic);
                Check(!(bool)compare.Invoke(null,new[]{a,b}) && !n.HasExited && !child.HasExited,"simulated reused PID with changed birth refused");
                File.WriteAllText(Path.Combine(dir,"move"),"");WaitFile(Path.Combine(other,"node.moved"));WaitFile(Path.Combine(other,"python.moved"));
                Check(!Identity.Matches(n,"tavern",dir,"") && !Identity.Matches(p,"comfy",dir,python),"changed working directory causes false negative for both relative scripts");
                form.Probe=port=>new[]{p.Id};Pump(form.Stop("comfy"));
                Check(!p.HasExited && !child.HasExited,"ambiguous relative listener and unrelated child remain alive");
                // Start another relative Python fixture and deny query access before it binds.
                File.Delete(Path.Combine(dir,"move"));File.Delete(Path.Combine(dir,"entered"));File.Delete(Path.Combine(dir,"python.ready"));
                File.WriteAllText(Path.Combine(dir,"hold-bind"),"");
                int deniedPort=FreePort();var denied=Launch(python,"-B main.py --port "+deniedPort,dir);
                try{
                    WaitFile(Path.Combine(dir,"entered"));
                    Check(Identity.Matches(denied,"comfy",dir,python),"pre-bind fixture is verifiable before permission denial");
                    DenyInspection(denied);
                    Check(!File.Exists(Path.Combine(dir,"python.ready")) && Identity.PendingServer("comfy",dir,python,deniedPort)!=denied.Id &&
                        !denied.HasExited,"pre-bind scan skips inspection-denied process");
                    File.WriteAllText(Path.Combine(dir,"release-bind"),"");WaitFile(Path.Combine(dir,"python.ready"));
                    var svc=form.Service("comfy");svc.GetType().GetField("Port").SetValue(svc,deniedPort);
                    form.Probe=port=>new[]{denied.Id};Pump(form.Stop("comfy"));
                    Check(!denied.HasExited && !child.HasExited,"denied bound owner and unrelated fixture survive stop");
                }finally{Cleanup(denied);}
                // A fresh absolute script identity remains verifiable after chdir.
                Cleanup(n);n=Launch(node,"\""+js+"\" --port "+cfg.TavernPort,other);
                WaitFile(Path.Combine(other,"node.ready"));
                var secondChild=Process.GetProcessById(int.Parse(File.ReadAllText(Path.Combine(other,"child.pid"))));
                try{
                    form.Probe=port=>n.HasExited?new int[0]:new[]{n.Id};Pump(form.Stop("tavern"));
                    Check(n.HasExited && !secondChild.HasExited && !child.HasExited && !p.HasExited,"verified parent stopped while detached children and unrelated process survive");
                }finally{Cleanup(secondChild);}
            }
        }finally{if(p!=null)Cleanup(p);Cleanup(n);if(child!=null)Cleanup(child);}
    }
    [STAThread] static int Main(string[] args){
        try{Config(Directory.CreateDirectory(Path.Combine(args[0],"config")).FullName);
            StartupCheck(Path.Combine(args[0],"startup"));
            IdentityChecks(Path.Combine(args[0],"process"),args[1]);
            Console.WriteLine(passed+" reliability checks passed.");return 0;
        }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
    }
}