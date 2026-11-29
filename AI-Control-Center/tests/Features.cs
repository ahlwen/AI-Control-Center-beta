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
    static async Task Features()
    {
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
        form.UpdateCheckOverride=(k,c)=>Task.FromResult(plan);
        Func<Task> maintain=()=>Call("Run",new Func<Task>(()=>Call("Maintain",servers["tavern"])));
        form.AllowUpdate=false;
        int count=Count("tavern");
        await maintain();
        Check(await git.Head(local)==plan.Before && Count("tavern")==count && State("tavern")=="Online","declining leaves server and checkout intact");
        form.AllowUpdate=true;
        await maintain();
        Check(await git.Head(local)==plan.Target && Count("tavern")==count+1 && State("tavern")=="Online","approved update restores running fixture");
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
