using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Reflection;
using AIControlCenter;

partial class Integration
{
    static async Task Portability(){
        Check(AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\')==dir.TrimEnd('\\'),"compiled application loaded from relocated fixture directory");
        Check(dir.Contains(" ") && dir.Contains("&") && dir.Contains("%"),"service lifecycle ran from a path with spaces, ampersand and percent");
        var root=Directory.CreateDirectory(Path.Combine(dir,"scan roots")).FullName;
        foreach(string name in new[]{"Tavern A","Tavern B"}){
            var d=Directory.CreateDirectory(Path.Combine(root,name)).FullName;
            foreach(string f in new[]{"server.js","package.json","Start.bat"})File.WriteAllText(Path.Combine(d,f),f=="Start.bat"?"echo ran > scan-executed.txt":"");
        }
        var portable=Directory.CreateDirectory(Path.Combine(root,"portable","ComfyUI")).FullName;
        File.WriteAllText(Path.Combine(portable,"main.py"),"");File.WriteAllText(Path.Combine(portable,"nodes.py"),"");
        string py=Directory.CreateDirectory(Path.Combine(root,"portable","python_embeded")).FullName;
        File.WriteAllText(Path.Combine(py,"python.exe"),"");
        File.WriteAllText(Path.Combine(root,"ollama.exe"),"");File.WriteAllText(Path.Combine(root,"tailscale.exe"),"");
        var seeds=new[]{new KeyValuePair<string,int>(root,4)};
        var hits=Discovery.Scan(seeds,CancellationToken.None,delegate{});
        Check(hits.Count(h=>h.Key=="tavern")==2 && hits.Any(h=>h.Key=="ollama") && hits.Any(h=>h.Key=="tailscale") && hits.Any(h=>h.Key=="comfy" && Path.IsPathRooted(h.Program)),"multiple installations and portable embedded Python discovered");
        Check(!Directory.EnumerateFiles(root,"scan-executed.txt",SearchOption.AllDirectories).Any(),"scanner did not execute startup files");
        try{Discovery.Scan(seeds,new CancellationToken(true),delegate{});throw new Exception("cancel ignored");}catch(OperationCanceledException){Check(true,"scan cancellation");}
        var before=new AppSettings();
        using(var dialog=new Setup(before,true)){
            dialog.ApplyCandidate(hits.Last(h=>h.Key=="tavern"));
            Check(dialog.Collect() && dialog.Result.Problem("tavern")==null && before.TavernDirectory=="","review stages choice without changing current settings");
            var fields=(Dictionary<string,Dictionary<string,Control>>)typeof(Setup).GetField("fields",Hidden).GetValue(dialog);
            fields["talemate"]["port"].Text="not a port";fields["talemate"]["backend"].Text="not a port";fields["talemate"]["exe"].Text="invalid.txt";
            ((CheckBox)fields["talemate"]["include"]).Checked=true;fields["risuai"]["exe"].Text=Path.Combine(root,"wrong.cmd");((CheckBox)fields["risuai"]["include"]).Checked=true;
            Check(dialog.Collect()&&!dialog.Result.ManageTalemate&&!dialog.Result.ManageRisuAI&&dialog.Result.IncludeTalemateInStartAll&&dialog.Result.IncludeRisuAIInStartAll,
                  "invalid optional app fields do not block saving and Start All choices persist while both apps are unmanaged");
            fields["tavern"]["work"].Text=root;
            fields["tavern"]["port"].Text="12345";
            Check(dialog.Collect() && dialog.Result.Work("tavern")==root && dialog.Result.TavernPort==12345,"manual working directory and port applied");
        }
        var cfg=(AppSettings)Field("settings");
        await Call("StopService",servers["comfy"]);
        var original=cfg.PythonPath;cfg.PythonPath=Path.Combine(root,"absent.exe");
        await Call("RefreshStates");
        await Call("StartGroup",false);
        Check(!Button("comfy","Start").Enabled && cfg.Problem("comfy").StartsWith("Not Installed") && State("tavern")=="Ready","missing installation skipped while available services run");
        cfg.PythonPath=original;await Call("StartService",servers["comfy"]);
        string freshPath=Path.Combine(dir,"new user","settings.xml");
        using(var fresh=new HarnessForm(freshPath))
        using(var timer=new System.Windows.Forms.Timer{Interval=100}){
            bool shown=false;
            timer.Tick+=delegate{
                var setup=Application.OpenForms.OfType<Setup>().FirstOrDefault();
                if(setup==null)return;
                shown=true;timer.Stop();
                var finish=(Button)typeof(Setup).GetField("save",Hidden).GetValue(setup);
                finish.PerformClick();
            };
            Check(!File.Exists(freshPath),"fresh form does not create settings before setup");
            timer.Start();fresh.Show();await Task.Delay(500);
            Check(shown && File.Exists(freshPath),"first-launch setup completes and writes a clean per-user configuration");
            string xml=File.ReadAllText(freshPath);
            Check(xml.Contains("<ManageComfy>false</ManageComfy>") && !xml.Contains(dir),"skipped services saved without fixture paths");
            typeof(MainForm).GetField("allowClose",Hidden).SetValue(fresh,true);
            fresh.Close();
        }
    }
}
