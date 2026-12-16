using System;
using System.IO;
using System.Reflection;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using AIControlCenter;

class VpnExitForm : MainForm {
    public VpnExitForm(string dir):base(Path.Combine(dir,"settings.xml")){
        LocateVpn=()=>Path.Combine(dir,"VpnFixture.exe");
    }
    public bool UseDialog; public bool AcceptOverride; public int Prompts;
    internal override bool ConfirmCloseAnyway(){Prompts++;return UseDialog?base.ConfirmCloseAnyway():AcceptOverride;}
    internal override string ReadDaemon(){return "Running";}
    internal override string ReadTray(string path){return "Closed";}
}
class VpnExitChecks {
    static readonly BindingFlags F=BindingFlags.Instance|BindingFlags.NonPublic;
    static object Field(MainForm f,string n){return typeof(MainForm).GetField(n,F).GetValue(f);}
    static async Task Test(string dir,bool baseline){
        using(var f=new VpnExitForm(dir)){
            var cfg=(AppSettings)Field(f,"settings");cfg.IncludeTailscale=false;cfg.AutoConnectTailscale=false;
            foreach(bool preference in new[]{false,true}){
                cfg.DisconnectTailscaleOnExit=preference;
                foreach(string state in new[]{"Stopped","NoState","Starting","Running","Denied"}){
                    File.WriteAllText(Path.Combine(dir,"vpn.state"),state);
                    await (Task)typeof(MainForm).GetMethod("RefreshVpn",F).Invoke(f,null);
                    string display=((Label)Field(f,"vpnIndicator")).Text;
                    if(Field(f,"pendingChange")!=null && !((Task)Field(f,"pendingChange")).IsCompleted)throw new Exception("Passive status created connection intent");
                    bool ok=true;
                    ok=(await (Task<string>)typeof(MainForm).GetMethod("VpnExitDecision",F).Invoke(f,null))==null;
                    Console.WriteLine("exit preference="+preference+" backend="+state+" display="+display+" exitPermitted="+ok);
                    if(ok!=(!preference||state=="Running"||state=="Stopped"))throw new Exception("Unexpected exit eligibility");
                    if(state=="NoState" && display!=(baseline?"Connecting":"Unknown"))throw new Exception("NoState interpretation");
                }
            }
            if(f.Prompts!=1)throw new Exception("Expected exactly one NoState prompt");
            f.AcceptOverride=true;
            File.WriteAllText(Path.Combine(dir,"vpn.state"),"NoState");
            if(await (Task<string>)typeof(MainForm).GetMethod("VpnExitDecision",F).Invoke(f,null)!=null || f.Prompts!=2 || !cfg.DisconnectTailscaleOnExit)throw new Exception("One-time override failed");
            Console.WriteLine("PASS Close anyway permits NoState exit and preserves preference");
            string[] commands=File.ReadAllLines(Path.Combine(dir,"vpn.commands"));
            if(commands.Length!=1 || commands[0]!="down")throw new Exception("Unexpected state-changing commands");
            cfg.ShutdownTimeoutSeconds=2;
            foreach(string state in new[]{"Settle","FinishStarting","DelayedStopped","Slow","FailDown","NoVerify"}){
                string file=Path.Combine(dir,"vpn.state");File.WriteAllText(file,state);
                int before=File.ReadAllLines(Path.Combine(dir,"vpn.commands")).Length;
                var clock=System.Diagnostics.Stopwatch.StartNew();
                string warning=await (Task<string>)typeof(MainForm).GetMethod("VpnExitDecision",F).Invoke(f,null);
                int issued=File.ReadAllLines(Path.Combine(dir,"vpn.commands")).Length-before;
                bool blocked=state=="Slow"||state=="FailDown"||state=="NoVerify";
                int expected=state=="FinishStarting"||state=="FailDown"||state=="NoVerify"?1:0;
                if((warning!=null)!=blocked || issued!=expected || clock.ElapsedMilliseconds>4200)throw new Exception("Unexpected exit decision: "+state);
                Console.WriteLine("PASS "+state+" commands="+issued+" blocked="+blocked+" ms="+clock.ElapsedMilliseconds);
                if(state=="Slow")await Task.Delay(1500);
            }
            // Simulate a previous dashboard request whose result still says Running.
            File.WriteAllText(Path.Combine(dir,"vpn.state"),"Running");
            var probe=typeof(MainForm).GetMethod("InvokeVpn",F).Invoke(f,new object[]{Path.Combine(dir,"VpnFixture.exe"),"status --json --peers=false"});
            await (Task)probe;
            typeof(MainForm).GetField("pendingProbe",F).SetValue(f,probe);
            File.WriteAllText(Path.Combine(dir,"vpn.state"),"Stopped");
            int count=File.ReadAllLines(Path.Combine(dir,"vpn.commands")).Length;
            if(await (Task<string>)typeof(MainForm).GetMethod("VpnExitDecision",F).Invoke(f,null)!=null || File.ReadAllLines(Path.Combine(dir,"vpn.commands")).Length!=count)throw new Exception("Stale observation retained");
            Console.WriteLine("PASS stale dashboard status discarded");
            File.WriteAllText(Path.Combine(dir,"vpn.state"),"Slow");
            var pending=(Task)typeof(MainForm).GetMethod("InvokeVpn",F).Invoke(f,new object[]{Path.Combine(dir,"VpnFixture.exe"),"status --json --peers=false"});
            typeof(MainForm).GetField("pendingChange",F).SetValue(f,pending);
            typeof(MainForm).GetField("pendingConnect",F).SetValue(f,true);
            if(await (Task<string>)typeof(MainForm).GetMethod("VpnExitDecision",F).Invoke(f,null)==null)throw new Exception("Exit while connection operation pending");
            if(f.Prompts!=2)throw new Exception("Unexpected override prompt on blocked operation");Console.WriteLine("PASS pending connection does not permit premature exit");
            try{await pending;}catch(IOException){}
        }
    }
    static async Task ExitRoute(string dir,bool tray,bool dialogTest){
        string config=Path.Combine(dir,"settings.xml");
        var settings=new AppSettings{MinimizeToTray=tray,ManageVpn=true,ManageTavern=false,ManageOllama=false,ManageComfy=false,IncludeTailscale=false,AutoConnectTailscale=false,DisconnectTailscaleOnExit=true,StopOnExit=false};
        using(var file=File.Create(config))new System.Xml.Serialization.XmlSerializer(typeof(AppSettings)).Serialize(file,settings);
        File.WriteAllText(Path.Combine(dir,"vpn.state"),"Stopped");
        if(dialogTest)File.WriteAllText(Path.Combine(dir,"vpn.state"),"NoState");
        int initial=File.ReadAllLines(Path.Combine(dir,"vpn.commands")).Length;
        {
            using(var form=new VpnExitForm(dir)){
                var cfg=(AppSettings)Field(form,"settings");cfg.MinimizeToTray=tray;
                form.ShowInTaskbar=false;form.Opacity=0;form.Show();
                for(int i=0;i<120 && (!(bool)Field(form,"initialized") || (bool)Field(form,"busy"));i++)await Task.Delay(50);
                if(!(bool)Field(form,"initialized") || (bool)Field(form,"busy"))throw new Exception("Startup did not finish");
                // Rejected changes must not affect the actual close path below.
                ((CheckBox)form.Controls.Find("Stop managed servers on exit",true).Single()).Checked=true;
                ((CheckBox)form.Controls.Find("Minimize to system tray",true).Single()).Checked=!tray;
                form.Controls.Find("SillyTavern frontend address",true).Single().Text="invalid/path";
                try{form.SaveSettings();throw new Exception("Invalid settings saved");}catch(ArgumentException){}
                if(cfg.StopOnExit || cfg.MinimizeToTray!=tray || AppSettings.ReadFile(config).StopOnExit)
                    throw new Exception("Rejected changes reached shutdown");
                if(tray){form.Close();if(form.Visible||form.IsDisposed)throw new Exception("Expected minimize to tray");}
                if(tray && !form.IsDisposed && !(bool)Field(form,"exitRequested")){
                    var menu=((NotifyIcon)Field(form,"tray")).ContextMenuStrip;
                    foreach(ToolStripItem item in menu.Items)if(item.Text=="Exit"){item.PerformClick();break;}
                }
                if(dialogTest){
                    form.UseDialog=true;
                    using(var choose=new System.Windows.Forms.Timer{Interval=50}){
                        bool closeNow=false,defaults=true;int shown=0;
                        choose.Tick+=delegate{
                            foreach(Form dialog in Application.OpenForms.Cast<Form>().ToArray()){
                                if(dialog.Text!="Tailscale status unknown")continue;
                                defaults &= ((Button)dialog.AcceptButton).Text=="Stay open" && dialog.AcceptButton==dialog.CancelButton;
                                shown++;
                                var row=dialog.Controls[0].Controls.OfType<FlowLayoutPanel>().Single();
                                row.Controls.OfType<Button>().Single(b=>b.Text==(closeNow?"Close anyway":"Stay open")).PerformClick();
                            }
                        };
                        choose.Start();form.Close();
                        for(int i=0;i<120 && (shown==0 || (bool)Field(form,"exitRequested"));i++)await Task.Delay(50);
                        if(shown!=1||form.IsDisposed)throw new Exception("Stay open failed");
                        closeNow=true;form.Close();
                        for(int i=0;i<120 && !form.IsDisposed;i++)await Task.Delay(50);
                        if(shown!=2||!defaults||!cfg.DisconnectTailscaleOnExit)throw new Exception("Dialog choices failed");
                        Console.WriteLine("PASS native Stay open then Close anyway, preference retained");
                    }
                }else if(!tray)form.Close();
                for(int i=0;i<100 && !form.IsDisposed;i++)await Task.Delay(50);
                if(!form.IsDisposed||File.ReadAllLines(Path.Combine(dir,"vpn.commands")).Length!=initial)throw new Exception("Unexpected exit outcome");
                Console.WriteLine("PASS native "+(tray?"tray menu":"main window")+" exit, no up/down");
            }
        }
    }
    [STAThread]static int Main(string[] args){
        try{
            var task=args[1]=="tray" || args[1]=="window" || args[1]=="dialog"?ExitRoute(args[0],args[1]=="tray",args[1]=="dialog"):Test(args[0],false);
            while(!task.IsCompleted){Application.DoEvents();System.Threading.Thread.Sleep(5);}
            task.GetAwaiter().GetResult();
            
            task.GetAwaiter().GetResult();return 0;
        }catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
}
