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
        var optional=new AppSettings();var layout=Workflows.Default(optional);
        Check(optional.TalemateFrontendPort==8082&&optional.TalemateBackendPort==5050&&!optional.IncludeTalemateInStartAll&&!optional.IncludeRisuAIInStartAll&&
              layout.ServiceTabs.Single(t=>t.Id=="talemate").Visible==false&&layout.ServiceTabs.Single(t=>t.Id=="risuai").Visible==false,
              "fresh configuration keeps optional applications disabled with documented Talemate ports");
        string apps=Directory.CreateDirectory(Path.Combine(dir,"optional-apps")).FullName;
        string tale=Directory.CreateDirectory(Path.Combine(apps,"Talemate","embedded_python")).Parent.FullName;
        File.WriteAllText(Path.Combine(tale,"start.bat"),"@echo off\r\n");File.Copy(Path.Combine(dir,"RisuFixture.exe"),Path.Combine(tale,"embedded_python","python.exe"),true);
        string risu=Directory.CreateDirectory(Path.Combine(apps,"RisuAI")).FullName;File.WriteAllBytes(Path.Combine(risu,"RisuAI.exe"),new byte[]{0});
        Check(Discovery.At(tale).Any(x=>x.Key=="talemate"&&x.Program==Path.Combine(tale,"start.bat"))&&Discovery.At(risu).Any(x=>x.Key=="risuai"&&x.Program==Path.Combine(risu,"RisuAI.exe")),
              "installation discovery recognizes Talemate launcher structure and RisuAI executable");
        var configuredTalemate=new AppSettings{ManageTalemate=true,TalemateDirectory=tale,TalemateStartup="start.bat",TalemateWork=tale,TalemateFrontendPort=8082,TalemateBackendPort=5050};
        Check(configuredTalemate.Problem("talemate")==null,"Talemate accepts its Windows start.bat as the managed startup script");
        var talemateLaunch=new ProcessStartInfo{UseShellExecute=false,RedirectStandardOutput=true,RedirectStandardError=true};MainForm.ConfigureTalemateProcess(talemateLaunch,8082,5050);
        Check(talemateLaunch.EnvironmentVariables["PYTHONIOENCODING"]=="utf-8"&&talemateLaunch.EnvironmentVariables["TALEMATE_FRONTEND_PORT"]=="8082"&&talemateLaunch.EnvironmentVariables["TALEMATE_BACKEND_PORT"]=="5050"&&
              talemateLaunch.StandardOutputEncoding.WebName=="utf-8"&&talemateLaunch.StandardErrorEncoding.WebName=="utf-8",
              "Talemate launch forces UTF-8 Python streams and decodes captured logs as UTF-8");
        Check(MainForm.TalemateBackendListening(1)&&!MainForm.TalemateBackendListening(0)&&!MainForm.TalemateBackendListening(2),
              "Talemate backend readiness uses its uniquely verified listener instead of an HTTP request to the WebSocket port");
        var invalidRisu=new AppSettings{ManageRisuAI=true,RisuAIExecutable=Path.Combine(risu,"launch.cmd")};File.WriteAllText(invalidRisu.RisuAIExecutable,"@echo off");
        Check(invalidRisu.Problem("risuai").Contains("Windows executable"),"RisuAI still requires its desktop executable");
        Check(Setup.ValidationMessage("talemate","startup script","Not Configured — choose a .bat or .cmd startup script.").StartsWith("Talemate — startup script:")&&
              Setup.ValidationMessage("risuai","desktop executable","Not Configured — select a Windows executable.").StartsWith("RisuAI — desktop executable:"),
              "validation errors identify the application and invalid field");
        var unmanagedOptional=new AppSettings{ManageTalemate=false,ManageRisuAI=false,TalemateFrontendPort=0,TalemateBackendPort=0,TalemateDirectory="bad|path",RisuAIExecutable=Path.Combine(risu,"wrong.cmd")};
        Check(unmanagedOptional.Problem("talemate").Contains("management is off")&&unmanagedOptional.Problem("risuai").Contains("management is off"),
              "invalid optional application settings are ignored while management is off");
        string optionalSave=Path.Combine(apps,"unmanaged-save","settings.xml");Directory.CreateDirectory(Path.GetDirectoryName(optionalSave));
        using(var optionalForm=new HarnessForm(optionalSave)){
            var inactive=(AppSettings)typeof(MainForm).GetField("settings",Hidden).GetValue(optionalForm);
            inactive.ManageTalemate=false;inactive.ManageRisuAI=false;inactive.TalemateDirectory="bad|path";inactive.TalemateFrontendPort=0;inactive.TalemateBackendPort=0;
            inactive.RisuAIExecutable=Path.Combine(risu,"wrong.cmd");inactive.IncludeTalemateInStartAll=true;inactive.IncludeRisuAIInStartAll=true;
            typeof(MainForm).GetMethod("SaveSettings",Hidden).Invoke(optionalForm,null);
            Check(File.Exists(optionalSave),"settings dialog saves paths, ports and Start All preferences for unmanaged optional apps");
        }
        using(var pending=Process.Start(new ProcessStartInfo(Path.Combine(tale,"embedded_python","python.exe"),"run.py"){WorkingDirectory=tale,UseShellExecute=false})){
            pending.WaitForInputIdle(3000);string pendingDetail;int found=Identity.ScanPending("talemate",tale,Path.Combine(tale,"start.bat"),8082,out pendingDetail);
            Check(found==pending.Id&&pendingDetail==null,"Talemate pre-bind embedded Python instance blocks duplicate launch by install path and command");
            pending.CloseMainWindow();if(!pending.WaitForExit(3000)){pending.Kill();pending.WaitForExit();}
        }
        optional.TalemateDirectory=tale;optional.TalemateStartup="start.bat";optional.RisuAIExecutable=Path.Combine(risu,"RisuAI.exe");optional.IncludeTalemateInStartAll=true;
        string optionalSettings=Path.Combine(apps,"settings.xml");using(var file=File.Create(optionalSettings))new System.Xml.Serialization.XmlSerializer(typeof(AppSettings)).Serialize(file,optional);
        var restored=AppSettings.ReadFile(optionalSettings);
        Check(restored.TalemateDirectory==tale&&restored.TalemateStartup=="start.bat"&&restored.RisuAIExecutable==optional.RisuAIExecutable&&restored.IncludeTalemateInStartAll,
              "optional application paths and Start All preferences round trip through settings XML");
        string risuExe=Path.Combine(apps,"RisuAI.exe");File.Copy(Path.Combine(dir,"RisuFixture.exe"),risuExe,true);
        string priorRisu=settings.RisuAIExecutable;bool priorManageRisu=settings.ManageRisuAI;settings.RisuAIExecutable=risuExe;settings.ManageRisuAI=true;
        await Call("StartRisu");int risuPid=((Process)typeof(MainForm).GetField("risuOwned",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(form)).Id;
        await Call("StartRisu");
        var risuStop=(Task<bool>)typeof(MainForm).GetMethod("StopRisu",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Invoke(form,null);
        bool risuStopped=await risuStop;var risuOwner=typeof(MainForm).GetField("risuOwned",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(form);
        string risuState=((Label)typeof(MainForm).GetField("risuStatus",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(form)).Text;
        Check(risuStopped&&risuOwner==null,"RisuAI startup prevents duplicate launch and requests graceful window close (stopped="+risuStopped+", owned="+(risuOwner!=null)+", state="+risuState+", PID "+risuPid+")");
        settings.RisuAIExecutable=priorRisu;settings.ManageRisuAI=priorManageRisu;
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
