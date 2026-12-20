using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace AIControlCenter
{
    public partial class MainForm
    {
        readonly Dictionary<string,TabPage> builtInPages=new Dictionary<string,TabPage>();
        readonly Dictionary<string,ApplicationPage> customPages=new Dictionary<string,ApplicationPage>();
        TabPage[] utilityPages;
        bool layoutLoaded;
        readonly ComboBox tabPicker=new ArcaneComboBox {
            Dock=DockStyle.Fill, DropDownStyle=ComboBoxStyle.DropDownList, DisplayMember="Text",
            AccessibleName="Go to tab", Visible=false
        };

        void BuildServicePages(){
            // Lifecycle and dashboard code use these controls even when the page is hidden.
            foreach(var service in services.Values)builtInPages.Add(service.Key,AddServiceTab(service));
            AddVpnTab();
            builtInPages.Add("tailscale",vpnPage);
            builtInPages.Add("risuai",AddRisuTab());
            foreach(var entry in builtInPages)entry.Value.Name=entry.Key;
            Disposed+=delegate{
                foreach(var page in builtInPages.Values)if(!page.IsDisposed)page.Dispose();
            };
            tabs.ShowToolTips=true;
            tabs.SizeChanged+=delegate{UpdateTabOverflow();};
            tabs.SelectedIndexChanged+=delegate{tabPicker.SelectedItem=tabs.SelectedTab;};
            tabPicker.SelectionChangeCommitted+=delegate{
                var page=tabPicker.SelectedItem as TabPage;
                if(page!=null && tabs.TabPages.Contains(page))tabs.SelectedTab=page;
            };
        }

        void UpdateTabOverflow(){
            tabPicker.Visible=tabs.TabCount*tabs.ItemSize.Width+8>tabs.ClientSize.Width;
        }

        sealed class ApplicationPage : TabPage
        {
            internal RegisteredApp App;
            internal readonly Label Status=new Label{AutoSize=true,UseMnemonic=false,MaximumSize=new Size(720,0)};
            internal readonly Button Start=WorkflowEditor.Button("Start");
            internal readonly Button Stop=WorkflowEditor.Button("Stop");
            internal readonly Button Reset=WorkflowEditor.Button("Reset launch guard");
            readonly Label title=ArcaneTheme.Heading("");
            readonly Label mode=new Label{AutoSize=true};

            internal ApplicationPage(MainForm owner,string id){
                Name=id;
                Start.Name="CustomStart";Stop.Name="CustomStop";Reset.Name="CustomReset";Status.Name="CustomStatus";
                title.UseMnemonic=false;
                var content=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,
                    AutoScroll=true,WrapContents=false,Padding=new Padding(16)};
                var actions=new FlowLayoutPanel{AutoSize=true,WrapContents=false};
                actions.Controls.AddRange(new Control[]{Start,Stop,Reset});
                content.Controls.AddRange(new Control[]{title,mode,actions,Status});
                Controls.Add(content);
                owner.WireAppActions(Start,Stop,Reset,()=>App);
            }

            internal void Bind(RegisteredApp app){
                App=app;
                Text=ToolTipText=title.Text=app.Name;
                mode.Text=app.LaunchOnly?"Launch only":app.Mode==MonitorMode.ProcessAndPort?"Process and port":
                    app.Mode==MonitorMode.Port?"Port":"Process";
                Stop.Visible=app.AllowClose && !app.Script && !app.LaunchOnly && !SharedRuntime(app.Target);
            }
        }

        void RenderServiceTabs(){
            var selected=layoutLoaded?tabs.SelectedTab:null;
            var apps=workflows.Applications.ToDictionary(a=>a.Id);
            var pages=new List<TabPage>();
            var visible=new HashSet<string>();
            foreach(var preference in workflows.ServiceTabs){
                if(!preference.Visible || !visible.Add(preference.Id))continue;
                TabPage page;
                if(builtInPages.TryGetValue(preference.Id,out page)){
                    pages.Add(page);
                    continue;
                }
                RegisteredApp app;
                if(!apps.TryGetValue(preference.Id,out app))continue;
                ApplicationPage view;
                if(!customPages.TryGetValue(app.Id,out view)){
                    view=new ApplicationPage(this,app.Id);
                    customPages.Add(app.Id,view);
                }
                view.Bind(app);
                pages.Add(view);
            }
            pages.AddRange(utilityPages);
            if(!tabs.TabPages.Cast<TabPage>().SequenceEqual(pages)){
                tabs.SuspendLayout();
                try{
                    tabs.TabPages.Clear();
                    tabs.TabPages.AddRange(pages.ToArray());
                    foreach(var page in pages)ArcaneTheme.Apply(page);
                }finally{tabs.ResumeLayout();}
            }
            tabs.SelectedTab=selected!=null && pages.Contains(selected)?selected:pages.First();
            layoutLoaded=true;
            foreach(var id in customPages.Keys.Where(id=>!visible.Contains(id) || !apps.ContainsKey(id)).ToArray()){
                customPages[id].Dispose();
                customPages.Remove(id);
            }
            tabPicker.BeginUpdate();
            try{
                tabPicker.Items.Clear();
                tabPicker.Items.AddRange(pages.ToArray());
                tabPicker.SelectedItem=tabs.SelectedTab;
            }finally{tabPicker.EndUpdate();}
            UpdateTabOverflow();
        }
    }
}
