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
            internal DateTime? Requested;
            internal bool Sent, CanStart, CanClose;
            internal string Status="Checking", Failure="";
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
        async Task ObserveCustom(RegisteredApp app)
        {
            var state=Runtime(app);state.CanStart=state.CanClose=false;
            try{
                bool owned=Alive(state.Owned);
                if(!owned && state.Owned!=null){state.Owned.Dispose();state.Owned=null;}
                if(owned)state.Owned.Refresh();
                state.CanClose=owned && !app.Script && !app.LaunchOnly && app.AllowClose && !SharedRuntime(app.Target) && state.Owned.MainWindowHandle!=IntPtr.Zero;
                if(app.LaunchOnly){
                    state.Status=state.Failure!=""?"Error: "+state.Failure:state.Sent?"Launch sent (unmonitored)": "Launch only";
                    state.CanStart=!owned && (!app.Detect || !state.Sent);
                    return;
                }
                bool process=owned && !app.Script && SamePath(app.Target,app.IdentityPath);
                if(!process && app.IdentityPath!="" && (app.Detect || state.Requested.HasValue || app.Mode==MonitorMode.ProcessAndPort))
                    process=await Task.Run(()=>OtherInstance(app.IdentityPath));
                bool port=false;
                if(app.UsesPort){
                    int[] ids=await Task.Run(()=>ListenerIds(app.Port));
                    port=ids.Length>0;
                    if(port && app.Mode==MonitorMode.ProcessAndPort){
                        if(ids.Length!=1)throw new IOException("Ambiguous port owner.");
                        using(var listener=Process.GetProcessById(ids[0]))
                            if(!SamePath(listener.MainModule.FileName,app.IdentityPath))throw new IOException("Port belongs to another program.");
                    }
                }
                bool ready=app.UsesPort ? port : process;
                if(ready && app.HealthPath!=""){try{ready=await Ready("custom","http://127.0.0.1:"+app.Port+app.HealthPath);}catch(System.Net.Http.HttpRequestException){ready=false;}catch(TaskCanceledException){ready=false;}}
                if(ready){state.Requested=null;state.Failure="";state.Status="Running";return;}
                if(state.Requested.HasValue || owned || process || port){
                    if(!state.Requested.HasValue)state.Requested=DateTime.UtcNow;
                    if((DateTime.UtcNow-state.Requested.Value).TotalSeconds<app.Timeout){state.Status="Starting";return;}
                    if(owned || process || port){state.Status="Error: readiness timed out";return;}
                    state.Requested=null;state.Failure="Startup timed out or launcher exited.";
                }
                state.Status=state.Failure==""?"Stopped":"Error: "+state.Failure;state.CanStart=true;
            }catch(Exception ex){state.Status="Unknown: "+ex.GetBaseException().Message;}
        }
        async Task StartCustom(RegisteredApp app){
            if(!launching.Add(app.Id))return;
            var state=Runtime(app);
            try{
                await ObserveCustom(app);if(!state.CanStart)return;
                app.Validate(true);
                state.Status="Starting";state.CanStart=false;state.Requested=DateTime.UtcNow;state.Failure="";
                var info=new ProcessStartInfo(app.Target,app.Arguments){UseShellExecute=false,WorkingDirectory=app.WorkingDirectory};
                if(app.Script){info.FileName=Path.Combine(Environment.SystemDirectory,"cmd.exe");BatchArguments(info,app.Target,app.Arguments);}
                var p=Process.Start(info);
                if(p==null)throw new IOException("Windows returned no process.");
                if(state.Owned!=null)state.Owned.Dispose();state.Owned=p;state.Sent=true;
            }catch(Exception ex){state.Requested=null;state.Failure=ex.GetBaseException().Message;state.Status="Error: "+state.Failure;}
            finally{launching.Remove(app.Id);}
        }
        async Task<bool> CloseCustom(RegisteredApp app){
            await ObserveCustom(app);var state=Runtime(app);
            if(!state.CanClose)return true;
            var p=state.Owned;state.Status="Stopping";
            try{
                if(!p.CloseMainWindow())throw new IOException("Window declined close request.");
                if(!await Task.Run(()=>p.WaitForExit(settings.ShutdownTimeoutSeconds*1000)))throw new IOException("Window is still open.");
                state.Requested=null;return true;
            }catch(Exception ex){state.Status="Error: "+ex.Message;return false;}
        }
        async Task RefreshCustom(){
            foreach(var app in workflows.Applications.ToArray())await ObserveCustom(app);
            UpdateAppControls();
        }
    }
}
