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

    static void Presentation(string dir){
        Directory.CreateDirectory(dir);
        string path=Path.Combine(dir,"settings.xml");
        var cfg=new AppSettings{IncludeOllama=true,IncludeTavern=false,IncludeTailscale=false,IncludeComfy=false};
        ProfileFiles.Setup(path,Path.Combine(dir,"workflows.xml"),cfg,Workflows.Default(cfg));
        using(var form=new ProbeForm(path)){
            var type=typeof(MainForm);
            type.GetField("initialized",Hidden).SetValue(form,true);
            object service=form.Service("ollama");var t=service.GetType();
            var switches=(IDictionary)type.GetField("switches",Hidden).GetValue(form);
            type.GetField("restoringSwitch",Hidden).SetValue(form,true);
            ((CheckBox)switches["ollama"]).Checked=false;
            type.GetField("restoringSwitch",Hidden).SetValue(form,false);
            ((TabControl)type.GetField("tabs",Hidden).GetValue(form)).Enabled=false;
            t.GetField("Free").SetValue(service,true);
            var refresh=type.GetMethod("ControlsForState",Hidden);refresh.Invoke(form,null);
            Check(((Button)type.GetField("allStart",Hidden).GetValue(form)).Enabled,"start uses preset membership despite stale toggle and disabled page");
            t.GetField("Free").SetValue(service,false);t.GetField("Verified").SetValue(service,true);
            refresh.Invoke(form,null);
            Check(((Button)type.GetField("allStop",Hidden).GetValue(form)).Enabled,"stop eligibility independent of page state");
            type.GetMethod("SetState",Hidden,null,new[]{t,t.GetField("Status").FieldType,typeof(string)},null).Invoke(form,new object[]{service,t.GetField("Status").GetValue(service),"verified reason"});
            ((Label)t.GetField("Detail").GetValue(service)).Text="cosmetic";
            Check(((string)t.GetField("Outcome").GetValue(service)).Contains("verified reason"),"service outcome independent of caption");
        }
    }
    static void Lifetime(string dir){
        Directory.CreateDirectory(dir);
        string path=Path.Combine(dir,"settings.xml");
        var cfg=new AppSettings{ManageOllama=false,ManageTavern=false,ManageComfy=false,ManageVpn=false};
        ProfileFiles.Setup(path,Path.Combine(dir,"workflows.xml"),cfg,Workflows.Default(cfg));
        using(var form=new ProbeForm(path)){
            var handle=form.Handle;
            var service=form.Service("ollama");
            var output=(TextBox)service.GetType().GetField("Log").GetValue(service);
            var log=typeof(MainForm).GetMethod("Log",Hidden);
            Action<string> send=line=>log.Invoke(form,new object[]{service,line});
            Pump(Task.WhenAll(Task.Run(delegate{for(int i=0;i<400;i++)send("stdout-"+i+"!");}),
                              Task.Run(delegate{for(int i=0;i<400;i++)send("stderr-"+i+"!");})));
            send("final");
            var text=output.Text;
            foreach(string prefix in new[]{"stdout-","stderr-"}){
                int pos=0;
                for(int i=0;i<400;i++){
                    pos=text.IndexOf(prefix+i+"!",pos,StringComparison.Ordinal);
                    if(pos<0)throw new Exception("Missing or reordered "+prefix+i);
                }
                Check(pos<text.LastIndexOf("final",StringComparison.Ordinal),"hidden output preserves "+prefix+" order");
            }
            Pump(Task.Run(delegate{for(int i=0;i<100;i++)send(new string('x',4096));}));
            send("ERROR terminal");
            Check(output.TextLength<=90000 && output.Text.Contains("ERROR terminal") && output.Text.Contains("[Earlier output truncated]"),"bounded output retains final error");
            form.Sample=new TaskCompletionSource<string>();
            var label=(Label)typeof(MainForm).GetField("gpuLabel",Hidden).GetValue(form);
            int updates=0;label.TextChanged+=delegate{updates++;};
            var pending=form.PollGpu();
            form.Dispose();
            Check(form.GpuToken.IsCancellationRequested,"dispose cancels pending GPU work");
            form.Sample.SetResult("30,40,50,60,70");Pump(pending);
            Check(updates==0,"late GPU completion cannot update disposed controls");
        }
        using(var form=new ProbeForm(path)){
            form.UpdateRestart=true;form.Probe=port=>new int[0];form.Show();
            var timer=(System.Windows.Forms.Timer)typeof(MainForm).GetField("refreshTimer",Hidden).GetValue(form);
            var clock=Stopwatch.StartNew();
            while(!timer.Enabled && clock.ElapsedMilliseconds<8000){Application.DoEvents();Thread.Sleep(10);}
            Check(timer.Enabled,"shutdown fixture initialized");
            form.Sample=new TaskCompletionSource<string>();
            var pending=form.PollGpu();
            form.BlockTray=new ManualResetEventSlim();
            Task monitoring=(Task)typeof(MainForm).GetMethod("Tick",Hidden).Invoke(form,null);
            var monitor=(CancellationTokenSource)typeof(MainForm).GetField("background",Hidden).GetValue(form);
            Check(monitor!=null && !monitoring.IsCompleted,"passive monitoring active during close");
            int closed=0;form.FormClosed+=delegate{closed++;};
            form.Close();form.Close();
            Check(form.GpuToken.IsCancellationRequested && monitor.IsCancellationRequested,"close cancels pending sample and monitoring");
            form.BlockTray.Set();Pump(monitoring);form.BlockTray.Dispose();
            clock.Restart();
            while(!form.IsDisposed && clock.ElapsedMilliseconds<6000){Application.DoEvents();Thread.Sleep(10);}
            Check(form.IsDisposed && closed==1,"stalled sample allows bounded single shutdown");
            form.Sample.SetException(new IOException("late probe failure"));Pump(pending);
        }
    }
    static void GpuChecks(string dir){
        Directory.CreateDirectory(dir);
        MainForm.GpuReading reading;
        Check(MainForm.TryParseGpuOutput("NVIDIA GeForce RTX 4070 Ti, 2, 2060, 12282",out reading) &&
            reading.Name=="NVIDIA GeForce RTX 4070 Ti" && reading.Utilization==2 && reading.Used==2060 && reading.Total==12282,
            "parse the reported RTX 4070 Ti nvidia-smi output");
        Check(MainForm.TryParseGpuOutput("NVIDIA GPU, 0, 0, 8192",out reading) && reading.Utilization==0,"parse zero GPU utilization");
        Check(MainForm.TryParseGpuOutput("GPU A, 12, 100, 4096\r\nGPU B, 50, 900, 8192",out reading) &&
            reading.Name=="GPU A" && reading.DeviceCount==2 && reading.Utilization==31 && reading.Used==1000 && reading.Total==12288,
            "multiple NVIDIA GPU rows aggregate utilization and VRAM");
        Check(MainForm.TryParseGpuOutput("GPU A, 100, 50, 100\r\nGPU B, 100, 25, 100\r\nGPU C, 101, 10, 100",out reading) &&
            reading.Utilization==100 && reading.DeviceCount==2,"multi-GPU utilization stays within 0-100% and rejects out-of-range device rows");
        Check(!MainForm.TryParseGpuOutput("",out reading) && !MainForm.TryParseGpuOutput("GPU, nope, 2, 10",out reading) &&
            !MainForm.TryParseGpuOutput("GPU, 2, 11, 10",out reading),"reject empty, malformed and out-of-range GPU data");
        string path=Path.Combine(dir,"nvidia-smi.exe");File.WriteAllText(path,"fixture");
        Check(Safety.FindOnPath("nvidia-smi.exe",dir)==Path.GetFullPath(path),"find nvidia-smi on PATH");
        Check(Safety.FindOnPath("nvidia-smi.exe",Path.Combine(dir,"missing"))==null,"missing nvidia-smi on PATH is handled");

        string oldOutput=Environment.GetEnvironmentVariable("GPU_FIXTURE_OUTPUT");
        string oldDelay=Environment.GetEnvironmentVariable("GPU_FIXTURE_DELAY_MS");
        try{
            string self=Assembly.GetExecutingAssembly().Location;
            string fixtureDir=Directory.CreateDirectory(Path.Combine(dir,"gpu-process")).FullName;
            string exe=Path.Combine(fixtureDir,"nvidia-smi.exe");File.Copy(self,exe);
            string dependency=Path.Combine(Path.GetDirectoryName(self),"AIControlCenter.exe");
            File.Copy(dependency,Path.Combine(fixtureDir,"AIControlCenter.exe"));
            Environment.SetEnvironmentVariable("GPU_FIXTURE_OUTPUT","NVIDIA GeForce RTX 4070 Ti, 2, 2060, 12282");
            Environment.SetEnvironmentVariable("GPU_FIXTURE_DELAY_MS",null);
            var result=MainForm.RunGpuQuery(exe,CancellationToken.None);Pump(result);
            Check(result.Result.Contains("2060, 12282"),"run hidden nvidia-smi subprocess and read output");
            Environment.SetEnvironmentVariable("GPU_FIXTURE_DELAY_MS","3000");
            bool timedOut=false;
            try{Pump(MainForm.RunGpuQuery(exe,CancellationToken.None));}catch(TimeoutException){timedOut=true;}
            Check(timedOut,"time out hung nvidia-smi subprocess");
        }finally{
            Environment.SetEnvironmentVariable("GPU_FIXTURE_OUTPUT",oldOutput);
            Environment.SetEnvironmentVariable("GPU_FIXTURE_DELAY_MS",oldDelay);
        }

        string settings=Path.Combine(dir,"settings.xml");
        var cfg=new AppSettings{ManageOllama=false,ManageTavern=false,ManageComfy=false,ManageVpn=false};
        ProfileFiles.Setup(settings,Path.Combine(dir,"workflows.xml"),cfg,Workflows.Default(cfg));
        using(var form=new ProbeForm(settings)){
            form.Sample=new TaskCompletionSource<string>();form.Sample.SetResult(null);Pump(form.PollGpu());
            var gpu=(Label)typeof(MainForm).GetField("gpuLabel",Hidden).GetValue(form);
            var vram=(Label)typeof(MainForm).GetField("vramLabel",Hidden).GetValue(form);
            Check(gpu.Text=="GPU monitoring unavailable" && vram.Text=="VRAM —","offline managed services do not prevent GPU failure reporting");
            form.Sample=new TaskCompletionSource<string>();form.Sample.SetResult("NVIDIA GeForce RTX 4070 Ti, 2, 2060, 12282");Pump(form.PollGpu());
            Check(gpu.Text=="GPU  2%" && vram.Text.Contains("2.0 / 12.0 GB VRAM"),"GPU monitoring recovers and updates VRAM after a transient failure");
        }
    }
    static void StartupCheck(string dir){
        Directory.CreateDirectory(dir);
        string s=Path.Combine(dir,"settings.xml");
        File.WriteAllText(Path.Combine(dir,"server.js"),"");
        File.WriteAllText(Path.Combine(dir,"Start.bat"),"@echo called>unexpected-start.txt");
        var cfg=new AppSettings{TavernDirectory=dir,AutoStartTavern=true,StartupTimeoutSeconds=2,
            ManageOllama=false,ManageVpn=false,ManageComfy=false,OpenTavernWhenReady=false};
        ProfileFiles.Setup(s,Path.Combine(dir,"workflows.xml"),cfg,Workflows.Default(cfg));
        File.Delete(s);bool reviewed,restored;
        Check(Program.StartupGate(s,false,m=>true,out reviewed,out restored) && reviewed,"startup gate reviews missing settings");
        using(var form=new ProbeForm(s)){
            form.RecoveryReviewed=reviewed || restored;form.Probe=port=>new int[0];
            form.Show();
            var timer=(System.Windows.Forms.Timer)typeof(MainForm).GetField("refreshTimer",Hidden).GetValue(form);
            var limit=Stopwatch.StartNew();
            while(!timer.Enabled && limit.ElapsedMilliseconds<10000){Application.DoEvents();Thread.Sleep(10);}
            Check(timer.Enabled && !File.Exists(Path.Combine(dir,"unexpected-start.txt")),"recovered form completes startup without launching enabled fixture");
            form.Close();
        }
    }
    class HttpFixture:System.Net.Http.HttpMessageHandler {
        internal int Code;
        protected override Task<System.Net.Http.HttpResponseMessage> SendAsync(System.Net.Http.HttpRequestMessage request,CancellationToken token){
            if(Code==0)throw new TaskCanceledException();
            if(Code==-1)throw new System.Net.Http.HttpRequestException("sensitive fixture text",new System.Net.Sockets.SocketException(10061));
            return Task.FromResult(new System.Net.Http.HttpResponseMessage((System.Net.HttpStatusCode)Code));
        }
    }
    static void HttpChecks(string settings){
        using(var form=new MainForm(settings)){
            var field=typeof(MainForm).GetField("health",Hidden);((System.Net.Http.HttpClient)field.GetValue(form)).Dispose();
            var handler=new HttpFixture();field.SetValue(form,new System.Net.Http.HttpClient(handler));
            var probe=typeof(MainForm).GetMethod("ProbeHttp",Hidden);
            Func<string,int,string> reason=(key,code)=>{
                handler.Code=code;var task=(Task)probe.Invoke(form,new object[]{key,"http://127.0.0.1/?private-fixture",CancellationToken.None});
                Pump(task);var evidence=task.GetType().GetProperty("Result").GetValue(task,null);
                return (string)evidence.GetType().GetProperty("Detail",Hidden).GetValue(evidence,null);
            };
            foreach(int code in new[]{200,302,401,403})Check(reason("tavern",code)=="Endpoint responded.","Tavern accepts HTTP "+code);
            Check(reason("comfy",401)=="HTTP 401." && reason("ollama",503)=="HTTP 503.","numeric rejection preserves service-specific criteria");
            Check(reason("custom",0)=="HTTP probe timed out." && reason("custom",-1)=="Connection refused.","safe timeout and refusal reasons omit raw URL and exception");
        }
    }
    class ProbeForm:MainForm {
        internal TaskCompletionSource<string> Sample;
        internal CancellationToken GpuToken {get;private set;}
        internal ManualResetEventSlim BlockTray;
        internal override string ReadTray(string path){
            if(BlockTray!=null)BlockTray.Wait(8000);
            return "Closed";
        }
        internal override Task<string> GpuSample(CancellationToken token){
            GpuToken=token;return Sample==null?Task.FromResult<string>(null):Sample.Task;
        }
        internal Func<int,int[]> Probe;
        internal int HttpCalls;
        internal TaskCompletionSource<bool> Delayed;
        internal bool Responsive=true;internal int LastSuccess=int.MaxValue;
        internal ProbeForm(string s):base(s){}
        protected override int[] ListenerIds(int port){return Probe(port);}
        protected override Task<bool> Ready(string key,string url,System.Threading.CancellationToken token){HttpCalls++;if(Delayed!=null){token.Register(()=>Delayed.TrySetCanceled());return Delayed.Task;}return Task.FromResult(Responsive && HttpCalls<=LastSuccess);}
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
    [DllImport("advapi32.dll",SetLastError=true)]
    static extern bool GetKernelObjectSecurity(IntPtr handle,int kind,byte[] descriptor,int length,out int required);
    static void DenyInspection(Process owned,string mask="0x1010"){
        // On elevated runners the Framework can enable SeDebugPrivilege, bypassing
        // the fixture's deny rules. Run these checks with ordinary process access.
        if(new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator))
            Process.LeaveDebugMode();
        var sid=WindowsIdentity.GetCurrent().User;
        int size;
        GetKernelObjectSecurity(owned.Handle,4,null,0,out size);
        var original=new byte[size];
        if(!GetKernelObjectSecurity(owned.Handle,4,original,size,out size))throw new Win32Exception(Marshal.GetLastWin32Error());
        var dacl=new RawSecurityDescriptor(original,0);
        dacl.DiscretionaryAcl.InsertAce(0,new CommonAce(AceFlags.None,AceQualifier.AccessDenied,Convert.ToInt32(mask,16),sid,false,null));
        var bytes=new byte[dacl.BinaryLength];dacl.GetBinaryForm(bytes,0);
        if(!SetKernelObjectSecurity(owned.Handle,4,bytes))throw new Win32Exception(Marshal.GetLastWin32Error());
    }
    static void PresetChecks(ProbeForm form,string dir,AppSettings cfg,Process external){
        var model=(Workflows)typeof(MainForm).GetField("workflows",Hidden).GetValue(form);
        var preset=model.Active;
        Func<string,RegisteredApp> marker=name=>{
            var file=Path.Combine(dir,name+".cmd");File.WriteAllText(file,"@echo started>"+name+".marker");
            var app=new RegisteredApp{Name=name,Target=file,Directory=dir,Mode=MonitorMode.LaunchOnly};
            model.Applications.Add(app);return app;
        };
        var first=marker("first");var later=marker("later");var independent=marker("independent");
        preset.Members=new System.Collections.Generic.List<string>{first.Id,later.Id,"comfy",independent.Id};
        preset.Dependencies.Add(new StartupDependency{Prerequisite="comfy",Dependent=first.Id});
        preset.Dependencies.Add(new StartupDependency{Prerequisite="comfy",Dependent=later.Id});
        model.Validate();Check(preset.Ordered(model).SequenceEqual(new[]{"comfy",first.Id,later.Id,independent.Id}),"stable sequential dependency order");
        var copy=model.Copy();copy.Active.Dependencies[0].Dependent="missing";
        Reject(()=>copy.Validate(),"invalid copied rule rejected independently");
        copy=model.Copy();copy.Active.Dependencies.Add(copy.Active.Dependencies[0].Copy());Reject(()=>copy.Validate(),"duplicate rule rejected");
        copy=model.Copy();copy.Active.Dependencies.Add(new StartupDependency{Prerequisite=first.Id,Dependent="comfy"});Reject(()=>copy.Validate(),"launch-only prerequisite rejected");
        copy=model.Copy();copy.Active.Members.Add("ollama");copy.Active.Dependencies.Add(new StartupDependency{Prerequisite="ollama",Dependent="comfy"});
        Check(copy.Active.Ordered(copy).ToList().IndexOf("ollama")<copy.Active.Ordered(copy).ToList().IndexOf("comfy"),"multi-level chain sorted");
        copy.Active.Dependencies.Add(new StartupDependency{Prerequisite="comfy",Dependent="ollama"});Reject(()=>copy.Validate(),"circular dependencies rejected");
        string path=Path.Combine(dir,"plan.xml");copy=model.Copy();copy.Revision=null;copy.Save(path);
        Check(Workflows.ReadFile(path).Active.Dependencies.Count==2,"dependency persistence");
        var good=ProfileFiles.Revision(path);File.WriteAllText(path,File.ReadAllText(path).Replace("<Prerequisite>comfy","<Prerequisite>missing"));
        Reject(()=>Workflows.ReadFile(path),"invalid on-disk dependency graph rejected");
        Check(ProfileFiles.Revision(path+".bak")==good,"validated workflow backup remains available");
        var start=typeof(MainForm).GetMethod("RunPreset",Hidden);
        Action execute=()=>Pump((Task)start.Invoke(form,null));
        var summary=(Label)typeof(MainForm).GetField("presetProgress",Hidden).GetValue(form);
        int reads=form.HttpCalls;
        execute();foreach(var name in new[]{"first","later","independent"})WaitFile(Path.Combine(dir,name+".marker"));
        Check(!external.HasExited && form.HttpCalls==reads+3 && !summary.Text.Contains("failed"),"one external prerequisite visit and fresh checks for both dependents");
        string recovery=Directory.CreateDirectory(Path.Combine(dir,"dependencies-recovery")).FullName;
        string recoverySettings=Path.Combine(recovery,"settings.xml"),recoveryPlan=Path.Combine(recovery,"workflows.xml");
        File.Copy(Path.Combine(dir,"settings.xml"),recoverySettings);File.Copy(path,recoveryPlan);File.Copy(path+".bak",recoveryPlan+".bak");
        bool reviewed;Check(!ProfileFiles.Review(recoverySettings,m=>false,out reviewed),"invalid graph cannot silently resume startup");
        ProfileFiles.Review(recoverySettings,m=>true,out reviewed);
        Check(reviewed && Workflows.ReadFile(recoveryPlan).Active.Dependencies.Count==2 && File.Exists(recoveryPlan+".damaged"),
            "recovery restores validated dependencies and preserves damaged graph");
        var miss=marker("fresh");preset.Members=new System.Collections.Generic.List<string>{"comfy",miss.Id};
        preset.Dependencies.Clear();preset.Dependencies.Add(new StartupDependency{Prerequisite="comfy",Dependent=miss.Id});
        cfg.StartupTimeoutSeconds=2;
        ((AppSettings)typeof(MainForm).GetField("settings",Hidden).GetValue(form)).StartupTimeoutSeconds=2;
        form.LastSuccess=form.HttpCalls+1;execute();
        Check(!File.Exists(Path.Combine(dir,"fresh.marker")) && summary.Text.Contains("skipped") && !external.HasExited,
            "fresh failed readiness blocks launch despite previously displayed Ready");
        form.LastSuccess=int.MaxValue;
        var skipped=marker("skipped");var survivor=marker("survivor");
        preset.Members=new System.Collections.Generic.List<string>{skipped.Id,"ollama",survivor.Id};
        preset.Dependencies.Clear();preset.Dependencies.Add(new StartupDependency{Prerequisite="ollama",Dependent=skipped.Id});
        execute();WaitFile(Path.Combine(dir,"survivor.marker"));
        Check(!File.Exists(Path.Combine(dir,"skipped.marker")) && summary.Text.Contains("skipped"),"failed prerequisite skips only the affected branch");
        var slow=marker("slow");slow.Delay=5;var cancelled=marker("cancelled");
        preset.Members=new System.Collections.Generic.List<string>{slow.Id,cancelled.Id};preset.Dependencies.Clear();
        var task=(Task)start.Invoke(form,null);
        WaitFile(Path.Combine(dir,"slow.marker"));var source=(CancellationTokenSource)typeof(MainForm).GetField("presetCancel",Hidden).GetValue(form);
        source.Cancel();Pump(task);
        Check(!File.Exists(Path.Combine(dir,"cancelled.marker")) && summary.Text.Contains("Cancelled") && !external.HasExited,"cancel during preset delay retains started work and prevents later launch");
        preset.Members.Clear();model.Applications.Clear();
    }
    static int FreePort(){
        var socket=new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback,0);
        socket.Start();try{return ((System.Net.IPEndPoint)socket.LocalEndpoint).Port;}finally{socket.Stop();}
    }
    static void OllamaPendingChecks(string dir){
        string exe=Path.Combine(dir,"ollama.exe");
        File.Copy(Assembly.GetExecutingAssembly().Location,exe);
        File.Copy(typeof(MainForm).Assembly.Location,Path.Combine(dir,"AIControlCenter.exe"));
        bool uncertain;
        foreach(string command in new[]{"list","serve"}){
            var fixture=Launch(exe,command,dir);
            try{
                WaitFile(Path.Combine(dir,command+".entered"));
                DenyInspection(fixture,"0x0010");
                int found=Identity.FindPending("ollama",dir,exe,11434,out uncertain);
                Check(!uncertain && found==(command=="serve"?fixture.Id:0) && !fixture.HasExited,"restricted Ollama fixture distinguishes "+command);
                if(command=="serve"){
                    DenyInspection(fixture);
                    Check(Identity.FindPending("ollama",dir,exe,11434,out uncertain)==0 && uncertain && !fixture.HasExited,"uninspectable Ollama candidate remains protected");
                }
            }finally{Cleanup(fixture);}
        }
    }
    static void StartupGateChecks(string path,string dir,Process background){
        string marker=Path.Combine(dir,"tavern.launches");
        File.WriteAllText(Path.Combine(dir,"Start.bat"),"@echo started>>tavern.launches");
        using(var form=new ProbeForm(path)){
            form.Probe=port=>new int[0];
            var svc=form.Service("tavern");
            var refresh=typeof(MainForm).GetMethod("RefreshCore",Hidden);
            Pump((Task)refresh.Invoke(form,new object[]{CancellationToken.None}));
            Check(svc.GetType().GetField("Status").GetValue(svc).ToString()=="Offline" &&
                ((Button)svc.GetType().GetField("Start").GetValue(svc)).Enabled,"offline Tavern enables individual Start alongside unrelated runtime");
            Pump((Task)typeof(MainForm).GetMethod("StartService",Hidden).Invoke(form,new[]{svc}));
            Check(File.ReadAllLines(marker).Length==1 && !background.HasExited,"individual startup reaches launcher while unrelated process survives");
            var model=(Workflows)typeof(MainForm).GetField("workflows",Hidden).GetValue(form);
            var dependent=new RegisteredApp{Name="marker",Target=Path.Combine(dir,"Start.bat"),Directory=dir,Mode=MonitorMode.LaunchOnly};
            model.Applications.Add(dependent);model.Active.Members=new System.Collections.Generic.List<string>{"tavern",dependent.Id};
            model.Active.Dependencies.Add(new StartupDependency{Prerequisite="tavern",Dependent=dependent.Id});
            Pump((Task)typeof(MainForm).GetMethod("RunPreset",Hidden).Invoke(form,null));
            Check(File.ReadAllLines(marker).Length==2 && !background.HasExited,"dependency preset launches offline prerequisite once and skips dependent when fixture exits");
        }
    }
    static void TavernObservationChecks(string dir,string node,string settingsPath,int port){
        string pendingDir=Directory.CreateDirectory(Path.Combine(dir,"pending")).FullName;
        File.WriteAllText(Path.Combine(pendingDir,"server.js"),"require('fs').writeFileSync('entered','');setInterval(()=>{},1000)");
        var candidate=Launch(node,"server.js",pendingDir);
        try{
            WaitFile(Path.Combine(pendingDir,"entered"));bool uncertain;
            Check(Identity.FindPending("tavern",pendingDir,"",port,out uncertain)==candidate.Id,"genuine pre-bind Tavern blocks duplicate launch");
            Check(Identity.FindPending("tavern",dir,"",port,out uncertain)==0 && uncertain,"same executable and ambiguous relative server.js remain protected");
            DenyInspection(candidate);
            Check(Identity.FindPending("tavern",pendingDir,"",port,out uncertain)==0 && uncertain && !candidate.HasExited,"pending Tavern with denied inspection remains protected");
        }finally{Cleanup(candidate);}
        string foreign=Path.Combine(dir,"foreign.js");
        File.WriteAllText(foreign,"require('http').createServer((q,r)=>r.end('fixture')).listen("+port+",'127.0.0.1',()=>require('fs').writeFileSync('foreign.bound',''))");
        var listener=Launch(node,"foreign.js",dir);
        try{
            WaitFile(Path.Combine(dir,"foreign.bound"));
            try{using(var client=new System.Net.WebClient()){client.Proxy=null;Check(client.DownloadString("http://127.0.0.1:"+port+"/")=="fixture","unrelated Node listener serves real HTTP");}}
            catch(System.Net.WebException ex){Console.WriteLine("Fixture HTTP transport unavailable: "+ex.Status);}
            using(var form=new ProbeForm(settingsPath)){
                form.Probe=observed=>observed==port?new[]{listener.Id}:new int[0];
                var svc=form.Service("tavern");
                Pump((Task)typeof(MainForm).GetMethod("RefreshCore",Hidden).Invoke(form,new object[]{CancellationToken.None}));
                Check(svc.GetType().GetField("Status").GetValue(svc).ToString()=="PortConflict" &&
                    !((Button)svc.GetType().GetField("Start").GetValue(svc)).Enabled && form.HttpCalls==0,"unrelated HTTP listener blocks launch before readiness is probed");
                Pump(form.Stop("tavern"));Check(!listener.HasExited,"unrelated HTTP listener survives action-time Stop verification");
            }
        }finally{Cleanup(listener);}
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
        OllamaPendingChecks(other);
        bool uncertain;
        Check(Identity.FindPending("tavern",dir,"",cfg.TavernPort,out uncertain)==0 && !uncertain,"offline Tavern has no candidate");
        File.WriteAllText(Path.Combine(dir,"background.js"),"require('fs').writeFileSync('background.node','1');setInterval(()=>{},1000)");
        File.WriteAllText(Path.Combine(dir,"background.py"),"import time;open('background.python','w').close();time.sleep(120)");
        string alternateNode=Path.Combine(other,"node.exe");
        File.Copy(node,alternateNode);
        File.Copy(Path.Combine(dir,"background.js"),Path.Combine(other,"server.js"));
        var otherRuntime=Launch(alternateNode,"server.js",other);
        try{
            WaitFile(Path.Combine(other,"background.node"));
            Check(Identity.FindPending("tavern",dir,"",cfg.TavernPort,out uncertain)==0 && !uncertain &&
                !otherRuntime.HasExited,"different Node image with relative server.js cannot block offline Tavern");
            DenyInspection(otherRuntime,"0x0010");
            StartupGateChecks(s,dir,otherRuntime);
        }finally{Cleanup(otherRuntime);}
        var backgroundNode=Launch(node,"background.js",dir);
        var backgroundPython=Launch(python,"background.py",dir);
        try{
            WaitFile(Path.Combine(dir,"background.node"));WaitFile(Path.Combine(dir,"background.python"));
            Check(Identity.FindPending("tavern",dir,"",cfg.TavernPort,out uncertain)==0 && !uncertain,"unrelated Node entry point excluded");
            DenyInspection(backgroundNode,"0x0010");
            DenyInspection(backgroundPython,"0x0010");
            Check(Identity.FindPending("tavern",dir,"",cfg.TavernPort,out uncertain)==0 && !uncertain,"unrelated Node denied VM read does not block Tavern");
            Check(Identity.FindPending("comfy",dir,python,cfg.ComfyPort,out uncertain)==0 && !uncertain,"unrelated Python denied VM read does not block ComfyUI");
            DenyInspection(backgroundNode);
            Check(Identity.FindPending("tavern",dir,"",cfg.TavernPort,out uncertain)==0 && uncertain,"fully opaque same-name Node cannot authorize duplicate startup");
            Check(!backgroundNode.HasExited && !backgroundPython.HasExited,"unrelated restricted fixture processes survive the scan");
        }finally{Cleanup(backgroundNode);Cleanup(backgroundPython);}
        TavernObservationChecks(dir,node,s,cfg.TavernPort);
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
                var refresh=typeof(MainForm).GetMethod("RefreshCore",Hidden);
                var state=form.Service("comfy");var status=state.GetType().GetField("Status");
                form.Probe=port=>port==cfg.TavernPort?new[]{n.Id}:port==cfg.ComfyPort?new[]{p.Id}:new int[0];
                Action sample=()=>Pump((Task)refresh.Invoke(form,new object[]{CancellationToken.None}));
                sample();
                var tavern=form.Service("tavern");
                Check(tavern.GetType().GetField("Status").GetValue(tavern).ToString()=="Ready" &&
                    !((Button)tavern.GetType().GetField("Start").GetValue(tavern)).Enabled && !n.HasExited,"external Tavern is Ready and blocks duplicate launch");
                form.Probe=port=>port==cfg.ComfyPort?new[]{p.Id}:new int[0];
                form.Responsive=false;sample();Check(status.GetValue(state).ToString()=="Ready","one miss retains Ready (observed "+status.GetValue(state)+")");
                sample();Check(status.GetValue(state).ToString()=="Unresponsive" && ((Button)state.GetType().GetField("Stop").GetValue(state)).Enabled,"verified unresponsive service can be stopped");
                form.Responsive=true;sample();Check(status.GetValue(state).ToString()=="Ready","readiness recovers on one success");
                form.Delayed=new TaskCompletionSource<bool>();var cancel=new CancellationTokenSource();
                int calls=form.HttpCalls;var pending=(Task)refresh.Invoke(form,new object[]{cancel.Token});
                var wait=Stopwatch.StartNew();while(form.HttpCalls==calls && wait.ElapsedMilliseconds<5000){Application.DoEvents();Thread.Sleep(5);}
                cancel.Cancel();try{Pump(pending);}catch(OperationCanceledException){}
                Check(pending.IsCanceled && status.GetValue(state).ToString()=="Ready","cancelled background result cannot overwrite health");
                form.Delayed=null;cancel.Dispose();
                var active=Process.GetCurrentProcess();
                var cpu=active.TotalProcessorTime;long memory=active.PrivateMemorySize64;
                var duration=Stopwatch.StartNew();int beforeCalls=form.HttpCalls;
                for(int i=0;i<20;i++)sample();
                active.Refresh();Console.WriteLine("MEASURE 20 serial fixture passes: "+duration.ElapsedMilliseconds+" ms elapsed, "+
                    (active.TotalProcessorTime-cpu).TotalMilliseconds+" ms process CPU, "+(active.PrivateMemorySize64-memory)+" private byte delta, "+(form.HttpCalls-beforeCalls)+" HTTP stand-ins.");
                active.Dispose();
                PresetChecks(form,dir,cfg,p);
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
                    Check(Identity.FindPending("comfy",dir,python,deniedPort,out uncertain)==denied.Id && Identity.Matches(denied,"comfy",dir,python),"genuine pre-bind ComfyUI fixture is verifiable before permission denial");
                    DenyInspection(denied);
                    Check(!File.Exists(Path.Combine(dir,"python.ready")) && Identity.FindPending("comfy",dir,python,deniedPort,out uncertain)==0 && uncertain &&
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
        if(args.Length>0 && args[0].StartsWith("--query-gpu=",StringComparison.Ordinal)){
            int delay; if(Int32.TryParse(Environment.GetEnvironmentVariable("GPU_FIXTURE_DELAY_MS"),out delay))Thread.Sleep(delay);
            Console.Write(Environment.GetEnvironmentVariable("GPU_FIXTURE_OUTPUT")??"");return 0;
        }
        if(args.Length==1 && (args[0]=="serve" || args[0]=="list")){File.WriteAllText(args[0]+".entered","");Thread.Sleep(120000);return 0;}
        try{Config(Directory.CreateDirectory(Path.Combine(args[0],"config")).FullName);
            Presentation(Path.Combine(args[0],"presentation"));
            Lifetime(Path.Combine(args[0],"lifetime"));
            GpuChecks(Path.Combine(args[0],"gpu"));
            StartupCheck(Path.Combine(args[0],"startup"));HttpChecks(Path.Combine(args[0],"startup","settings.xml"));
            IdentityChecks(Path.Combine(args[0],"process"),args[1]);
            Console.WriteLine(passed+" reliability checks passed.");return 0;
        }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
    }
}
