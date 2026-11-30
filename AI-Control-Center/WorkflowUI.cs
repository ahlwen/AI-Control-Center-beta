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
            next.Save(WorkflowPath);workflows=next;BindWorkflows();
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
                foreach(var entry in switches)entry.Value.Checked=workflows.Active.Members.Contains(entry.Key); settings.IncludeOllama=switches["ollama"].Checked;settings.IncludeTavern=switches["tavern"].Checked;settings.IncludeComfy=switches["comfy"].Checked;settings.IncludeTailscale=switches["tailscale"].Checked;
                appList.Items.Clear();appList.Items.AddRange(workflows.Applications.ToArray());
                if(appList.Items.Count>0)appList.SelectedItem=workflows.Applications.FirstOrDefault(a=>a.Id==selected)??workflows.Applications[0];
            }finally{binding=false;restoringSwitch=false;}
            if(allStop!=null && tabs.TabCount>=5)ControlsForState();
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
                    if(action=="Duplicate")added.Members.AddRange(p.Members);p=added;next.Presets.Add(p);next.ActiveId=p.Id;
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
            appStart.Click+=async delegate{var a=appList.SelectedItem as RegisteredApp;if(a!=null)await Run(async delegate{await StartCustom(a);await RefreshCustom();});};
            appStop.Click+=async delegate{var a=appList.SelectedItem as RegisteredApp;if(a!=null && ConfirmStop(a.Name))await Run(async delegate{if(!await CloseCustom(a))MessageBox.Show(this,Runtime(a).Status,Text);await RefreshCustom();});};
            appReset.Click+=delegate{var a=appList.SelectedItem as RegisteredApp;if(a==null || busy)return;
                if(MessageBox.Show(this,"Confirm that the launched application has exited. Reset its launch guard?",Text,MessageBoxButtons.YesNo)==DialogResult.Yes){
                    var s=Runtime(a);s.Sent=false;s.CanStart=true;UpdateAppControls();}};
            BindWorkflows();
        }
        void ManageApp(string action){
            var next=workflows.Copy();var selected=appList.SelectedItem as RegisteredApp;
            var a=action=="Register"?new RegisteredApp():selected==null?null:next.Applications.First(x=>x.Id==selected.Id);
            if(a==null)return;
            var state=Runtime(a);
            if(Alive(state.Owned) || state.Requested.HasValue || state.Sent && a.LaunchOnly)throw new IOException("Wait for the owned process to exit and clear any launch guard before changing this registration.");
            if(action=="Remove"){
                if(MessageBox.Show(this,"Remove "+a.Name+" from all presets?",Text,MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
                next.Applications.Remove(a);foreach(var p in next.Presets)p.Members.Remove(a.Id);
            }else{
                if(!WorkflowEditor.Application(this,a))return;
                if(next.Applications.Any(other=>other.Id!=a.Id && SamePath(other.Target,a.Target)))throw new IOException("This target is already registered.");
                if(action=="Register")next.Applications.Add(a);
            }
            SaveWorkflows(next);customStates.Remove(a.Id);
        }
        void UpdateAppControls(){
            var app=appList.SelectedItem as RegisteredApp;var state=app==null?null:Runtime(app);
            bool enabled=initialized && !busy && !exitRequested;
            appStatus.Text=state==null?"Register a local application to use it in presets.":state.Status;
            appStart.Enabled=enabled && state!=null && state.CanStart;appStop.Enabled=enabled && state!=null && state.CanClose;
            appReset.Visible=app!=null && app.LaunchOnly && app.Detect;appReset.Enabled=enabled && state!=null && state.Sent && !Alive(state.Owned);
        }
    }
}
