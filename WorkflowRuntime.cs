using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace AIControlCenter
{
    public partial class MainForm
    {
        sealed class CustomState
        {
            internal Process Owned;
            internal long? Requested;
            internal bool Sent, CanStart, CanClose;
            internal string Status="Checking", Failure="", Evidence="";
            internal bool ObservationFailed,CurrentReady,PreviouslyRunning,CloseRequested;
            internal string LastExit="";
            internal readonly HealthHistory History=new HealthHistory();
        }
        readonly Dictionary<string,CustomState> customStates=new Dictionary<string,CustomState>();
        readonly HashSet<string> launching=new HashSet<string>();
        CustomState Runtime(RegisteredApp app){
            CustomState state;if(!customStates.TryGetValue(app.Id,out state))customStates[app.Id]=state=new CustomState();
            return state;
        }
        static bool Alive(Process process){return process!=null && !process.HasExited;}
        static bool SamePath(string a,string b){return String.Equals(Path.GetFullPath(a),Path.GetFullPath(b),StringComparison.OrdinalIgnoreCase);}
        static bool SharedRuntime(string path){return new[]{"cmd","powershell","pwsh","python","pythonw","node","java","javaw","dotnet","wscript","cscript","explorer","conhost","rundll32"}.Contains(Path.GetFileNameWithoutExtension(path),StringComparer.OrdinalIgnoreCase);}
        internal static bool SupportsOwnedClose(RegisteredApp app){
            return app.AllowClose && !app.Script && !app.LaunchOnly && !SharedRuntime(app.Target);
        }
        static bool OtherInstance(string path){
            if(String.IsNullOrEmpty(path))return false;
            bool match=false, uncertain=false;
            foreach(var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(path))){
                using(p){try{if(SamePath(path,p.MainModule.FileName))match=true;}
                catch(InvalidOperationException){}catch(Win32Exception){uncertain=true;}}
            }
            if(!match && uncertain)throw new IOException("Process identity unavailable.");
            return match;
        }
        Task ObserveCustom(RegisteredApp app){return ObserveCustomCore(app,System.Threading.CancellationToken.None);}
        async Task ObserveCustomCore(RegisteredApp app,System.Threading.CancellationToken token,bool requireDetection=false)
        {
            var state=Runtime(app);state.ObservationFailed=state.CanStart=state.CanClose=state.CurrentReady=false;state.Evidence="";
            try{
                bool owned=Alive(state.Owned);
                if(!owned && state.Owned!=null){
                    state.LastExit=state.CloseRequested?"Controller close requested.":
                        (app.Script || app.Target!=app.IdentityPath?"Launcher exited":"Tracked application exited")+" (code "+state.Owned.ExitCode+").";
                    state.Owned.Dispose();state.Owned=null;state.CloseRequested=false;
                }
                if(owned)state.Owned.Refresh();
                state.CanClose=owned && SupportsOwnedClose(app) && state.Owned.MainWindowHandle!=IntPtr.Zero;
                if(app.LaunchOnly){
                    state.Status=state.Failure!=""?"Error: "+state.Failure:state.Sent?"Launch sent (unmonitored)": "Launch only";
                    state.CanStart=!owned && (!app.Detect || !state.Sent);
                    return;
                }
                bool process=owned && !app.Script && SamePath(app.Target,app.IdentityPath);
                if(!process && app.IdentityPath!="" && (requireDetection || app.Detect || state.Requested.HasValue || app.Mode==MonitorMode.ProcessAndPort))
                    process=await Task.Run(()=>OtherInstance(app.IdentityPath));
                token.ThrowIfCancellationRequested();bool port=false;int owner=0;long born=0;
                if(app.UsesPort){
                    int[] ids=await Task.Run(()=>ListenerIds(app.Port));
                    token.ThrowIfCancellationRequested();port=ids.Length>0;if(ids.Length==1)owner=ids[0];
                    if(port && app.Mode==MonitorMode.Port && owner!=0){try{using(var listener=Process.GetProcessById(owner))born=listener.StartTime.ToUniversalTime().Ticks;}catch(SystemException){born=0;}}
                    if(port && app.Mode==MonitorMode.ProcessAndPort){
                        if(ids.Length!=1)throw new IOException("Ambiguous port owner.");
                        using(var listener=Process.GetProcessById(ids[0]))
                            {if(!SamePath(listener.MainModule.FileName,app.IdentityPath))throw new IOException("Port belongs to another program.");born=listener.StartTime.ToUniversalTime().Ticks;}
                    }
                }
                bool ready=app.UsesPort ? port : process;
                state.Evidence=app.Mode==MonitorMode.Port?"Endpoint only; process identity unverified.":app.UsesPort?"Verified listener.":"Process detected.";
                if(ready && app.HealthPath!=""){
                    var probe=await ProbeHttp("custom","http://127.0.0.1:"+app.Port+app.HealthPath,token);
                    ready=probe.Ready;string reason=probe.Detail;
                    token.ThrowIfCancellationRequested();var condition=state.History.Sample(owner,born,ready,healthClock.ElapsedMilliseconds,app.Timeout);
                    if(!ready && state.History.WasReady && owner!=0 && born!=0){
                        state.Status=condition==State.Unresponsive?"Unresponsive":"Running";
                        state.Evidence+=" "+reason;return;
                    }
                    if(!ready)state.Evidence+=" "+reason;
                }else if(!ready)state.History.Reset();
                state.CurrentReady=ready;
                if(ready){state.PreviouslyRunning=true;state.Requested=null;state.Failure="";state.Status="Running";if(state.LastExit!="")state.Evidence+=" "+state.LastExit;return;}
                if(state.PreviouslyRunning && !process && !port && !owned){
                    state.PreviouslyRunning=false;if(state.LastExit=="")state.LastExit="Previously observed application is no longer detected.";
                }
                if(state.Requested.HasValue || owned || process || port){
                    if(!state.Requested.HasValue)state.Requested=healthClock.ElapsedMilliseconds;
                    if(healthClock.ElapsedMilliseconds-state.Requested.Value<1000L*app.Timeout){state.Status="Starting";return;}
                    if(owned || process || port){state.Status="Error: readiness timed out";return;}
                    state.Requested=null;state.Failure="Startup timed out or launcher exited.";
                }
                state.Status=state.Failure==""?"Stopped":"Error: "+state.Failure;state.CanStart=true;state.Evidence=state.LastExit;
            }catch(OperationCanceledException){throw;}catch(Exception ex){token.ThrowIfCancellationRequested();state.History.Reset();state.ObservationFailed=true;state.Status=ex.Message=="Port belongs to another program." || ex.Message=="Ambiguous port owner."?"Port Conflict":"Unknown";state.Evidence="Cannot verify the configured process or endpoint.";}
        }
        Task StartCustom(RegisteredApp app){return StartCustomCore(app,System.Threading.CancellationToken.None,false);}
        async Task StartCustomCore(RegisteredApp app,System.Threading.CancellationToken token,bool requireDetection){
            if(!launching.Add(app.Id))return;
            var state=Runtime(app);
            try{
                await ObserveCustomCore(app,token,requireDetection);token.ThrowIfCancellationRequested();if(!state.CanStart)return;
                app.Validate(true);
                state.Status="Starting";state.CanStart=false;state.Requested=app.LaunchOnly?(long?)null:healthClock.ElapsedMilliseconds;state.Failure="";
                var info=new ProcessStartInfo(app.Target,app.Arguments){UseShellExecute=false,WorkingDirectory=app.WorkingDirectory};
                if(app.Script){info.FileName=Path.Combine(Environment.SystemDirectory,"cmd.exe");BatchArguments(info,app.Target,app.Arguments);}
                token.ThrowIfCancellationRequested();var p=Process.Start(info);
                if(p==null)throw new IOException("Windows returned no process.");
                if(state.Owned!=null)state.Owned.Dispose();state.Owned=p;if(presetCancel!=null)presetLaunchIssued=true;state.Sent=true;state.LastExit="";state.CloseRequested=false;
            }catch(OperationCanceledException){throw;}catch(Exception){state.Requested=null;state.Failure="Launch failed. Check the configured file and permissions.";state.Status="Error: "+state.Failure;}
            finally{launching.Remove(app.Id);}
        }
        async Task<bool> CloseCustom(RegisteredApp app){
            await ObserveCustom(app);var state=Runtime(app);
            if(!state.CanClose)return true;
            var p=state.Owned;state.Status="Stopping";
            try{
                state.CloseRequested=true;
                if(!p.CloseMainWindow())throw new IOException("Window declined close request.");
                if(!await Task.Run(()=>p.WaitForExit(settings.ShutdownTimeoutSeconds*1000)))throw new IOException("Window is still open.");
                state.Requested=null;return true;
            }catch(Exception ex){state.CloseRequested=false;state.Status="Error: "+ex.Message;return false;}
        }
        Task RefreshCustom(){return RefreshCustomCore(System.Threading.CancellationToken.None);}
        async Task RefreshCustomCore(System.Threading.CancellationToken token){
            foreach(var app in workflows.Applications.ToArray()){
                token.ThrowIfCancellationRequested();var state=Runtime(app);string before=state.Status,exit=state.LastExit;
                await ObserveCustomCore(app,token);
                if(before!=state.Status)events.Record(Area.Custom,state.Status=="Port Conflict"?Decision.PortConflict:state.Status=="Unknown"?Decision.IdentityUncertain:Decision.StateChanged,true);
                if(exit!=state.LastExit && state.LastExit!="")events.Record(Area.Custom,Decision.ExternalDisappearance,true);
            }
            token.ThrowIfCancellationRequested();
            UpdateAppControls();
        }
    }
}
