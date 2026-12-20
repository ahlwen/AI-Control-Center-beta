using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using System.Threading;
using System.Windows.Forms;

namespace AIControlCenter
{
    public partial class MainForm
    {
        class Observation
        {
            public int Pid, PendingPid;
            public long Birth;
            public HttpEvidence Http;
            public HttpEvidence Backend;
            public bool Healthy {get{return Http.Ready && (Backend.Outcome==ProbeOutcome.Ready || Backend.Outcome==ProbeOutcome.NoResponse && Backend.Status==0);}}
            public string HealthDetail {get{return Pid==0?null:Http.Detail;}}
            public string Problem;
            public State Failure=State.Unknown;
            public bool Denied;
        }
        Button allStart, allStop;
        bool busy, initialized, exitRequested, allowClose;
        Task poll = Task.FromResult(0);
        CancellationTokenSource background;
        void CancelBackground(){if(background!=null){events.Record(Area.Controller,Decision.Cancelled,false);background.Cancel();}}
        async Task BackgroundPass(CancellationTokenSource source){
            try{await RefreshCore(source.Token);}
            catch(OperationCanceledException){if(!source.IsCancellationRequested)throw;}
            finally{if(background==source)background=null;source.Dispose();}
        }
        readonly HttpClient health = new HttpClient(new HttpClientHandler { UseProxy=false, AllowAutoRedirect=false, UseCookies=false })
            { Timeout=TimeSpan.FromSeconds(2) };

        protected virtual int[] ListenerIds(int port) { return Identity.Listeners(port); }
        protected virtual async Task<bool> Ready(string key,string url,CancellationToken token)
        {
            using(var response=await health.GetAsync(url,HttpCompletionOption.ResponseHeadersRead,token))
            {
                int code=(int)response.StatusCode;
                if(response.IsSuccessStatusCode || (key=="tavern" && (code==401 || code==403 || code/100==3)))return true;
                throw new UnexpectedStatus(code);
            }
        }

        async Task<Observation> Inspect(Service s,CancellationToken token=default(CancellationToken),bool strictPending=false)
        {
            return await Task.Run(async delegate {
                var result = new Observation();
                try
                {
                    result.Problem=settings.Problem(s.Key); if(result.Problem!=null){
                        result.Failure=result.Problem.StartsWith("Not Installed")?State.NotInstalled:State.NotConfigured;
                        return result;
                    }
                    int[] ids = ListenerIds(s.Port);
                    int[] backendIds=s.Key=="talemate"?ListenerIds(settings.TalemateBackendPort):new int[0];
                    if(s.Key=="talemate" && backendIds.Length>1)return new Observation{Failure=State.PortConflict,Problem="Multiple owners occupy the Talemate backend port."};
                    if(s.Key=="talemate" && backendIds.Length==1){
                        using(Process backend=Process.GetProcessById(backendIds[0]))
                            if(!Identity.Matches(backend,"talemate",settings.Root("talemate"),settings.ProgramPath("talemate")))
                                return new Observation{Failure=State.PortConflict,Problem="Cannot match listener PID "+backend.Id+" to the configured Talemate installation."};
                    }
                    if(ids.Length==0) {
                        string detail;
                        result.PendingPid=Identity.ScanPending(s.Key,settings.Root(s.Key),s.Executable,s.Port,out detail);
                        if(s.Key=="talemate"&&backendIds.Length==1)result.PendingPid=backendIds[0];
                        if(strictPending && result.PendingPid==0)result.Problem=detail;
                        return result;
                    }
                    if(ids.Length!=1)return new Observation{Failure=State.PortConflict,Problem="Multiple owners occupy the configured port."};
                    using(Process p=Process.GetProcessById(ids[0]))
                    {
                        long born=p.StartTime.ToUniversalTime().Ticks;
                        if(!Identity.Matches(p,s.Key,settings.Root(s.Key),s.Executable))
                            return new Observation{Failure=State.PortConflict,Problem="Cannot match listener PID "+p.Id+" to the configured service."};
                        result.Pid=p.Id;
                        result.Birth=born;
                        result.Http=await ProbeHttp(s.Key,s.Url,token);
                        if(s.Key=="talemate"){
                            // Talemate's backend port is a raw WebSocket server, not
                            // an HTTP API. A GET readiness probe is rejected as an
                            // invalid upgrade and produces a traceback in Talemate.
                            // Its single listener was already matched to this install
                            // above, so use that verified socket as backend readiness.
                            result.Backend=new HttpEvidence{Outcome=TalemateBackendListening(backendIds.Length)?ProbeOutcome.Ready:ProbeOutcome.NoResponse};
                        }
                        if(p.HasExited) return new Observation { Problem="Listener changed. Checking again." };
                    }
                }
                catch(OperationCanceledException){throw;}
                catch(Exception ex) { result.Problem=ex is UnauthorizedAccessException || (ex is System.ComponentModel.Win32Exception && ((System.ComponentModel.Win32Exception)ex).NativeErrorCode==5)?"Windows denied process inspection.":"Listener identity could not be verified.";result.Denied=result.Problem=="Windows denied process inspection."; }
                return result;
            });
        }

        sealed class UnexpectedStatus:HttpRequestException {
            internal readonly int Code;
            internal UnexpectedStatus(int code){Code=code;}
        }
        enum ProbeOutcome { NoResponse, Ready, Refused, Timeout, UnexpectedStatus, TransportFailure }
        struct HttpEvidence {
            internal ProbeOutcome Outcome;
            internal int Status;
            internal bool Ready {get{return Outcome==ProbeOutcome.Ready;}}
            internal string Detail {
                get{
                    switch(Outcome){
                        case ProbeOutcome.Ready:return "Endpoint responded.";
                        case ProbeOutcome.Timeout:return "HTTP probe timed out.";
                        case ProbeOutcome.Refused:return "Connection refused.";
                        case ProbeOutcome.UnexpectedStatus:return "HTTP "+Status+".";
                        case ProbeOutcome.TransportFailure:return "Local endpoint could not be reached.";
                        default:return "Endpoint readiness check failed.";
                    }
                }
            }
        }
        internal static bool TalemateBackendListening(int listenerCount){return listenerCount==1;}
        async Task<HttpEvidence> ProbeHttp(string key,string url,CancellationToken token){
            try{return new HttpEvidence{Outcome=await Ready(key,url,token)?ProbeOutcome.Ready:ProbeOutcome.NoResponse};}
            catch(OperationCanceledException){token.ThrowIfCancellationRequested();return new HttpEvidence{Outcome=ProbeOutcome.Timeout};}
            catch(UnexpectedStatus ex){return new HttpEvidence{Outcome=ProbeOutcome.UnexpectedStatus,Status=ex.Code};}
            catch(HttpRequestException ex){
                var socket=ex.GetBaseException() as System.Net.Sockets.SocketException;
                return new HttpEvidence{Outcome=socket!=null && socket.SocketErrorCode==System.Net.Sockets.SocketError.ConnectionRefused?
                    ProbeOutcome.Refused:ProbeOutcome.TransportFailure};
            }
        }
        static string Caption(State state){
            switch(state){
                case State.PortConflict:return "Port Conflict";
                case State.NotConfigured:return "Not Configured";
                case State.NotInstalled:return "Not Installed";
                default:return state.ToString();
            }
        }
        internal sealed class HealthHistory {
            internal int Pid;
            internal long Birth;
            internal bool WasReady;
            int misses;
            long since=-1;
            internal void Reset(){Pid=0;Birth=0;WasReady=false;misses=0;since=-1;}
            internal State Sample(int pid,long birth,bool healthy,long now,int seconds){
                if(pid!=Pid || birth!=Birth){Reset();Pid=pid;Birth=birth;}
                if(healthy){WasReady=true;misses=0;since=-1;return State.Ready;}
                if(WasReady){misses=Math.Min(2,misses+1);return misses==1?State.Ready:State.Unresponsive;}
                if(since<0)since=now;
                return now-since>=seconds*1000L?State.Error:State.Starting;
            }
        }
        readonly Stopwatch healthClock=Stopwatch.StartNew();
        void Display(Service s,Observation o)
        {
            s.Verified=o.Pid!=0 && o.Problem==null;
            s.Free=o.Pid==0 && o.PendingPid==0 && o.Problem==null;
            if(s.Verified){
                if(o.Pid!=s.LastPid || o.Birth!=s.LastBirth){s.Intent=null;s.ExitDetail=null;}
                s.LastPid=o.Pid;s.LastBirth=o.Birth;
                if(s.Root!=null && s.Root.Id!=o.Pid && s.Root.HasExited && !s.WrapperExitLogged){
                    events.Record(Subject(s.Key),Decision.LauncherExit,true);Log(s,"Last controller launcher exited; a verified service listener remains present.");s.WrapperExitLogged=true;
                }
            }else if(o.Problem==null && s.LastPid!=0){
                bool owned=s.Root!=null && s.Root.Id==s.LastPid && s.RootBirth==s.LastBirth;
                s.ExitDetail=s.Intent!=null?s.Intent+"; listener no longer present.":
                    owned && s.Root.HasExited?"Tracked service exited (code "+s.Root.ExitCode+").":
                    owned?"Tracked process no longer owns a listener.":"Previously observed service is no longer listening.";
                if(owned && s.Intent==null && s.Root.HasExited)events.Record(Subject(s.Key),Decision.ExitObserved,true,s.Root.ExitCode);else if(!owned)events.Record(Subject(s.Key),Decision.ExternalDisappearance,true);Log(s,s.ExitDetail);s.LastPid=0;s.Intent=null;
            }
            State state;string detail;
            if(o.Problem!=null){
                s.History.Reset(); state=o.Failure;detail=o.Problem;
            }else if(s.Free && !LauncherAlive(s)){
                s.History.Reset();state=s.StartupFailure==null?State.Offline:State.Error;detail=s.StartupFailure??s.ExitDetail??"";
            }else{
                state=s.History.Sample(o.Pid!=0?o.Pid:o.PendingPid,o.Birth,o.Healthy,healthClock.ElapsedMilliseconds,settings.StartupTimeoutSeconds);
                if(o.Healthy)s.StartupFailure=null;
                detail=o.Healthy?"PID "+o.Pid+" responded.":o.HealthDetail??(o.Pid==0?"Waiting for a verified listener.":"Endpoint readiness check failed.");
                if(s.StartupFailure!=null && !o.Healthy){state=State.Error;detail=s.StartupFailure;}
                else if(state==State.Error)detail="Startup timed out. "+detail;
            }
            if(o.Denied && events.Active)events.Record(Subject(s.Key),Decision.InspectionDenied,false);
            if(s.Status!=state){
                Decision decision;
                if(o.Denied)decision=Decision.InspectionDenied;
                else if(state==State.Unknown)decision=Decision.IdentityUncertain;
                else if(state==State.Error)decision=Decision.Failed;
                else if(!Enum.TryParse(state.ToString(),out decision))decision=Decision.StateChanged;
                events.Record(Subject(s.Key),decision,true);
            }
            if(o.Pid==0)s.LastProbe=null;
            bool changedProbe=s.LastProbe!=o.Http.Outcome;
            if(o.Pid!=0 && (events.Active || !o.Healthy && changedProbe)){
                Decision outcome;
                if(Enum.TryParse(o.Http.Outcome.ToString(),out outcome))events.Record(Subject(s.Key),outcome,!o.Healthy && changedProbe,o.Http.Status);
            }
            if(o.Pid!=0)s.LastProbe=o.Http.Outcome;
            SetState(s,state,detail);
            string transition=Caption(state)+" "+detail;
            if(s.LastLogged!=transition){Log(s,transition);s.LastLogged=transition;}
        }
        static bool LauncherAlive(Service s) { return s.Root!=null && !s.Root.HasExited; }

        Task RefreshStates(){return RefreshCore(CancellationToken.None);}
        async Task RefreshCore(CancellationToken token)
        {
            foreach(Service s in services.Values){
                token.ThrowIfCancellationRequested();
                int version=s.ConfigGeneration;
                long began=healthClock.ElapsedMilliseconds;var sample=await Inspect(s,token,true);
                token.ThrowIfCancellationRequested();
                if(version==s.ConfigGeneration){Display(s,sample);if(events.Active)events.Record(Subject(s.Key),sample.Problem!=null?Decision.IdentityUncertain:sample.Pid!=0?Decision.ListenerVerified:sample.PendingPid!=0?Decision.PendingInstance:Decision.NoListener,false,0,healthClock.ElapsedMilliseconds-began);}else events.Record(Subject(s.Key),Decision.StaleObservation,false);
            }
            await RefreshVpnCore(token);token.ThrowIfCancellationRequested();
            RefreshRisuState();
            await RefreshCustomCore(token);token.ThrowIfCancellationRequested();
            initialized=true;
            ControlsForState();
        }
        void ShowVpnTab(){tabs.SelectedTab=tabs.TabPages.Contains(vpnPage)?vpnPage:settingsPage;}

        void ControlsForState()
        {
            bool enabled=initialized && !busy && !exitRequested;
            foreach(Service s in services.Values)
            {
                s.Start.Enabled=enabled && s.CanStart;
                s.Stop.Enabled=enabled && s.Verified;
                s.Restart.Enabled=enabled && s.Verified;
            }
            VpnControls(enabled);
            foreach(var box in switches.Values) box.Enabled=enabled;
            presetPicker.Enabled=presetTools.Enabled=enabled;UpdateAppControls();
            int optionalCount=(settings.ManageTalemate&&settings.IncludeTalemateInStartAll&&!workflows.Active.Members.Contains("talemate")?1:0)+(settings.ManageRisuAI&&settings.IncludeRisuAIInStartAll&&!workflows.Active.Members.Contains("risuai")?1:0);
            allStart.Text="Start All ("+(workflows.Active.Members.Count+optionalCount)+")";
            var members=workflows.Active.Members;
            allStart.Enabled=enabled && (workflows.Applications.Any(a=>members.Contains(a.Id) && Runtime(a).CanStart) ||
                (members.Contains("tailscale") && CanConnectVpn) || services.Values.Any(s=>members.Contains(s.Key) && s.CanStart) ||
                settings.ManageTalemate&&settings.IncludeTalemateInStartAll&&services["talemate"].CanStart || settings.ManageRisuAI&&settings.IncludeRisuAIInStartAll&&CanStartRisu);
            if(presetCancel!=null){allStart.Text="Cancel startup";allStart.Enabled=!presetCancel.IsCancellationRequested;}
            allStop.Enabled=enabled && (customStates.Values.Any(s=>s.CanClose) || CanDisconnectVpn || services.Values.Any(s=>s.Verified));
            EnableSettings(settingsPage,enabled);
            if(serviceUpdateActions!=null)serviceUpdateActions.Enabled=enabled;
        }
        async Task Run(Func<Task> action)
        {
            if(busy || exitRequested) return;
            busy=true;
            CancelBackground();ControlsForState();
            try { await poll; await action(); }
            catch(Exception ex) { events.Record(Area.Controller,Decision.Failed,true,ex.HResult); MessageBox.Show(this,ex.Message,Text); }
            finally { busy=false;if(!IsDisposed)ControlsForState(); }
        }
        async Task Tick()
        {
            if(WindowClosed || exitRequested || allowClose)return;
            RefreshSystem();
            if(busy || !poll.IsCompleted)return;
            background=new CancellationTokenSource();poll=BackgroundPass(background);
            await poll;
            if(!gpuBusy && !WindowClosed && !allowClose && !exitRequested && !busy)await PollGpu();
        }
        CancellationTokenSource gpuCancel;
        Task gpuWork=Task.FromResult(0);
        internal async Task PollGpu(){
            if(gpuBusy || WindowClosed || exitRequested)return;
            using(var source=new CancellationTokenSource()){
                gpuBusy=true;gpuCancel=source;
                try{gpuWork=RefreshGpu(source.Token);await gpuWork;}
                finally{gpuBusy=false;gpuCancel=null;}
            }
        }
        bool gpuBusy;

        async Task StartGroup(bool selected)
        {
            if(!selected){await RunPreset();return;}
            foreach(string key in new[]{"ollama","comfy","tavern"})
            {
                if(!(key=="ollama"?settings.AutoStartOllama:key=="comfy"?settings.AutoStartComfy:settings.AutoStartTavern))continue;
                await StartService(services[key]);
            }
            if(settings.ManageVpn && settings.AutoConnectTailscale) await ChangeVpn(true);
            if(settings.AutoStartTavern && settings.OpenTavernWhenReady && services["tavern"].Status==State.Ready)
                OpenFrontend(services["tavern"]);
        }

        CancellationTokenSource presetCancel;
        bool presetLaunchIssued;
        readonly Label presetProgress=new Label{AutoEllipsis=true,Width=240,Height=30,AccessibleName="Preset progress"};
        void Progress(string text){
            presetProgress.Text=text;presetProgress.AccessibleDescription=text;tips.SetToolTip(presetProgress,text);
        }
        sealed class GateFailure:Exception{internal GateFailure(string detail):base(detail){}}
        async Task<string> CheckPrerequisite(string id,CancellationToken token){
            if(services.ContainsKey(id)){
                var s=services[id];var o=await Inspect(s,token,true);token.ThrowIfCancellationRequested();
                if(o.Problem!=null)throw new GateFailure(o.Problem);
                return o.Healthy?null:o.HealthDetail??"Waiting for verified readiness.";
            }
            if(id=="tailscale"){
                if(!settings.ManageVpn)return "VPN management is disabled.";
                await RefreshVpnCore(token);return vpn.BackendState=="Running"?null:"VPN is not connected.";
            }
            var a=workflows.Applications.First(x=>x.Id==id);
            await ObserveCustomCore(a,token,true);
            var state=Runtime(a);if(state.ObservationFailed)throw new GateFailure(state.Evidence);return state.CurrentReady?null:state.Status+" "+state.Evidence;
        }
        async Task<string> StartPresetMember(string id,bool rules,CancellationToken token){
            if(id=="risuai"){await StartRisu();return RisuConfigured?null:"RisuAI executable is missing or invalid.";}
            if(services.ContainsKey(id)){
                var s=services[id];await StartServiceCore(s,token);
                return s.Status==State.Ready && s.StartupFailure==null?null:s.Outcome;
            }
            if(id=="tailscale")return settings.ManageVpn && await ChangeVpnCore(true,token)?null:"VPN connection unavailable.";
            var a=workflows.Applications.First(x=>x.Id==id);var state=Runtime(a);var before=state.Owned;
            await StartCustomCore(a,token,rules);
            if(a.Delay>0 && before!=state.Owned)await Task.Delay(a.Delay*1000,token);
            if(state.Failure!="")return state.Failure;
            if(state.ObservationFailed)return state.Evidence;
            return state.CurrentReady || state.Sent || state.Requested.HasValue?null:state.Status;
        }
        async Task RunPreset(){
            workflows.Validate();
            var preset=workflows.Active.Copy();var order=preset.Ordered(workflows);
            var failed=new System.Collections.Generic.HashSet<string>();
            var results=new System.Collections.Generic.List<string>();
            var deadlines=new System.Collections.Generic.Dictionary<string,long>();
            var pending=new System.Collections.Generic.List<string>(order);
            using(var source=new CancellationTokenSource()){
                presetCancel=source;var token=source.Token;ControlsForState();
                try{
                    foreach(string id in order){
                        token.ThrowIfCancellationRequested();presetLaunchIssued=false;string reason=null;
                        var dependencies=preset.Dependencies.Where(d=>d.Dependent==id).Select(d=>d.Prerequisite).ToArray();
                        // If any prerequisite needs to wait, take a fresh pass over all of them.
                        for(;;){
                            bool retry=false;
                            foreach(string required in dependencies){
                                token.ThrowIfCancellationRequested();
                                if(failed.Contains(required)){reason=MemberName(required)+" failed or was skipped.";break;}
                                events.Record(Area.Preset,Decision.Waiting,false);Progress(MemberName(id)+" waiting for "+MemberName(required));
                                string issue;
                                try{
                                    // A settled earlier prerequisite still gets a fresh probe when its dependent becomes eligible.
                                    issue=await CheckPrerequisite(required,token);
                                }catch(GateFailure ex){reason=MemberName(required)+": "+ex.Message;break;}
                                if(issue==null)continue;
                                if(healthClock.ElapsedMilliseconds>=deadlines[required]){
                                    reason=MemberName(required)+": "+issue;break;
                                }
                                retry=true;break;
                            }
                            if(!retry || reason!=null)break;
                            await Task.Delay(350,token);
                        }
                        token.ThrowIfCancellationRequested();var label=MemberName(id);
                        if(reason!=null){events.Record(Area.Preset,Decision.Skipped,true);failed.Add(id);results.Add(label+" skipped: "+reason);}
                        else{
                            var app=workflows.Applications.FirstOrDefault(a=>a.Id==id);
                            deadlines[id]=healthClock.ElapsedMilliseconds+1000L*(app==null?settings.StartupTimeoutSeconds:app.Timeout);
                            Progress("Starting "+label);
                            reason=await StartPresetMember(id,preset.Dependencies.Count!=0,token);
                            if(reason!=null){events.Record(Area.Preset,Decision.Failed,true);failed.Add(id);}
                            results.Add(label+(reason==null?(presetLaunchIssued?" launched":" already available"):" failed: "+reason));
                        }
                        pending.Remove(id);
                    }
                    token.ThrowIfCancellationRequested();
                    if(preset.Members.Contains("tavern") && settings.OpenTavernWhenReady && !failed.Contains("tavern") && services["tavern"].Status==State.Ready)
                        OpenFrontend(services["tavern"]);
                }catch(OperationCanceledException){
                    if(presetLaunchIssued && pending.Count>0){results.Add(MemberName(pending[0])+" launched; remaining wait cancelled");pending.RemoveAt(0);}
                    events.Record(Area.Preset,Decision.Cancelled,true);results.Add("Cancelled remaining work: "+String.Join(", ",pending.Select(MemberName))+". Already launched services keep running.");
                }finally{presetCancel=null;if(!IsDisposed){Progress(results.Count==0?"Preset empty.":String.Join(" | ",results));ControlsForState();}}
            }
        }

        static void BatchArguments(ProcessStartInfo info,string script,string arguments)
        {
            var tokens=new[]{script}.Concat(Identity.SplitCommand("launcher "+arguments).Skip(1));
            var names=new System.Collections.Generic.List<string>();
            foreach(string token in tokens)
            {
                if(names.Count>0 && token.IndexOfAny("&|<>^%!".ToCharArray())>=0)throw new ArgumentException("Shell metacharacters are unsupported in batch arguments.");
                if(token.Contains("\"") || token.Any(Char.IsControl))throw new ArgumentException("Batch arguments cannot contain embedded quotes or control characters.");
                string name="ACC_LAUNCH_VALUE_"+names.Count;
                info.EnvironmentVariables[name]=token;
                names.Add("\"%"+name+"%\"");
            }
            info.Arguments="/d /v:off /s /c \""+String.Join(" ",names)+"\"";
        }
        internal static void ConfigureTalemateProcess(ProcessStartInfo info,int frontendPort,int backendPort){
            info.StandardOutputEncoding=new UTF8Encoding(false);info.StandardErrorEncoding=new UTF8Encoding(false);
            info.EnvironmentVariables["TALEMATE_FRONTEND_PORT"]=frontendPort.ToString();
            info.EnvironmentVariables["TALEMATE_BACKEND_PORT"]=backendPort.ToString();
            info.EnvironmentVariables["PYTHONIOENCODING"]="utf-8";
        }
        Task StartService(Service s){return StartServiceCore(s,CancellationToken.None);}
        async Task StartServiceCore(Service s,CancellationToken token)
        {
            try
            {
                events.Record(Subject(s.Key),Decision.StartRequested,true);if(!launching.Add(s.Key))return;try { s.StartupFailure=null; SetState(s,State.Starting,"Checking existing instance."); Observation before=await Inspect(s,token,true);
                token.ThrowIfCancellationRequested();
                Display(s,before);
                if(before.Problem!=null || before.Healthy) return;
                if(before.Pid==0 && before.PendingPid==0 && !LauncherAlive(s))
                {
                    SetState(s,State.Starting,"Launching.");var info=new ProcessStartInfo {
                        FileName=s.Executable,
                        Arguments=s.Arguments, UseShellExecute=false, CreateNoWindow=true,
                        WorkingDirectory=s.WorkingDirectory??Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                        RedirectStandardOutput=true, RedirectStandardError=true, RedirectStandardInput=true
                    };
                    if(s.Key=="ollama")
                    {
                        info.EnvironmentVariables["OLLAMA_HOST"]="127.0.0.1:"+s.Port;
                        info.EnvironmentVariables["OLLAMA_KEEP_ALIVE"]=settings.OllamaKeepAlive;
                    }
                    if(s.Key=="tavern")
                    {
                        string file=settings.ProgramPath("tavern");
                        if(!File.Exists(file)) throw new FileNotFoundException("Startup file missing",file);
                        BatchArguments(info,file,s.Arguments);
                    }
                    if(s.Key=="talemate")
                    {
                        string file=settings.ProgramPath("talemate");
                        if(!File.Exists(file))throw new FileNotFoundException("Talemate startup script missing",file);
                        ConfigureTalemateProcess(info,settings.TalemateFrontendPort,settings.TalemateBackendPort);
                        BatchArguments(info,file,"");
                    }
                    if(s.Root!=null) s.Root.Dispose();
                    s.Root=null;
                    var p=new Process { StartInfo=info };
                    p.OutputDataReceived+=(sender,e)=>{if(e.Data!=null) Log(s,e.Data);};
                    p.ErrorDataReceived+=(sender,e)=>{if(e.Data!=null) Log(s,e.Data);};
                    token.ThrowIfCancellationRequested();if(!p.Start()) throw new IOException("Windows could not start the launcher.");
                    if(presetCancel!=null)presetLaunchIssued=true;
                    s.Root=p;s.RootBirth=p.StartTime.ToUniversalTime().Ticks;s.WrapperExitLogged=false;s.ExitDetail=null;
                    p.StandardInput.Close();
                    p.BeginOutputReadLine();
                    p.BeginErrorReadLine();
                    Log(s,"Started launcher PID "+p.Id+".");
                }
                SetState(s,State.Starting,"Waiting for readiness.");
                using(var deadline=CancellationTokenSource.CreateLinkedTokenSource(token)){
                deadline.CancelAfter(TimeSpan.FromSeconds(settings.StartupTimeoutSeconds));
                try{for(;;)
                {
                    Observation current=await Inspect(s,deadline.Token,true);
                    deadline.Token.ThrowIfCancellationRequested();
                    s.Error=current.HealthDetail??(current.Pid==0?"No verified listener on port "+s.Port+".":"Listener did not meet readiness criteria.");
                    if(current.Problem!=null) throw new IOException(current.Problem);
                    if(current.Healthy) { Display(s,current); return; }
                    if(current.Pid==0 && current.PendingPid==0 && s.Root!=null && s.Root.HasExited)
                        throw new IOException("Launcher exited with code "+s.Root.ExitCode+".");
                    await Task.Delay(350,deadline.Token);
                }}catch(OperationCanceledException){token.ThrowIfCancellationRequested();throw new TimeoutException("Startup timed out. "+s.Error);}
                } } finally { launching.Remove(s.Key); }
            }
            catch(OperationCanceledException){throw;}
            catch(Exception ex) { s.StartupFailure=ex is TimeoutException || ex is IOException?ex.Message:"Launch failed. Check the configured executable and permissions."; events.Record(Subject(s.Key),ex is TimeoutException?Decision.Timeout:Decision.Failed,true);Log(s,"Startup: "+s.StartupFailure); SetState(s,State.Error,s.StartupFailure); }
        }

        protected virtual bool ConfirmStop(string name)
        {
            return MessageBox.Show(this,"Stopping "+name+" may interrupt an active generation. Continue?",Text,
                MessageBoxButtons.YesNo,MessageBoxIcon.Warning)==DialogResult.Yes;
        }

        static bool SameProcess(Observation a,Observation b)
        { return a.Pid!=0 && a.Pid==b.Pid && a.Birth==b.Birth && b.Problem==null; }

        Task<bool> StopService(Service s){return StopWithIntent(s,exitRequested?"Controller exit requested":"Controller stop requested");}
        async Task<bool> StopWithIntent(Service s,string intent)
        {
            events.Record(Subject(s.Key),Decision.StopRequested,true);Observation original=await Inspect(s);
            Display(s,original);
            if(original.Problem!=null)
            {
                await Task.Delay(120);
                original=await Inspect(s);
                Display(s,original);
                if(original.Problem!=null) { Log(s,original.Problem); return !settings.Managed(s.Key); }
            }
            if(original.Pid==0) { if(original.PendingPid!=0 || LauncherAlive(s)) Log(s,"Waiting for a verified listening port before shutdown."); return original.PendingPid==0 && !LauncherAlive(s); }
            SetState(s,State.Stopping,"Waiting for PID "+original.Pid);
            string reason="";
            bool exited=false;
            var timer=Stopwatch.StartNew();
            try
            {
                using(Process target=Process.GetProcessById(original.Pid))
                {
                    // Pin the process object before comparing its creation time or sending a signal.
                    IntPtr handle=target.Handle;
                    if(target.StartTime.ToUniversalTime().Ticks!=original.Birth || !SameProcess(original,await Inspect(s)))
                        throw new IOException("Listener changed before shutdown.");
                    s.Intent=intent;Log(s,intent+".");
                    bool requested=await Task.Run(()=>Identity.Graceful(target));
                    if(requested)
                    {
                        Log(s,"Requested graceful shutdown.");
                        while(!target.HasExited && timer.Elapsed.TotalSeconds<settings.ShutdownTimeoutSeconds*0.75)
                            await Task.Delay(150);
                    }
                    if(!target.HasExited && SameProcess(original,await Inspect(s)))
                    {
                        Log(s,"Terminating verified listener PID "+target.Id+".");
                        target.Kill();
                    }
                    while(!target.HasExited && timer.Elapsed.TotalSeconds<settings.ShutdownTimeoutSeconds) await Task.Delay(150);
                    exited=target.HasExited;
                }
                if(s.Key=="talemate" && s.Root!=null && !s.Root.HasExited && s.Root.StartTime.ToUniversalTime().Ticks==s.RootBirth)
                    await StopTalemateTree(s);
            }
            catch(Exception ex) { reason=ex.Message; }

            // Access denied can mean that Windows is already tearing down the process.
            // Reobserve both its lifetime and its listener before choosing the result.
            Observation last;
            do
            {
                last=await Inspect(s);
                if(last.Pid==0 && last.Problem==null)
                {
                    if(!exited)
                    {
                        try { using(Process p=Process.GetProcessById(original.Pid))
                            exited=p.HasExited || p.StartTime.ToUniversalTime().Ticks!=original.Birth; }
                        catch(ArgumentException) { exited=true; }
                        catch(InvalidOperationException) { exited=true; }
                        catch(System.ComponentModel.Win32Exception ex) { reason=ex.Message; }
                    }
                    if(exited)
                    {
                        if(s.Root!=null && !s.Root.HasExited && s.Key=="tavern")
                        {
                            // Our own cmd.exe can remain at the batch file's final pause.
                            try { s.Root.Kill(); } catch(InvalidOperationException) {} catch(System.ComponentModel.Win32Exception) {}
                        }
                        await Task.Delay(350);
                        last=await Inspect(s);
                        if(last.Pid!=0 || last.PendingPid!=0 || last.Problem!=null)
                        {
                            reason="The port was occupied again after shutdown.";
                            break;
                        }
                        Display(s,last);
                        Log(s,"Server stopped.");
                        return true;
                    }
                }
                if(timer.Elapsed.TotalSeconds>=settings.ShutdownTimeoutSeconds) break;
                await Task.Delay(200);
            } while(true);
            string error=last.Problem??("Shutdown incomplete. "+reason);
            s.Intent=null;SetState(s,State.Error,error); Log(s,error); return false;
        }

        async Task StopTalemateTree(Service service){
            int root=service.Root.Id;
            int[] children=Identity.Descendants(root);
            foreach(int id in children.Reverse())try{using(Process child=Process.GetProcessById(id)){
                IntPtr handle=child.Handle;
                if(child.CloseMainWindow()){var watch=Stopwatch.StartNew();while(!child.HasExited&&watch.ElapsedMilliseconds<settings.ShutdownTimeoutSeconds*500L)await Task.Delay(100);}
                if(!child.HasExited)child.Kill();
            }}catch(ArgumentException){}catch(System.ComponentModel.Win32Exception){}
            if(!service.Root.HasExited)service.Root.Kill();
            Log(service,"Stopped the managed Talemate launcher and its verified process descendants.");
        }

        internal virtual bool ConfirmDisconnectAfterFailure(string failures)
        {
            return MessageBox.Show(this,failures+Environment.NewLine+Environment.NewLine+
                "Disconnect Tailscale anyway? You may lose remote access.",Text,
                MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)==DialogResult.Yes;
        }
        internal virtual void ReportStopFailure(string message)
        {
            MessageBox.Show(this,message,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);
        }
        internal virtual Task<bool> DisconnectAfterStop(){return ChangeVpn(false);}
        internal async Task StopAllManaged()
        {
            string failures=await StopGroup();
            if(!settings.ManageVpn || LocateVpn()==null){
                if(settings.ManageVpn)failures+=(failures==""?"":Environment.NewLine)+"Tailscale CLI unavailable. No disconnect requested.";
                if(failures!="")ReportStopFailure(failures);
                return;
            }
            if(failures!="" && !ConfirmDisconnectAfterFailure(failures))return;
            if(!await DisconnectAfterStop())
                ReportStopFailure("Tailscale disconnect could not be confirmed. "+vpnOutcome);
        }

        internal virtual async Task<string> StopMember(string id)
        {
            if(id=="risuai")return !settings.ManageRisuAI || await StopRisu()?null:"RisuAI did not stop.";
            Service service;
            if(services.TryGetValue(id,out service)){
                if(await StopService(service))return null;
                return service.Outcome;
            }
            var app=workflows.Applications.First(a=>a.Id==id);
            if(await CloseCustom(app))return null;
            return Runtime(app).Status;
        }
        async Task<string> StopGroup()
        {
            var failures=new System.Collections.Generic.List<string>();
            foreach(string id in workflows.Applications.Select(a=>a.Id).Concat(new[]{"tavern","comfy","ollama","talemate","risuai"})){
                string reason;
                try{reason=await StopMember(id);}
                catch(Exception ex){reason=ex.Message;}
                if(reason!=null)failures.Add(MemberName(id)+" — "+reason);
            }
            return failures.Count==0?"":"Shutdown was incomplete for the following services:"+Environment.NewLine+
                String.Join(Environment.NewLine,failures);
        }

        async void OnClosing(object sender,FormClosingEventArgs e)
        {
            if(allowClose) { refreshTimer.Stop(); tray.Visible=false; return; }
            e.Cancel=true;
            if(exitRequested) return;
            if(settings.MinimizeToTray && !explicitExit && e.CloseReason==CloseReason.UserClosing) { Hide(); return; }
            explicitExit=false;
            if(busy && maintenanceCancel!=null){
                var pending=maintenanceCancel;
                if(!pending.IsCancellationRequested && ConfirmUpdate(
                    "Cancel maintenance? The current command will stop. Installation may be incomplete. Close again after cancellation to exit.")
                    && maintenanceCancel==pending)pending.Cancel();
                return;
            }
            if(busy && presetCancel!=null){presetCancel.Cancel();return;}
            if(busy) { MessageBox.Show(this,"A service operation is in progress. Close again when it finishes.",Text); return; }
            if(e.CloseReason==CloseReason.UserClosing && TryUpdateExit()){CancelBackground();return;}
            if(settings.StopOnExit && !ConfirmStop("managed servers on exit")) return;
            exitRequested=true;CancelBackground();
            if(gpuCancel!=null)gpuCancel.Cancel();
            ControlsForState();
            try
            {
                // Cancelled passive probes check their token before publishing results.
                var draining=Task.WhenAll(poll,gpuWork);
                if(await Task.WhenAny(draining,Task.Delay(2500))==draining)await draining;
                if(WindowClosed)return;
                string failures=settings.StopOnExit?await StopGroup():"";
                if(WindowClosed)return;
                if(failures!="")
                {
                    Show(); WindowState=FormWindowState.Normal;
                    ReportStopFailure(failures);
                    return;
                }
                string vpnWarning=await VpnExitDecision();
                if(WindowClosed)return;
                if(vpnWarning!=null)
                {
                    Show(); WindowState=FormWindowState.Normal; ShowVpnTab();
                    if(vpnWarning.Length!=0)MessageBox.Show(this,vpnWarning,Text);
                    return;
                }
                allowClose=true;
                BeginInvoke(new Action(()=>{if(!WindowClosed)Close();}));
            }
            finally { if(!WindowClosed && !allowClose) { exitRequested=false; ControlsForState(); } }
        }
        bool explicitExit;
    }
}
