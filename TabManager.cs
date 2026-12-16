using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace AIControlCenter
{
    public partial class MainForm
    {
        void AddTabManagement(TableLayoutPanel grid)
        {
            var manage=MakeButton("Manage Tabs…",ButtonRole.Secondary,185);
            manage.Name="ManageTabs";
            manage.Click+=delegate {
                EditWorkflow(delegate {
                    using(var editor=CreateTabManager(owner=>MessageBox.Show(owner,
                        "Show all four built-in services in their original order and remove custom tabs? "+
                        "Registrations and presets will stay unchanged. Choose Apply to save.",
                        "Restore Default Layout",MessageBoxButtons.YesNo,MessageBoxIcon.Question,
                        MessageBoxDefaultButton.Button2)==DialogResult.Yes))
                        editor.ShowDialog(this);
                });
            };
            int row=grid.RowCount++;
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            grid.Controls.Add(manage,0,row);
            grid.Controls.Add(new Label{Text="Choose and arrange service tabs on the dashboard.",
                AutoSize=true,Anchor=AnchorStyles.Left},1,row);
        }

        internal TabManager CreateTabManager(Func<IWin32Window,bool> confirmReset)
        {
            return new TabManager(workflows,MemberName,SaveWorkflows,confirmReset);
        }
    }

    internal sealed class TabManager : Form
    {
        readonly Workflows draft;
        readonly Dictionary<string,string> captions=new Dictionary<string,string>();
        readonly CheckedListBox order=new CheckedListBox {
            Name="TabOrder",AccessibleName="Service tabs in display order",CheckOnClick=false,
            Dock=DockStyle.Fill,IntegralHeight=false,HorizontalScrollbar=true
        };
        readonly ListBox available=new ListBox {
            Name="AvailableApps",AccessibleName="Registered applications without a tab",
            Dock=DockStyle.Fill,IntegralHeight=false,HorizontalScrollbar=true
        };
        readonly Button up=WorkflowEditor.Button("Move &up"),down=WorkflowEditor.Button("Move &down"),
            remove=WorkflowEditor.Button("&Remove tab"),add=WorkflowEditor.Button("&Add tab");
        readonly Label empty=new Label{AutoSize=true,Anchor=AnchorStyles.Left};
        bool refreshing;

        internal TabManager(Workflows current,Func<string,string> displayName,Action<Workflows> save,
                            Func<IWin32Window,bool> confirmReset)
        {
            draft=current.Copy();
            draft.Validate();
            foreach(string id in Workflows.BuiltIns)captions[id]=displayName(id);
            foreach(var group in draft.Applications.GroupBy(a=>a.Name,StringComparer.OrdinalIgnoreCase)){
                bool duplicate=group.Count()>1;
                foreach(var app in group)captions[app.Id]=duplicate?app.Name+"  —  "+app.Target:app.Name;
            }
            Text="Manage Tabs";Icon=Branding.ApplicationIcon;StartPosition=FormStartPosition.CenterParent;
            Font=new Font("Segoe UI",9);AutoScaleMode=AutoScaleMode.Font;
            MinimumSize=new Size(560,480);Size=new Size(690,595);ShowInTaskbar=false;
            var grid=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(14),ColumnCount=1,RowCount=8};
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            for(int i=0;i<8;i++)grid.RowStyles.Add(i==2 || i==5
                ?new RowStyle(SizeType.Percent,i==2?60:40):new RowStyle(SizeType.AutoSize));
            Controls.Add(grid);
            grid.Controls.Add(ArcaneTheme.Heading("Service tabs"),0,0);
            grid.Controls.Add(new Label{AutoSize=true,Text="Select a tab and press Space to show or hide it. Services and presets stay unchanged."},0,1);
            grid.Controls.Add(order,0,2);
            grid.Controls.Add(Bar(up,down,remove),0,3);
            grid.Controls.Add(ArcaneTheme.Heading("Available applications"),0,4);
            grid.Controls.Add(available,0,5);
            grid.Controls.Add(Bar(add,empty),0,6);

            var restore=WorkflowEditor.Button("Restore Default &Layout");
            var apply=WorkflowEditor.Button("Apply");
            ((ArcaneButton)apply).SetRole(ButtonRole.Primary);
            var cancel=WorkflowEditor.Button("Cancel");
            AcceptButton=apply;CancelButton=cancel;cancel.DialogResult=DialogResult.Cancel;
            var footer=Bar(cancel,apply,restore);
            footer.FlowDirection=FlowDirection.RightToLeft;
            grid.Controls.Add(footer,0,7);
            order.ItemCheck+=delegate(object sender,ItemCheckEventArgs e){
                if(!refreshing)draft.ServiceTabs[e.Index].Visible=e.NewValue==CheckState.Checked;
            };
            order.SelectedIndexChanged+=delegate{if(!refreshing)UpdateActions();};
            available.SelectedIndexChanged+=delegate{if(!refreshing)UpdateActions();};
            up.Click+=delegate{MoveTab(-1);};
            down.Click+=delegate{MoveTab(1);};
            add.Click+=delegate{
                var app=available.SelectedItem as RegisteredApp;
                if(app==null)return;
                draft.ServiceTabs=draft.ServiceTabs.Concat(new[]{new ServiceTab{Id=app.Id}}).ToArray();
                RefreshLists(draft.ServiceTabs.Length-1);
                order.Focus();
            };
            remove.Click+=delegate{
                int index=order.SelectedIndex;
                if(index<0 || Workflows.BuiltIns.Contains(draft.ServiceTabs[index].Id))return;
                string id=draft.ServiceTabs[index].Id;
                draft.ServiceTabs=draft.ServiceTabs.Where(t=>t.Id!=id).ToArray();
                RefreshLists(index);
                available.SelectedItem=draft.Applications.Single(a=>a.Id==id);
                order.Focus();
            };
            restore.Click+=delegate{
                if(!confirmReset(this))return;
                draft.ResetServiceTabs();
                RefreshLists(0);
            };
            apply.Click+=delegate{
                try{save(draft);DialogResult=DialogResult.OK;}
                catch(OperationCanceledException){}
                catch(Exception ex){MessageBox.Show(this,ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);}
            };
            // Names can repeat. Keep selection bound to the registration, even for identical captions.
            available.FormattingEnabled=true;
            available.Format+=delegate(object sender,ListControlConvertEventArgs e){
                var app=e.ListItem as RegisteredApp;
                if(app!=null)e.Value=captions[app.Id];
            };
            ArcaneTheme.Apply(this);
            RefreshLists(0);
        }

        static FlowLayoutPanel Bar(params Control[] controls)
        {
            var bar=new FlowLayoutPanel{AutoSize=true,Dock=DockStyle.Fill,Margin=Padding.Empty};
            bar.Controls.AddRange(controls);
            return bar;
        }

        void MoveTab(int step)
        {
            int from=order.SelectedIndex,to=from+step;
            var tabs=draft.ServiceTabs;
            if(from<0 || to<0 || to>=tabs.Length)return;
            var item=tabs[from];tabs[from]=tabs[to];tabs[to]=item;
            RefreshLists(to);
        }

        void RefreshLists(int selection)
        {
            refreshing=true;
            order.BeginUpdate();available.BeginUpdate();
            try {
                order.Items.Clear();available.Items.Clear();
                var included=new HashSet<string>();
                int width=0;
                foreach(var tab in draft.ServiceTabs){
                    included.Add(tab.Id);
                    string caption=captions[tab.Id]+(Workflows.BuiltIns.Contains(tab.Id)?"":"  (application)");
                    order.Items.Add(caption,tab.Visible);
                    width=Math.Max(width,TextRenderer.MeasureText(caption,order.Font).Width+32);
                }
                order.HorizontalExtent=width;
                order.SelectedIndex=Math.Min(selection,order.Items.Count-1);
                foreach(var app in draft.Applications)if(!included.Contains(app.Id))available.Items.Add(app);
                if(available.Items.Count>0)available.SelectedIndex=0;
                empty.Text=draft.Applications.Count==0?"Register an application on the Applications page.":
                    available.Items.Count==0?"All registered applications have tabs.":"";
            }finally{
                order.EndUpdate();available.EndUpdate();refreshing=false;
            }
            UpdateActions();
        }

        void UpdateActions()
        {
            int i=order.SelectedIndex;
            up.Enabled=i>0;
            down.Enabled=i>=0 && i<draft.ServiceTabs.Length-1;
            remove.Enabled=i>=0 && !Workflows.BuiltIns.Contains(draft.ServiceTabs[i].Id);
            add.Enabled=available.SelectedItem!=null;
        }
    }
}
