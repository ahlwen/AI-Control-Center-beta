using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace AIControlCenter
{
    public partial class MainForm
    {
        class Observation
        {
            public int Pid, PendingPid;
            public long Birth;
            public bool Healthy;
            public string Problem, HealthDetail;
        }
        Button allStart, allStop;
        bool busy, initialized, exitRequested, allowClose;
        Task poll = Task.FromResult(0);
        readonly HttpClient health = new HttpClient(new HttpClientHandler { UseProxy=false, AllowAutoRedirect=false })
            { Timeout=TimeSpan.FromSeconds(2) };

        protected virtual int[] ListenerIds(int port) { return Identity.Listeners(port); }
        protected virtual async Task<bool> Ready(string key,string url)
        {
            using(var response=await health.GetAsync(url,HttpCompletionOption.ResponseHeadersRead))
            {
                int code=(int)response.StatusCode;
                return response.IsSuccessStatusCode || (key=="tavern" && (code==401 || code==403 || code/100==3));
            }
        }

        async Task<Observation> Inspect(Service s)
        {
            return await Task.Run(async delegate {
                var result = new Observation();
                try
                {
                    result.Problem=settings.Problem(s.Key); if(result.Problem!=null)return result;
                    int[] ids = ListenerIds(s.Port);
                    if(ids.Length==0) {
                        result.PendingPid=Identity.PendingServer(s.Key,settings.Root(s.Key),s.Executable,s.Port);
                        return result;
                    }
                    if(ids.Length!=1) throw new IOException("Multiple listeners occupy the configured port.");
                    using(Process p=Process.GetProcessById(ids[0]))
                    {
                        long born=p.StartTime.ToUniversalTime().Ticks;
                        if(!Identity.Matches(p,s.Key,settings.Root(s.Key),s.Executable))
                            throw new IOException("Port occupied by a different process (PID "+p.Id+").");
                        result.Pid=p.Id;
                        result.Birth=born;
                        try
                        {
                            result.Healthy=await Ready(s.Key,s.Url);
                        }
                        catch(HttpRequestException ex) { result.HealthDetail=ex.GetBaseException().Message; }
                        catch(TaskCanceledException) { result.HealthDetail="HTTP probe timed out."; }
                        if(p.HasExited) return new Observation { Problem="Listener changed. Checking again." };
                    }
                }
                catch(Exception ex) { result.Problem=ex.Message; }
                return result;
            });
        }

        void Display(Service s,Observation o)
        {
            s.Verified=o.Pid!=0 && o.Problem==null;
            s.Free=o.Pid==0 && o.PendingPid==0 && o.Problem==null;
            if(o.Problem!=null) { SetState(s,State.Error,o.Problem); if(o.Problem.StartsWith("Not Configured")||o.Problem.StartsWith("Not Installed"))s.StatusLabel.Text=o.Problem.Split('—')[0].Trim(); return; }
            if(o.Healthy) { s.WaitSince=null; SetState(s,State.Online,"PID "+o.Pid); return; }
            if(s.Free && !LauncherAlive(s))
            {
                s.WaitSince=null;
                SetState(s,State.Offline,"");
                return;
            }
            if(!s.WaitSince.HasValue) s.WaitSince=DateTime.UtcNow;
            bool expired=(DateTime.UtcNow-s.WaitSince.Value).TotalSeconds>=settings.StartupTimeoutSeconds;
            SetState(s,expired?State.Error:State.Starting,expired?"Readiness timed out. See service log.":"Waiting for HTTP readiness.");
        }
        static bool LauncherAlive(Service s) { return s.Root!=null && !s.Root.HasExited; }

        async Task RefreshStates()
        {
            foreach(Service s in services.Values)
                Display(s,await Inspect(s));
            await RefreshVpn();await RefreshCustom();
            initialized=true;
            ControlsForState();
        }
        void ControlsForState()
        {
            bool enabled=initialized && !busy && !exitRequested;
            foreach(Service s in services.Values)
            {
                s.Start.Enabled=enabled && s.Free && !LauncherAlive(s) && (s.Status==State.Offline || s.Status==State.Error);
                s.Stop.Enabled=enabled && s.Verified && (s.Status==State.Online || s.Status==State.Error);
                s.Restart.Enabled=s.Stop.Enabled;
            }
            VpnControls(enabled);
            foreach(var box in switches.Values) box.Enabled=enabled;
            presetPicker.Enabled=presetTools.Enabled=enabled;UpdateAppControls();allStart.Text="Start All ("+workflows.Active.Members.Count+")";
            allStart.Enabled=(enabled && workflows.Applications.Any(a=>workflows.Active.Members.Contains(a.Id) && Runtime(a).CanStart)) || (switches["tailscale"].Checked && vpnStart.Enabled) || services.Values.Any(s=>switches[s.Key].Checked && s.Start.Enabled);
            allStop.Enabled=(enabled && customStates.Values.Any(s=>s.CanClose)) || vpnStop.Enabled || services.Values.Any(s=>s.Stop.Enabled);
            EnableSettings(tabs.TabPages[4],enabled);
            if(serviceUpdateActions!=null)serviceUpdateActions.Enabled=enabled;
        }
        async Task Run(Func<Task> action)
        {
            if(busy || exitRequested) return;
            busy=true;
            ControlsForState();
            try { await poll; await action(); }
            catch(Exception ex) { MessageBox.Show(this,ex.Message,Text); }
            finally { busy=false; ControlsForState(); }
        }
        async Task Tick()
        {
            RefreshSystem();
            if(busy || !poll.IsCompleted || exitRequested) return;
            poll=RefreshStates();
            await poll;
            if(!gpuBusy && !IsDisposed) { gpuBusy=true; try { await RefreshGpu(); } finally { gpuBusy=false; } }
        }
        bool gpuBusy;

        async Task StartGroup(bool selected)
        {
            foreach(string key in selected ? new[]{"ollama","comfy","tavern"} : workflows.Active.Members.ToArray())
            {
                if(key=="tailscale"){if(settings.ManageVpn)await ChangeVpn(true);continue;}if(!services.ContainsKey(key)){var app=workflows.Applications.First(a=>a.Id==key);var before=Runtime(app).Owned;await StartCustom(app);if(app.Delay>0 && before!=Runtime(app).Owned)await Task.Delay(app.Delay*1000);continue;}
                if(selected && !(key=="ollama"?settings.AutoStartOllama:key=="comfy"?settings.AutoStartComfy:settings.AutoStartTavern)) continue;
                await StartService(services[key]);
            }
            if(settings.ManageVpn && selected && settings.AutoConnectTailscale) await ChangeVpn(true);
            if((selected ? settings.AutoStartTavern : switches["tavern"].Checked) && settings.OpenTavernWhenReady && services["tavern"].Status==State.Online)
                OpenFrontend(services["tavern"]);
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
        async Task StartService(Service s)
        {
            try
            {
                if(!launching.Add(s.Key))return;try { SetState(s,State.Starting,"Checking existing instance."); Observation before=await Inspect(s);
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
                    if(s.Root!=null) s.Root.Dispose();
                    s.Root=null;
                    var p=new Process { StartInfo=info };
                    p.OutputDataReceived+=(sender,e)=>{if(e.Data!=null) Log(s,e.Data);};
                    p.ErrorDataReceived+=(sender,e)=>{if(e.Data!=null) Log(s,e.Data);};
                    if(!p.Start()) throw new IOException("Windows could not start the launcher.");
                    s.Root=p;
                    p.StandardInput.Close();
                    p.BeginOutputReadLine();
                    p.BeginErrorReadLine();
                    Log(s,"Started launcher PID "+p.Id+".");
                }
                SetState(s,State.Starting,"Waiting for readiness.");
                var timer=Stopwatch.StartNew();
                do
                {
                    Observation current=await Inspect(s);
                    s.Error=current.HealthDetail??("Listener PID "+current.Pid);
                    if(current.Problem!=null) throw new IOException(current.Problem);
                    if(current.Healthy) { Display(s,current); return; }
                    if(current.Pid==0 && current.PendingPid==0 && s.Root!=null && s.Root.HasExited)
                        throw new IOException("Launcher exited with code "+s.Root.ExitCode+".");
                    await Task.Delay(350);
                } while(timer.Elapsed.TotalSeconds<settings.StartupTimeoutSeconds);
                throw new TimeoutException("Startup timed out. "+s.Error); } finally { launching.Remove(s.Key); }
            }
            catch(Exception ex) { Log(s,"Startup: "+ex.Message); SetState(s,State.Error,ex.Message); }
        }

        protected virtual bool ConfirmStop(string name)
        {
            return MessageBox.Show(this,"Stopping "+name+" may interrupt an active generation. Continue?",Text,
                MessageBoxButtons.YesNo,MessageBoxIcon.Warning)==DialogResult.Yes;
        }

        static bool SameProcess(Observation a,Observation b)
        { return a.Pid!=0 && a.Pid==b.Pid && a.Birth==b.Birth && b.Problem==null; }

        async Task<bool> StopService(Service s)
        {
            Observation original=await Inspect(s);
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
            SetState(s,State.Error,error); Log(s,error); return false;
        }

        async Task StopAllManaged()
        {
            await StopGroup();
            if(settings.ManageVpn && LocateVpn()!=null) await ChangeVpn(false);
        }

        async Task<bool> StopGroup()
        {
            bool ok=true;foreach(var app in workflows.Applications)if(!await CloseCustom(app))ok=false;
            foreach(string key in new[]{"tavern","comfy","ollama"})
                if(!await StopService(services[key])) ok=false;
            return ok;
        }

        async void OnClosing(object sender,FormClosingEventArgs e)
        {
            if(allowClose) { refreshTimer.Stop(); tray.Visible=false; return; }
            e.Cancel=true;
            if(exitRequested) return;
            if(settings.MinimizeToTray && !explicitExit && e.CloseReason==CloseReason.UserClosing) { Hide(); return; }
            explicitExit=false;
            if(busy) { MessageBox.Show(this,"A service operation is in progress. Close again when it finishes.",Text); return; }
            if(e.CloseReason==CloseReason.UserClosing && TryUpdateExit())return;
            if(settings.StopOnExit && !ConfirmStop("managed servers on exit")) return;
            exitRequested=true;
            ControlsForState();
            try
            {
                await poll;
                if(settings.StopOnExit && !await StopGroup())
                {
                    Show(); WindowState=FormWindowState.Normal;
                    MessageBox.Show(this,"Shutdown was incomplete. Check the service tabs.",Text);
                    return;
                }
                if(settings.ManageVpn && LocateVpn()!=null && settings.DisconnectTailscaleOnExit && !await ChangeVpn(false))
                {
                    Show(); WindowState=FormWindowState.Normal; tabs.SelectedIndex=3;
                    MessageBox.Show(this,"Tailscale disconnect could not be verified. Check the Tailscale tab.",Text);
                    return;
                }
                allowClose=true;
                BeginInvoke(new Action(Close));
            }
            finally { if(!allowClose) { exitRequested=false; ControlsForState(); } }
        }
        bool explicitExit;
    }
}
