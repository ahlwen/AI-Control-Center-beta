using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using System.Threading.Tasks;
using AIControlCenter;

partial class Integration
{
    static object StateValue(RegisteredApp a,string field){
        var obj=((IDictionary)Field("customStates"))[a.Id];return obj.GetType().GetField(field,Hidden).GetValue(obj);
    }
    static void EditTabs(MainForm window,bool confirm,Action<TabManager> edit)
    {
        using(var editor=window.CreateTabManager(owner=>confirm)){
            Exception error=null;
            editor.Shown+=delegate{
                try{edit(editor);}
                catch(Exception ex){error=ex;}
                finally{if(editor.DialogResult==DialogResult.None)editor.DialogResult=DialogResult.Cancel;}
            };
            editor.ShowDialog();
            if(error!=null)throw new Exception("Manage Tabs check failed",error);
        }
    }

    static Button TabAction(Control parent,string text)
    {
        return parent.Controls.Cast<Control>().SelectMany(c=>c.Controls.Cast<Control>())
            .SelectMany(c=>c.Controls.OfType<Button>()).Single(b=>b.Text.Replace("&","")==text);
    }

    static int TabRow(TabManager editor,string id){
        var draft=(Workflows)typeof(TabManager).GetField("draft",Hidden).GetValue(editor);
        int index=Array.FindIndex(draft.ServiceTabs,t=>t.Id==id);
        if(index<0)throw new Exception("Missing management row "+id);
        return index;
    }
    static void CheckTabManager()
    {
        string folder=Directory.CreateDirectory(Path.Combine(dir,"tab editor")).FullName;
        string settings=Path.Combine(folder,"settings.xml"),path=Path.Combine(folder,"workflows.xml");
        var config=new AppSettings();
        var plan=Workflows.Default(config);
        var app=new RegisteredApp{Name=new string('W',95)+" & A",Target=Path.Combine(dir,"WorkflowFixture.exe")};
        plan.Applications.Add(app);
        plan.Active.Members.Add(app.Id);
        var members=plan.Active.Members.ToArray();
        ProfileFiles.Setup(settings,path,config,plan);
        string revision=ProfileFiles.Revision(path);
        var sameName=app.Copy();
        sameName.Id=Guid.NewGuid().ToString("N");
        sameName.Target=Path.Combine(dir,"other.exe");
        var duplicatePlan=plan.Copy();
        duplicatePlan.Applications.Add(sameName);
        duplicatePlan.ServiceTabs=duplicatePlan.ServiceTabs.Concat(new[]{new ServiceTab{Id=Guid.NewGuid().ToString("N")}}).ToArray();
        using(var editor=new TabManager(duplicatePlan,id=>id,next=>{},owner=>false)){
            var available=(ListBox)editor.Controls.Find("AvailableApps",true).Single();
            var order=(CheckedListBox)editor.Controls.Find("TabOrder",true).Single();
            Check(order.Items.Count==6 && available.Items.Count==2 &&
                  available.GetItemText(available.Items[1]).Contains(sameName.Target),
                  "editor skips deleted registrations and distinguishes identical names by target");
        }
        using(var window=new MainForm(settings)){
            var tabs=(TabControl)typeof(MainForm).GetField("tabs",Hidden).GetValue(window);
            var utilities=tabs.TabPages.Cast<TabPage>().Where(p=>p.Name=="").ToArray();
            var settingsPage=utilities.Single(p=>p.Text=="Settings");
            tabs.SelectedTab=settingsPage;
            Check(settingsPage.Controls.Find("ManageTabs",true).Length==1,"Settings exposes Manage Tabs");
            EditTabs(window,false,editor=>{
                var order=(CheckedListBox)editor.Controls.Find("TabOrder",true).Single();
                var apps=(ListBox)editor.Controls.Find("AvailableApps",true).Single();
                Check(order.CheckedItems.Count==4 && order.Items.Count==6 && !TabAction(editor,"Remove tab").Enabled &&
                    !TabAction(editor,"Move up").Enabled,"built-ins start checked and cannot be removed");
                Check(apps.Items.Count==1 && apps.Items[0].ToString()==app.Name && apps.HorizontalScrollbar,
                    "available list preserves long names");
                order.SelectedIndex=TabRow(editor,"ollama");order.SetItemChecked(order.SelectedIndex,false);
                TabAction(editor,"Add tab").PerformClick();
                TabAction(editor,"Cancel").PerformClick();
            });
            Check(ProfileFiles.Revision(path)==revision && tabs.TabPages.ContainsKey("ollama") &&
                  !tabs.TabPages.ContainsKey(app.Id),"cancel leaves profile and dashboard unchanged");
            EditTabs(window,false,editor=>{
                var order=(CheckedListBox)editor.Controls.Find("TabOrder",true).Single();
                order.SelectedIndex=TabRow(editor,"ollama");order.SetItemChecked(order.SelectedIndex,false);
                TabAction(editor,"Move down").PerformClick();
                Check(TabRow(editor,"ollama")==TabRow(editor,"comfy")+1 && !order.GetItemChecked(TabRow(editor,"ollama")) && order.GetItemChecked(TabRow(editor,"comfy")),"visibility follows a reordered tab");
                TabAction(editor,"Add tab").PerformClick();
                Check(!TabAction(editor,"Add tab").Enabled && !TabAction(editor,"Move down").Enabled &&
                    order.GetItemChecked(TabRow(editor,app.Id)) && order.HorizontalExtent>order.Width,"custom tab added once with scrollable name");
                TabAction(editor,"Move up").PerformClick();
                TabAction(editor,"Restore Default Layout").PerformClick();
                Check(order.Items.Count==7 && !order.GetItemChecked(TabRow(editor,"ollama")),"declining reset preserves edits");
                TabAction(editor,"Apply").PerformClick();
            });
            Check(tabs.SelectedTab==settingsPage && tabs.TabPages.Cast<TabPage>().Skip(4).SequenceEqual(utilities) &&
                  tabs.TabPages.Cast<TabPage>().Take(4).Select(p=>p.Name).SequenceEqual(new[]{"comfy","tavern","tailscale",app.Id}),
                  "apply immediately updates visible order while retaining utility pages and selection");
        }
        using(var window=new MainForm(settings)){
            var tabs=(TabControl)typeof(MainForm).GetField("tabs",Hidden).GetValue(window);
            Check(tabs.TabPages.ContainsKey(app.Id) && !tabs.TabPages.ContainsKey("ollama") &&
                  tabs.SelectedTab.Name=="comfy","managed tabs persist across restart");
            EditTabs(window,false,editor=>{
                var order=(CheckedListBox)editor.Controls.Find("TabOrder",true).Single();
                order.SelectedIndex=TabRow(editor,app.Id);
                TabAction(editor,"Remove tab").PerformClick();
                Check(TabAction(editor,"Add tab").Enabled,"removed application is available again");
                TabAction(editor,"Apply").PerformClick();
            });
            var saved=Workflows.ReadFile(path);
            Check(!tabs.TabPages.ContainsKey(app.Id) && saved.Applications.Single().Id==app.Id &&
                  saved.Active.Members.SequenceEqual(members),"removal preserves registration and preset");
            EditTabs(window,true,editor=>{
                TabAction(editor,"Add tab").PerformClick();
                TabAction(editor,"Restore Default Layout").PerformClick();
                TabAction(editor,"Apply").PerformClick();
            });
            saved=Workflows.ReadFile(path);
            Check(saved.ServiceTabs.Take(4).All(t=>t.Visible) && saved.ServiceTabs.Skip(4).All(t=>!t.Visible) && saved.ServiceTabs.Select(t=>t.Id).SequenceEqual(Workflows.BuiltIns)
                  && tabs.TabPages.Cast<TabPage>().Take(4).Select(p=>p.Name).SequenceEqual(new[]{"ollama","comfy","tavern","tailscale"})
                  && saved.Applications.Single().Id==app.Id && saved.Active.Members.SequenceEqual(members),
                  "confirmed reset restores live and persisted defaults without changing presets");
        }
    }

    static void ServiceTabChecks(){
        CheckTabManager();
        string folder=Directory.CreateDirectory(Path.Combine(dir,"tab profile")).FullName;
        string path=Path.Combine(folder,"workflows.xml"), settings=Path.Combine(folder,"settings.xml");
        var legacy=new AppSettings{IncludeOllama=false,IncludeComfy=true};
        var plan=Workflows.Load(path,legacy);
        var defaults=new[]{"ollama","comfy","tavern","tailscale","talemate","risuai"};
        Check(plan.ServiceTabs.Select(t=>t.Id).SequenceEqual(defaults) && plan.ServiceTabs.Take(4).All(t=>t.Visible) && plan.ServiceTabs.Skip(4).All(t=>!t.Visible),
              "fresh layout is independent of startup switches");
        var app=new RegisteredApp{Name="Example",Target=Path.Combine(dir,"WorkflowFixture.exe")};
        plan.Applications.Add(app);
        plan.Active.Members.Add(app.Id);
        var members=plan.Active.Members.ToArray();
        ProfileFiles.Setup(settings,path,legacy,plan);

        // Simulate a v1.11.1 profile with an existing registration and no layout.
        var xml=new System.Xml.XmlDocument();
        xml.Load(path);
        xml.DocumentElement.RemoveChild(xml.SelectSingleNode("/Workflows/ServiceTabs"));
        xml.Save(path);
        string original=File.ReadAllText(path);
        plan=Workflows.Load(path,legacy);
        Check(plan.ServiceTabs.Select(t=>t.Id).SequenceEqual(defaults) && plan.ServiceTabs.Take(4).All(t=>t.Visible) && plan.ServiceTabs.Skip(4).All(t=>!t.Visible)
              && File.ReadAllText(path)==original,"legacy layout defaults without rewriting the profile");
        var draft=plan.Copy();
        draft.ServiceTabs.Single(t=>t.Id=="comfy").Visible=false;
        Check(plan.ServiceTabs.Take(4).All(t=>t.Visible) && plan.ServiceTabs.Skip(4).All(t=>!t.Visible),"draft layout is isolated");
        draft.ServiceTabs=new[]{new ServiceTab{Id=app.Id},draft.ServiceTabs.Single(t=>t.Id=="comfy"),
            new ServiceTab{Id="ollama"},new ServiceTab{Id="tailscale"},new ServiceTab{Id="tavern"}};
        draft.Applications.Single().Name="Renamed";
        draft.Save(path);
        var order=new[]{app.Id,"comfy","ollama","tailscale","tavern","talemate","risuai"};
        plan=Workflows.ReadFile(path);
        Check(plan.ServiceTabs.Select(t=>t.Id).SequenceEqual(order) && !plan.ServiceTabs.Single(t=>t.Id=="comfy").Visible
              && plan.Applications.Single().Id==app.Id && plan.Active.Members.SequenceEqual(members),
              "tab order and visibility survive rename and reload without changing preset order");

        using(var reopened=new MainForm(settings)){
            var pages=(TabControl)typeof(MainForm).GetField("tabs",Hidden).GetValue(reopened);
            Check(pages.SelectedTab.Name==app.Id && pages.SelectedTab.Text=="Renamed" &&
                  pages.TabPages.Cast<TabPage>().Select(t=>t.Text).SequenceEqual(new[]{"Renamed","Ollama",
                      "Tailscale","SillyTavern","Settings","Applications","Updates","Credits"}),
                  "startup renders saved order, hidden built-ins and current registration names");
        }

        foreach(bool personal in new[]{false,true}){
            string archive=Path.Combine(folder,personal?"private.accbackup":"portable.accbackup");
            using(var backup=PortableProfile.Current(folder,personal))backup.Write(archive);
            using(var restored=PortableProfile.Read(archive)){
                Check(restored.Plan.ServiceTabs.Select(t=>t.Id).SequenceEqual(order)
                      && restored.Plan.ServiceTabs.First().Id==restored.Plan.Applications.Single().Id
                      && !restored.Plan.ServiceTabs.Single(t=>t.Id=="comfy").Visible,
                      "backup preserves layout and registration link, private="+personal);
            }
        }
        string destination=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"acc-restore-"+Guid.NewGuid().ToString("N"))).FullName;
        string restoredPath=Path.Combine(destination,"workflows.xml");
        var empty=new AppSettings();
        ProfileFiles.Setup(Path.Combine(destination,"settings.xml"),restoredPath,empty,Workflows.Default(empty));
        File.Copy(Path.Combine(folder,"portable.accbackup"),Path.Combine(destination,PortableProfile.Pending));
        PortableProfile.Finish(destination,false);
        var applied=Workflows.ReadFile(restoredPath);
        Check(applied.ServiceTabs.Select(t=>t.Id).SequenceEqual(order) && applied.Applications.Single().Id==app.Id
              && !applied.ServiceTabs.Single(t=>t.Id=="comfy").Visible,"restore applies layout to another profile");

        plan.ResetServiceTabs();
        plan.Save(path);
        plan=Workflows.ReadFile(path);
        Check(plan.ServiceTabs.Select(t=>t.Id).SequenceEqual(defaults) && plan.ServiceTabs.Take(4).All(t=>t.Visible) && plan.ServiceTabs.Skip(4).All(t=>!t.Visible)
              && plan.Active.Members.SequenceEqual(members) && plan.Applications.Single().Id==app.Id,
              "persisted reset preserves registrations and presets");
        File.WriteAllText(path,"<broken");
        bool reviewed;
        Check(ProfileFiles.Review(settings,message=>true,out reviewed) && reviewed
              && Workflows.ReadFile(path).ServiceTabs.Select(t=>t.Id).SequenceEqual(order),
              "profile recovery restores previous layout");

        xml.Load(path);
        xml.SelectSingleNode("/Workflows/ServiceTabs").InnerXml=
            "<Tab Id='comfy' Visible='false'/><Tab Id='comfy'/><Tab/><Tab Id='unknown'/>"+
            "<Tab Id='"+Guid.NewGuid().ToString("N")+"'/><Tab Id='"+app.Id+"'/>";
        xml.Save(path);
        plan=Workflows.ReadFile(path);
        Check(plan.ServiceTabs.Select(t=>t.Id).SequenceEqual(new[]{"comfy",app.Id,"ollama","tavern","tailscale","talemate","risuai"})
              && !plan.ServiceTabs.First().Visible && plan.ServiceTabs.Skip(1).Take(4).All(t=>t.Visible) && plan.ServiceTabs.Skip(5).All(t=>!t.Visible),
              "drop duplicate and stale references and append missing built-ins");
        plan.Applications.Clear();
        plan.Active.Members.Remove(app.Id);
        foreach(var tab in plan.ServiceTabs)tab.Visible=false;
        plan.Save(path);
        plan=Workflows.ReadFile(path);
        Check(plan.ServiceTabs.Length==6 && plan.ServiceTabs.All(t=>!t.Visible && t.Id!=app.Id)
              && plan.Active.Members.Contains("comfy"),"deletion prunes the custom tab and all-hidden layout stays valid");
    }

    static async Task WorkflowChecks(){
        ServiceTabChecks();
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
            Check(!form.CanChangeRegistration(a),"owned process blocks edit and removal");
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
                if(ext==".cmd"){
                    var withTab=draft.Copy();
                    withTab.Applications.Add(batch);
                    withTab.ServiceTabs=new[]{new ServiceTab{Id=batch.Id}};
                    bind.Invoke(form,new object[]{withTab});
                    await Call("RefreshCustom");
                    var page=((TabControl)Field("tabs")).TabPages[batch.Id];
                    var start=page.Controls.Find("CustomStart",true).Single();
                    Check(start.Enabled,"custom tab ready before script launch");
                    typeof(Button).GetMethod("OnClick",Hidden).Invoke(start,new object[]{EventArgs.Empty});
                    for(int wait=0;wait<100 && (bool)Field("busy");wait++)await Task.Delay(50);
                    Check(!(bool)Field("busy") && !start.Enabled && (bool)StateValue(batch,"Sent"),
                          "tab launch updates shared launch guard");
                }else await Call("StartCustom",batch);
                await Call("StartCustom",batch);
                for(int i=0;i<40 && !File.Exists(result);i++)await Task.Delay(100);
                Check(File.ReadAllText(result).Trim()=="hello world" && (bool)StateValue(batch,"Sent"),"launch-only guard and safe argument delivery "+ext);
                var launcher=(Process)StateValue(batch,"Owned");
                if(launcher!=null)Check(launcher.WaitForExit(5000),"script launcher exits");
                await Call("ObserveCustom",batch);
                Check(StateValue(batch,"Requested")==null && !form.CanChangeRegistration(batch),"automatic script guarded after exit");
                form.ResetLaunchGuard(batch);
                Check(form.CanChangeRegistration(batch) && (bool)StateValue(batch,"CanStart"),"reset permits edit and removal");
                batch.Detect=false;batch.Mode=MonitorMode.LaunchOnly;
                await Call("StartCustom",batch);
                launcher=(Process)StateValue(batch,"Owned");
                Check(launcher!=null && launcher.WaitForExit(5000),"unguarded launch succeeds");
                await Call("ObserveCustom",batch);
                Check(form.CanChangeRegistration(batch) && (bool)StateValue(batch,"CanStart"),"unguarded registration editable after exit");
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
