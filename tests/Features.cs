using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using AIControlCenter;

partial class Integration
{
    sealed class LocalUpstream:Updates
    {
        readonly string upstream;
        internal LocalUpstream(string upstream,Action<string> output):base(output){this.upstream=upstream;}
        internal override Task<string> Git(string directory,string args)
        {
            // Substitute only network transport. All Git checks and mutations use real repositories.
            if(args.StartsWith("ls-remote ")) return base.Git(upstream,"rev-parse refs/heads/release");
            if(args.StartsWith("fetch ")) return Command("git.exe",args.Replace(" https://github.com/SillyTavern/SillyTavern.git "," \""+upstream+".bundle\" "),directory);
            return base.Git(directory,args);
        }
    }
    static async Task MaintenanceChecks(){
        string exe=Path.Combine(dir,"ollama.exe");
        var commands=new Updates(delegate{});
        string result=await commands.Command(exe,"maintenance output",dir);
        Check(result.Length==262144 && result.All(c=>c=='a'),"maintenance drains large stdout and stderr concurrently");
        try{await commands.Command(exe,"maintenance failure",dir);throw new Exception("accepted command failure");}
        catch(IOException ex){Check(ex.Message.Contains("17") && ex.Message.Contains("fixture failure"),"ordinary maintenance failure preserves exit code and stderr");}
        using(var other=Process.Start(new ProcessStartInfo(exe,"maintenance unrelated"){WorkingDirectory=dir,UseShellExecute=false,CreateNoWindow=true})){
            try{
                foreach(bool cancel in new[]{false,true}){
                    string marker=cancel?"cancel":"timeout";
                    using(var source=new System.Threading.CancellationTokenSource()){
                        var runner=new Updates(delegate{},source.Token,cancel?10000:2500);
                        var clock=Stopwatch.StartNew();
                        var task=runner.Command(exe,"maintenance "+marker,dir);
                        string file=Path.Combine(dir,marker+".pid");
                        for(int i=0;i<100 && !File.Exists(file);i++)await Task.Delay(20);
                        await Task.Delay(50);
                        using(var owned=Process.GetProcessById(Int32.Parse(File.ReadAllText(file)))){
                            Check(!owned.HasExited && !task.IsCompleted,"maintenance returns control while helper runs "+marker);
                            if(cancel)source.Cancel();
                            try{await task;throw new Exception("Stalled maintenance succeeded");}
                            catch(OperationCanceledException){Check(cancel,"maintenance cancellation distinguished");}
                            catch(TimeoutException){Check(!cancel,"maintenance timeout distinguished");}
                            Check(clock.ElapsedMilliseconds<8000 && owned.WaitForExit(1000) && !other.HasExited,
                                "bounded cleanup preserves unrelated same-name process "+marker);
                        }
                    }
                }
            }finally{if(!other.HasExited){other.Kill();other.WaitForExit(2000);}}
        }
    }
    static async Task Features()
    {
        await MaintenanceChecks();
        var settings=(AppSettings)Field("settings");
        Check(settings.TavernAppMode && settings.ComfyAppMode && settings.TavernHost=="127.0.0.1" && settings.ComfyHost=="localhost","v1.1 XML gains browser defaults without replacing preferences");
        string front=Frontend.Address(settings.ComfyHost,Port("comfy"));
        Check(front=="http://localhost:"+Port("comfy")+"/","ComfyUI opens frontend root on configured port");
        Check(Frontend.Address("https://desk.local",8531)=="https://desk.local:8531/","custom SillyTavern frontend");
        ProcessStartInfo started=null;
        Func<ProcessStartInfo,Task> record=i=>{started=i;return Task.FromResult(0);};
        await Frontend.Launch(front,true,()=>"chrome.exe",record);
        Check(started.Arguments=="--app=\""+front+"\"" && !started.UseShellExecute,"Chrome app launch arguments");
        await Frontend.Launch(front,true,()=>null,record);
        Check(started.FileName==front && started.UseShellExecute,"default browser when Chrome absent");
        await Frontend.Launch(front,true,()=>"chrome.exe",i=>{if(!i.UseShellExecute) throw new System.ComponentModel.Win32Exception();return record(i);});
        Check(started.FileName==front && started.UseShellExecute,"default browser after Chrome launch failure");
        await Frontend.Launch(front,false,()=>{throw new Exception("unexpected Chrome lookup");},record);
        Check(started.FileName==front,"normal browser option");
        Check(Updates.ParsePackage("Ollama  Ollama.Ollama  1.0.0  1.0.1  winget").Target=="1.0.1" &&
            Updates.ParsePackage("Ollama  Ollama.Ollama  1.0.0  winget").Current,"WinGet upgrade and current package detection");

        string upstream=Path.Combine(dir,"upstream"), local=Path.Combine(dir,"client");
        Directory.CreateDirectory(upstream);
        var log=new List<string>();
        var git=new LocalUpstream(upstream,line=>{lock(log)log.Add(line);});
        await git.Command("git","init -b release",upstream);
        File.WriteAllText(Path.Combine(upstream,"server.js"),"// original");
        await git.Command("git","add server.js",upstream);
        const string commit="-c user.name=Fixture -c user.email=fixture@example.invalid commit -m fixture";
        await git.Command("git",commit,upstream);
        await git.Command("git","bundle create \""+upstream+".bundle\" HEAD refs/heads/release",upstream);
        await git.Command("git","clone -b release \""+upstream+".bundle\" \""+local+"\"",dir);
        await git.Command("git","remote set-url origin https://github.com/SillyTavern/SillyTavern.git",local);
        File.AppendAllText(Path.Combine(upstream,"server.js"),"\n// update");
        await git.Command("git","add server.js",upstream);
        await git.Command("git",commit,upstream);
        await git.Command("git","bundle create \""+upstream+".bundle\" HEAD refs/heads/release",upstream);
        Directory.CreateDirectory(Path.Combine(local,"data"));
        File.WriteAllText(Path.Combine(local,"data","chat.json"),"sentinel");
        var cfg=new AppSettings{TavernDirectory=local};
        var plan=await git.Check("tavern",cfg);
        Check(!plan.Current && plan.Target!=plan.Before,"upstream update detected");
        Func<Task> maintain=()=>Call("Run",new Func<Task>(()=>Call("Maintain",servers["tavern"])));
        form.AllowUpdate=true;
        form.UpdateCheckOverride=async (key,configuration)=>{
            var source=(System.Threading.CancellationTokenSource)Field("maintenanceCancel");
            await new Updates(delegate{},source.Token,10000).Command(Path.Combine(dir,"ollama.exe"),"maintenance closing",dir);
            return plan;
        };
        var checking=maintain();
        for(int i=0;i<100 && !File.Exists(Path.Combine(dir,"closing.pid"));i++)await Task.Delay(50);
        Check(!checking.IsCompleted && (bool)Field("busy"),"maintenance check active before close");
        form.Close();
        await checking;
        Check(!form.IsDisposed && !(bool)Field("busy") && Field("maintenanceCancel")==null &&
            ((Label)Field("updateStatus")).Text.Contains("cancelled"),"close cancels maintenance and releases busy state");
        form.UpdateCheckOverride=(k,c)=>Task.FromResult(plan);
        form.AllowUpdate=false;
        int count=Count("tavern");
        await maintain();
        Check(await git.Head(local)==plan.Before && Count("tavern")==count && State("tavern")=="Ready","declining leaves server and checkout intact");
        form.AllowUpdate=true;
        await maintain();
        Check(await git.Head(local)==plan.Target && Count("tavern")==count+1 && State("tavern")=="Ready","approved update restores running fixture");
        Check(log.Any(line=>line.Contains("merge --ff-only")) && File.ReadAllText(Path.Combine(local,"data","chat.json"))=="sentinel","progress captured and chat preserved");
        Check((await git.Check("tavern",cfg)).Current,"up-to-date checkout detected");
        File.AppendAllText(Path.Combine(upstream,"server.js"),"\n// next");
        await git.Command("git","add server.js",upstream);
        await git.Command("git",commit,upstream);
        var next=await git.Check("tavern",cfg);
        File.AppendAllText(Path.Combine(local,"server.js"),"\n// local changes");
        await Call("StopService",servers["tavern"]);
        form.UpdateCheckOverride=(k,c)=>Task.FromResult(next);
        await maintain();
        Check(((TextBox)Field("updateOutput")).Text.Contains("local edits") && State("tavern")=="Offline" && await git.Head(local)==plan.Target,"update failure shown, tracked edits preserved");
        string matrix=Path.Combine(dir,"Data","Packages","ComfyUI");
        Directory.CreateDirectory(matrix);
        File.WriteAllText(Path.Combine(matrix,"main.py"),"");
        try { await git.Check("comfy",new AppSettings{ComfyDirectory=matrix});throw new Exception("unknown package accepted"); }
        catch(InvalidOperationException){Check(true,"unknown package manager refused");}
        form.UpdateCheckOverride=null;
        await Call("StartService",servers["tavern"]);
    }
}
