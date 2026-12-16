using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;
using AIControlCenter;

internal static class Benchmarks {
    const BindingFlags Flags=BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.DeclaredOnly;
    static MainForm form;
    static FieldInfo Field(string name){return typeof(MainForm).GetField(name,Flags);}
    static T Get<T>(string name){return (T)Field(name).GetValue(form);}
    static MethodInfo Method(string name){return typeof(MainForm).GetMethod(name,Flags);}
    static async Task Measure(string label,int count,Func<Task> action){
        using(var p=Process.GetCurrentProcess()){
            var cpu=p.TotalProcessorTime;
            long allocated=AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize;
            var clock=Stopwatch.StartNew();
            await action();
            clock.Stop();
            Console.WriteLine("BENCH {0} n={1} ms/op={2:F2} cpu-ms/op={3:F2} KiB/op={4:F1}",label,count,
                clock.Elapsed.TotalMilliseconds/count,(p.TotalProcessorTime-cpu).TotalMilliseconds/count,
                (AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize-allocated)/1024.0/count);
        }
    }
    static async Task Run(string image){
        var timer=Get<Timer>("refreshTimer");
        while(!timer.Enabled)await Task.Delay(10);
        timer.Stop();
        var tabs=Get<TabControl>("tabs");
        var plan=Get<Workflows>("workflows");
        plan.ServiceTabs.Single(t=>t.Id=="tavern").Visible=false;
        var bind=Method("BindWorkflows");
        var poll=Method("RefreshStates");
        foreach(int size in new[]{1,10,50}){
            while(plan.Applications.Count<size){
                int i=plan.Applications.Count;
                var app=new RegisteredApp{Name="Worker "+i,Target=Application.ExecutablePath,
                    Mode=i%2==0?MonitorMode.Process:MonitorMode.Port,Port=55000+i};
                plan.Applications.Add(app);
                if(i%3==0)plan.ServiceTabs=plan.ServiceTabs.Concat(new[]{new ServiceTab{Id=app.Id}}).ToArray();
            }
            plan.Validate();
            bind.Invoke(form,null);
            await (Task)poll.Invoke(form,null);
            for(int trial=0;trial<3;trial++)await Measure("poll-"+size,5,async delegate{
                for(int j=0;j<5;j++)await (Task)poll.Invoke(form,null);
            });
        }
        var selected=tabs.TabPages[plan.Applications[0].Id];
        if(selected==null || tabs.TabPages.ContainsKey("tavern"))throw new Exception("Layout mismatch");
        tabs.SelectedTab=selected;
        for(int trial=0;trial<3;trial++)await Measure("preset",30,delegate{
            for(int j=0;j<30;j++){
                if(!plan.Active.Members.Remove("ollama"))plan.Active.Members.Add("ollama");
                bind.Invoke(form,null);
                if(tabs.SelectedTab!=selected)throw new Exception("Selection changed");
            }
            return Task.FromResult(true);
        });
        tabs.SelectedTab=tabs.TabPages["ollama"];
        var service=Get<IDictionary>("services")["ollama"];
        var output=(TextBox)service.GetType().GetField("Log").GetValue(service);
        var log=Method("Log");
        for(int trial=0;trial<3;trial++){
            output.Clear();
            var gap=Stopwatch.StartNew();long worst=0;
            using(var pulse=new Timer{Interval=16}){
                pulse.Tick+=delegate{worst=Math.Max(worst,gap.ElapsedMilliseconds);gap.Restart();};
                pulse.Start();
                await Measure("output",1,async delegate{
                    await Task.Run(delegate{
                        for(int j=0;j<1500;j++)log.Invoke(form,new object[]{service,new string('x',85)+j});
                        log.Invoke(form,new object[]{service,"ERROR last"});
                    });
                    while(!output.Text.Contains("ERROR last"))await Task.Delay(10);
                });
                Console.WriteLine("BENCH heartbeat-ms="+Math.Max(worst,gap.ElapsedMilliseconds)+" chars="+output.TextLength);
                if(output.TextLength>95000 || !output.Text.Contains("1499"))throw new Exception("Log retention");
            }
        }
        var root=Get<TableLayoutPanel>("themeRoot");
        int renders=0;
        root.BackgroundImageChanged+=delegate{if(root.BackgroundImage!=null)renders++;};
        foreach(bool enabled in new[]{false,true}){
            Get<AppSettings>("settings").ShowArtwork=enabled;
            var theme=VisualTheme.Builtins[1].Copy();
            theme.Id=Guid.NewGuid().ToString("N");theme.Wallpaper=ThemeFiles.ImportImage(image);
            Field("applied").SetValue(form,theme);Method("ApplySurface").Invoke(form,null);
            for(int trial=0;trial<3;trial++){
                renders=0;
                await Measure("resize-"+enabled,24,delegate{
                    for(int j=0;j<24;j++){form.Width=990+j*5;Application.DoEvents();}
                    return Task.FromResult(true);
                });
                await Task.Delay(250);
                Console.WriteLine("BENCH renders="+renders);
                if(enabled && (root.BackgroundImage==null || root.BackgroundImage.Size!=root.Size))throw new Exception("Wallpaper size");
            }
        }
    }
    [STAThread] static int Main(string[] args){
        AppDomain.MonitoringIsEnabled=true;
        Application.EnableVisualStyles();
        var cfg=new AppSettings{ManageOllama=false,ManageTavern=false,ManageComfy=false,ManageVpn=false};
        var path=Path.Combine(args[0],"settings.xml");
        ProfileFiles.Setup(path,Path.Combine(args[0],"workflows.xml"),cfg,Workflows.Default(cfg));
        using(form=new MainForm(path)){
            form.UpdateRestart=true;
            int result=1;
            form.Shown+=async delegate{
                try{await Run(args[1]);result=0;}catch(Exception ex){Console.Error.WriteLine(ex);}
                Field("allowClose").SetValue(form,true);form.Close();
            };
            Application.Run(form);
            return result;
        }
    }
}
