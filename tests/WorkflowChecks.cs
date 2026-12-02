using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using AIControlCenter;

partial class Integration
{
    static object StateValue(RegisteredApp a,string field){
        var obj=((IDictionary)Field("customStates"))[a.Id];return obj.GetType().GetField(field,Hidden).GetValue(obj);
    }
    static async Task WorkflowChecks(){
        var model=(Workflows)Field("workflows");var before=model.Copy();
        string path=Path.Combine(dir,"roundtrip.xml");
        var legacy=new AppSettings{IncludeComfy=true,IncludeTavern=false,IncludeTailscale=false};
        var draft=Workflows.Load(path,legacy);
        Check(draft.Active.Members.SequenceEqual(new[]{"ollama","comfy"}),"legacy selection migrates in startup order");
        var a=new RegisteredApp{Name="Fixture",Target=Path.Combine(dir,"WorkflowFixture.exe"),Directory=dir,Arguments="\"argument with spaces\"",AllowClose=true};
        draft.Applications.Add(a);
        var primary=draft.Active;primary.Name="Renamed";primary.Members.Clear();primary.Members.Add(a.Id);
        var duplicate=new StartupPreset{Name="Overlapping",Members=primary.Members.ToList()};
        draft.Presets.Add(duplicate);draft.DefaultId=duplicate.Id;draft.Save(path);
        var loaded=Workflows.Load(path,legacy);
        Check(loaded.Active.Name=="Renamed" && loaded.DefaultId==duplicate.Id && loaded.Presets[1].Members.SequenceEqual(primary.Members),"renamed and duplicated presets retain independent active and default IDs");
        var bind=typeof(MainForm).GetMethod("SaveWorkflows",Hidden);
        draft.Revision=model.Revision; // The fixture explicitly imports into the active profile.
        try{
            bind.Invoke(form,new object[]{draft});
            await Task.WhenAll(Call("StartGroup",false),Call("StartCustom",a),Call("StartCustom",a));
            string count=Path.Combine(dir,"workflow.count");
            for(int i=0;i<50 && !File.Exists(count);i++)await Task.Delay(100);
            Check(File.ReadAllLines(count).Single()=="argument with spaces","concurrent individual and preset requests launch once with arguments and working directory");
            draft.ActiveId=duplicate.Id;bind.Invoke(form,new object[]{draft});await Call("StartGroup",false);
            await Call("ObserveCustom",a);Check((string)StateValue(a,"Status")=="Running" && File.ReadAllLines(count).Length==1,"overlapping preset skips running executable without a port");
            draft.Active.Members.Clear();bind.Invoke(form,new object[]{draft});await Call("StartGroup",false);
            Check(!((Process)StateValue(a,"Owned")).HasExited,"excluded application survives preset switch");
            var proc=(Process)StateValue(a,"Owned");
            for(int i=0;i<40 && proc.MainWindowHandle==IntPtr.Zero;i++){proc.Refresh();await Task.Delay(100);}
            await Call("CloseCustom",a);Check(proc.HasExited,"gracefully closes the owned window");
            using(var external=Process.Start(new ProcessStartInfo(a.Target,a.Arguments){UseShellExecute=false,WorkingDirectory=dir})){
                try{for(int wait=0;wait<100 && File.ReadAllLines(count).Length<2;wait++)await Task.Delay(25);
                    Check(!external.HasExited && File.ReadAllLines(count).Length>=2,"external fixture registered before detection");await Call("StartCustom",a);await Call("CloseCustom",a);Check(!external.HasExited && StateValue(a,"Owned")==null,"external executable detected and excluded from shutdown");}
                finally{if(!external.HasExited){external.Kill();external.WaitForExit();}}
            }
            var probe=a.Copy();probe.Id=Guid.NewGuid().ToString("N");probe.Port=form.WorkflowPort=39991;probe.Mode=MonitorMode.Port;probe.HealthPath="/health";probe.Timeout=2;
            form.WorkflowPid=Process.GetCurrentProcess().Id;form.WorkflowHealthy=true;
            await Call("ObserveCustom",probe);
            Check((string)StateValue(probe,"Status")=="Running" && !(bool)StateValue(probe,"CanClose"),"port and HTTP fixture detects externally owned endpoint without shutdown authority");
            probe.Mode=MonitorMode.ProcessAndPort;await Call("ObserveCustom",probe);
            Check(((string)StateValue(probe,"Status")).StartsWith("Port Conflict") && !(bool)StateValue(probe,"CanStart"),"combined monitoring refuses unrelated listener");
            probe.Mode=MonitorMode.Port;form.WorkflowHealthy=false;await Call("ObserveCustom",probe);await Task.Delay(2100);await Call("ObserveCustom",probe);
            Check(((string)StateValue(probe,"Status")).StartsWith("Error") && !(bool)StateValue(probe,"CanStart"),"unready occupied endpoint times out and remains protected");
            form.WorkflowPid=0;await Call("ObserveCustom",probe);Check((bool)StateValue(probe,"CanStart"),"released endpoint recovers after timeout");
            form.WorkflowPort=0;
            foreach(string ext in new[]{".bat",".cmd"}){
                string script=Path.Combine(dir,"workflow sample"+ext),result=Path.Combine(dir,"ran"+ext+".txt");
                File.WriteAllText(script,"@echo off\r\n> \"ran"+ext+".txt\" echo %~1\r\n");
                var batch=new RegisteredApp{Name="Script",Target=script,Arguments="\"hello world\""};
                await Call("StartCustom",batch);await Call("StartCustom",batch);
                for(int i=0;i<40 && !File.Exists(result);i++)await Task.Delay(100);
                Check(File.ReadAllText(result).Trim()=="hello world" && (bool)StateValue(batch,"Sent"),"launch-only guard and safe argument delivery "+ext);
            }
            var missing=new RegisteredApp{Name="Missing",Target=Path.Combine(dir,"absent.exe")};
            await Call("StartCustom",missing);await Call("ObserveCustom",missing);
            Check((bool)StateValue(missing,"CanStart") && ((string)StateValue(missing,"Status")).StartsWith("Error"),"failed launch can be retried");
            draft.Presets.Remove(primary);draft.Applications.Remove(a);draft.Revision=loaded.Revision;draft.Save(path);
            Check(Workflows.Load(path,legacy).Active.Members.Count==0,"removing application and preset persists");
            File.WriteAllText(path,"<broken");bool rejected=false;try{Workflows.Load(path,legacy);}catch(InvalidDataException){rejected=true;}
            Check(rejected && File.ReadAllText(path)=="<broken","corrupt workflow settings preserved");
        }finally{before.Revision=ProfileFiles.Revision(Path.Combine(dir,"workflows.xml"));bind.Invoke(form,new object[]{before});}
    }
}
