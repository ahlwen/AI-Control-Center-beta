using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace AIControlCenter
{
    public partial class MainForm
    {
        Workflows workflows;
        string WorkflowPath {get{return Path.Combine(Path.GetDirectoryName(settingsPath),"workflows.xml");}}
        readonly ComboBox presetPicker=new ArcaneComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Width=145,AccessibleName="Active startup preset"};
        readonly ListBox appList=new ListBox{Dock=DockStyle.Fill,AccessibleName="Registered applications"};
        readonly Label appStatus=new Label{AutoSize=true,MaximumSize=new Size(720,0)};
        readonly Button appStart=WorkflowEditor.Button("Start"),appStop=WorkflowEditor.Button("Stop"),appReset=WorkflowEditor.Button("Reset launch guard");
        Button presetTools;
        bool binding;
        void SaveWorkflows(Workflows next){
            if(!ConfirmRemovedRules(next))throw new OperationCanceledException("Membership change cancelled.");
            next.Save(WorkflowPath);CancelBackground();workflows=next;BindWorkflows();
        }
        string MemberName(string id){
            if(id=="talemate")return "Talemate";if(id=="risuai")return "RisuAI";
            if(services.ContainsKey(id))return services[id].Name;
            if(id=="tailscale")return "Tailscale";
            var app=workflows.Applications.FirstOrDefault(a=>a.Id==id);return app==null?id:app.Name;
        }
        bool ConfirmRemovedRules(Workflows next){
            var affected=next.Presets.SelectMany(p=>p.Dependencies.Where(d=>!p.Members.Contains(d.Prerequisite) || !p.Members.Contains(d.Dependent))
                .Select(d=>new{Preset=p,Rule=d})).ToArray();
            foreach(var item in affected){
                var old=workflows.Presets.FirstOrDefault(p=>p.Id==item.Preset.Id);
                if(old==null || !old.Dependencies.Any(d=>d.Prerequisite==item.Rule.Prerequisite && d.Dependent==item.Rule.Dependent))
                    throw new InvalidDataException("Select both members before adding a dependency.");
            }
            if(affected.Length==0)return true;
            string lines=String.Join(Environment.NewLine,affected.Select(a=>a.Preset.Name+": "+MemberName(a.Rule.Dependent)+" waits for "+MemberName(a.Rule.Prerequisite)));
            if(MessageBox.Show(this,"Removing members also removes these rules:\n"+lines,Text,MessageBoxButtons.OKCancel)!=DialogResult.OK)return false;
            foreach(var item in affected)item.Preset.Dependencies.Remove(item.Rule);
            return true;
        }
        void EditWorkflow(Action change){
            if(busy || exitRequested)return;
            try{change();}catch(Exception ex){MessageBox.Show(this,ex.Message,Text);}
        }
        void BindWorkflows(){
            binding=true;restoringSwitch=true;
            try{
                string selected=appList.SelectedItem==null?null:((RegisteredApp)appList.SelectedItem).Id;
                presetPicker.Items.Clear();presetPicker.Items.AddRange(workflows.Presets.ToArray());presetPicker.SelectedItem=workflows.Active;
                foreach(var member in LegacyMember.Dashboard){
                    bool included=workflows.Active.Members.Contains(member.Key);
                    switches[member.Key].Checked=included;member.Set(settings,included);
                }
                appList.Items.Clear();appList.Items.AddRange(workflows.Applications.ToArray());
                if(appList.Items.Count>0)appList.SelectedItem=workflows.Applications.FirstOrDefault(a=>a.Id==selected)??workflows.Applications[0];
            }finally{binding=false;restoringSwitch=false;}
            if(utilityPages!=null)RenderServiceTabs();
            if(allStop!=null && settingsPage!=null)ControlsForState();
        }
        void AddPresetControls(FlowLayoutPanel bar){
            presetPicker.Margin=new Padding(0,6,8,0);bar.Controls.Add(presetPicker);bar.Controls.SetChildIndex(presetPicker,0);
            presetPicker.SelectedIndexChanged+=delegate{
                if(binding || presetPicker.SelectedItem==null)return;
                var id=((StartupPreset)presetPicker.SelectedItem).Id;
                EditWorkflow(delegate{var next=workflows.Copy();next.ActiveId=id;try{SaveWorkflows(next);}finally{BindWorkflows();}});
            };
            presetTools=MakeButton("Manage presets",ButtonRole.Secondary,118);bar.Controls.Add(presetTools);
            var menu=ArcaneTheme.CreateMenu();
            presetTools.Disposed+=delegate{menu.Dispose();};
            foreach(string command in new[]{"New","Edit / rename","Duplicate","Delete","Select default"}){
                string action=command;menu.Items.Add(action,null,delegate{EditWorkflow(()=>ManagePreset(action));});
            }
            presetTools.Click+=delegate{menu.Show(presetTools,0,presetTools.Height);};
        }
        void ManagePreset(string action){
            var next=workflows.Copy();var p=next.Active;
            if(action=="Select default"){next.ActiveId=next.DefaultId;}
            else if(action=="Delete"){
                if(next.Presets.Count==1)throw new IOException("Keep at least one preset.");
                if(MessageBox.Show(this,"Delete preset "+p.Name+"?",Text,MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
                next.Presets.Remove(p);if(next.DefaultId==p.Id)next.DefaultId=next.Presets[0].Id;next.ActiveId=next.DefaultId;
            }else{
                if(action=="New" || action=="Duplicate"){
                    var added=new StartupPreset{Name=action=="New"?"New preset":p.Name+" copy"};
                    if(action=="Duplicate"){added.Members.AddRange(p.Members);added.Dependencies=p.Dependencies.Select(d=>d.Copy()).ToList();}p=added;next.Presets.Add(p);next.ActiveId=p.Id;
                }
                if(!WorkflowEditor.Preset(this,next,p))return;
            }
            SaveWorkflows(next);
        }
        void AddApplicationsTab(){
            var page=new TabPage("Applications");tabs.TabPages.Add(page);
            var grid=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(16),ColumnCount=1,RowCount=4};
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));grid.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));page.Controls.Add(grid);
            grid.Controls.Add(ArcaneTheme.Heading("Custom applications"),0,0);grid.Controls.Add(appList,0,1);
            appList.BackColor=ArcaneTheme.Panel;appList.ForeColor=ArcaneTheme.Text;
            var bar=new FlowLayoutPanel{AutoSize=true,Dock=DockStyle.Fill};grid.Controls.Add(bar,0,2);grid.Controls.Add(appStatus,0,3);
            foreach(string label in new[]{"Register","Edit","Remove"}){
                string action=label;var b=WorkflowEditor.Button(label);bar.Controls.Add(b);b.Click+=delegate{EditWorkflow(()=>ManageApp(action));};
            }
            bar.Controls.AddRange(new Control[]{appStart,appStop,appReset});
            appList.SelectedIndexChanged+=delegate{if(!binding)UpdateAppControls();};
            WireAppActions(appStart,appStop,appReset,()=>appList.SelectedItem as RegisteredApp);
        }
        void WireAppActions(Button start,Button stop,Button reset,Func<RegisteredApp> current){
            start.Click+=async delegate{var a=current();if(a!=null)await Run(async delegate{await StartCustom(a);await RefreshCustom();});};
            stop.Click+=async delegate{var a=current();if(a!=null && ConfirmStop(a.Name))await Run(async delegate{if(!await CloseCustom(a))MessageBox.Show(this,Runtime(a).Status,Text);await RefreshCustom();});};
            reset.Click+=delegate{var a=current();if(a==null || busy)return;
                if(MessageBox.Show(this,"Confirm that the launched application has exited. Reset its launch guard?",Text,MessageBoxButtons.YesNo)==DialogResult.Yes){
                    ResetLaunchGuard(a);UpdateAppControls();}};
        }
        internal void ResetLaunchGuard(RegisteredApp app){
            var state=Runtime(app);
            if(!app.LaunchOnly || Alive(state.Owned))return;
            state.Sent=false;state.CanStart=true;
        }
        internal bool CanChangeRegistration(RegisteredApp app){
            var state=Runtime(app);
            return !Alive(state.Owned) && !state.Requested.HasValue && !(app.LaunchOnly && app.Detect && state.Sent);
        }
        void ManageApp(string action){
            var next=workflows.Copy();var selected=appList.SelectedItem as RegisteredApp;
            var a=action=="Register"?new RegisteredApp():selected==null?null:next.Applications.First(x=>x.Id==selected.Id);
            if(a==null)return;
            if(!CanChangeRegistration(a))throw new IOException("Wait for the owned process to exit and clear any launch guard before changing this registration.");
            if(action=="Remove"){
                if(MessageBox.Show(this,"Remove "+a.Name+" from all presets?",Text,MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
                next.Applications.Remove(a);foreach(var p in next.Presets)p.Members.Remove(a.Id);
            }else{
                if(!WorkflowEditor.Application(this,a))return;
                if(next.Applications.Any(other=>other.Id!=a.Id && SamePath(other.Target,a.Target)))throw new IOException("This target is already registered.");
                if(action=="Register")next.Applications.Add(a);
            }
            SaveWorkflows(next);customStates.Remove(a.Id);ControlsForState();
        }
        void UpdateAppControls(){
            SetAppControls(appList.SelectedItem as RegisteredApp,appStatus,appStart,appStop,appReset);
            foreach(var view in customPages.Values)
                SetAppControls(view.App,view.Status,view.Start,view.Stop,view.Reset);
        }
        void SetAppControls(RegisteredApp app,Label status,Button start,Button stop,Button reset){
            var state=app==null?null:Runtime(app);
            bool enabled=initialized && !busy && !exitRequested;
            status.Text=state==null?"Register a local application to use it in presets.":state.Status+"  "+state.Evidence;
            start.Enabled=enabled && state!=null && state.CanStart;stop.Enabled=enabled && state!=null && state.CanClose;
            reset.Visible=app!=null && app.LaunchOnly && app.Detect;reset.Enabled=enabled && state!=null && state.Sent && !Alive(state.Owned);
        }
    }
}
