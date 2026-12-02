using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace AIControlCenter
{
    internal sealed class WorkflowEditor : Form
    {
        readonly TableLayoutPanel fields=new TableLayoutPanel{Dock=DockStyle.Top,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,ColumnCount=2};
        readonly FlowLayoutPanel footer=new FlowLayoutPanel{AutoSize=true,Dock=DockStyle.Bottom,FlowDirection=FlowDirection.RightToLeft};
        readonly List<Control> advanced=new List<Control>();
        internal WorkflowEditor(string title){
            Text=title;Icon=Branding.ApplicationIcon;Font=new Font("Segoe UI",9);StartPosition=FormStartPosition.CenterParent;
            MinimumSize=new Size(460,360);Size=new Size(600,530);AutoScaleMode=AutoScaleMode.Font;
            var scroll=new Panel{Dock=DockStyle.Fill,AutoScroll=true,Padding=new Padding(12)};
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            scroll.Controls.Add(fields);Controls.Add(scroll);Controls.Add(footer);
            var cancel=Button("Cancel");cancel.DialogResult=DialogResult.Cancel;CancelButton=cancel;footer.Controls.Add(cancel);
        }
        internal static Button Button(string text){var b=new ArcaneButton{Text=text,AutoSize=true,MinimumSize=new Size(72,30)};b.SetRole(ButtonRole.Secondary);return b;}
        void Row(string label,Control control,bool extra){
            int r=fields.RowCount++;fields.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var caption=new Label{Text=label,AutoSize=true,Anchor=AnchorStyles.Left};control.Dock=DockStyle.Top;control.AccessibleName=label;
            fields.Controls.Add(caption,0,r);fields.Controls.Add(control,1,r);
            if(extra){advanced.Add(caption);advanced.Add(control);}
        }
        TextBox Input(string label,string value,bool extra){
            var box=new ArcaneTextBox{Text=value};Row(label,box,extra);return box;
        }
        NumericUpDown Number(string label,int value,int low,int high){
            var box=new NumericUpDown{Minimum=low,Maximum=high,Value=value};Row(label,box,true);return box;
        }
        void Commit(Action commit){
            var save=Button("Save");AcceptButton=save;footer.Controls.Add(save);
            save.Click+=delegate{try{commit();DialogResult=DialogResult.OK;}catch(Exception ex){MessageBox.Show(this,ex.Message,Text);}};
            ArcaneTheme.Apply(this);
        }
        internal static bool Application(IWin32Window owner,RegisteredApp app){
            using(var editor=new WorkflowEditor("Custom application")){
                var name=editor.Input("Name",app.Name,false);
                var target=editor.Input("Program or script",app.Target,false);
                var browse=Button("Browse…");editor.Row("Local file",browse,false);
                Action<string> applyShortcut=null;
                browse.Click+=delegate{using(var file=new OpenFileDialog{Filter="Windows programs, scripts and shortcuts|*.exe;*.bat;*.cmd;*.lnk",CheckFileExists=true}){
                    if(file.ShowDialog(editor)==DialogResult.OK){if(file.FileName.EndsWith(".lnk",StringComparison.OrdinalIgnoreCase)){try{applyShortcut(file.FileName);}catch(Exception ex){MessageBox.Show(editor,ex.GetBaseException().Message,editor.Text);return;}}else target.Text=file.FileName;if(name.Text=="")name.Text=Path.GetFileNameWithoutExtension(file.FileName);}
                }};
                var detect=new CheckBox{Text="Detect existing instance when supported",Checked=app.Detect,AutoSize=true};editor.Row("Duplicate protection",detect,false);
                var note=new Label{Text="Scripts default to launch only. External launchers and detached children may be invisible. Port-only status identifies a listener, not its owner.",AutoSize=true,MaximumSize=new Size(350,0)};
                editor.Row("Monitoring",note,false);
                var toggle=new CheckBox{Text="Show advanced options",AutoSize=true};editor.Row("Configuration",toggle,false);
                var dir=editor.Input("Working directory",app.Directory,true);var args=editor.Input("Arguments",app.Arguments,true);
                applyShortcut=delegate(string shortcut){
                    var shortcutApp=RegisteredApp.FromShortcut(shortcut);
                    target.Text=shortcutApp.Target;dir.Text=shortcutApp.Directory;args.Text=shortcutApp.Arguments;toggle.Checked=true;
                };
                var mode=new ArcaneComboBox{DropDownStyle=ComboBoxStyle.DropDownList};foreach(MonitorMode option in Enum.GetValues(typeof(MonitorMode)))mode.Items.Add(option);mode.SelectedItem=app.Mode;editor.Row("Monitoring method",mode,true);
                var identity=editor.Input("Process executable path",app.ProcessPath,true);
                var port=editor.Number("Local port",app.Port,0,65535);var health=editor.Input("HTTP path (optional)",app.HealthPath,true);
                var timeout=editor.Number("Startup timeout (s)",app.Timeout,2,900);var delay=editor.Number("Delay after preset launch (s)",app.Delay,0,120);
                var close=new CheckBox{Text="Allow closing a window started here",Checked=app.AllowClose,AutoSize=true};editor.Row("Shutdown",close,true);
                toggle.CheckedChanged+=delegate{foreach(var c in editor.advanced)c.Visible=toggle.Checked;};
                editor.Commit(delegate{
                    app.Name=name.Text.Trim();app.Target=target.Text.Trim();app.Directory=dir.Text.Trim();app.Arguments=args.Text;
                    app.Mode=(MonitorMode)mode.SelectedItem;app.ProcessPath=identity.Text.Trim();app.Port=(int)port.Value;app.HealthPath=health.Text.Trim();
                    app.Timeout=(int)timeout.Value;app.Delay=(int)delay.Value;app.AllowClose=close.Checked;app.Detect=detect.Checked;app.Validate(true);
                });
                foreach(var c in editor.advanced)c.Visible=false;
                return editor.ShowDialog(owner)==DialogResult.OK;
            }
        }
        internal static bool Preset(IWin32Window owner,Workflows model,StartupPreset preset){
            using(var editor=new WorkflowEditor("Edit startup preset")){
                var name=editor.Input("Preset name",preset.Name,false);
                var members=new CheckedListBox{CheckOnClick=true,Height=210,IntegralHeight=false,DisplayMember="Value"};
                var labels=new Dictionary<string,string>{{"ollama","Ollama"},{"comfy","ComfyUI"},{"tavern","SillyTavern"},{"tailscale","Tailscale"}};
                foreach(var a in model.Applications)labels.Add(a.Id,a.Name);
                foreach(var k in preset.Members.Concat(labels.Keys.Except(preset.Members)))members.Items.Add(new KeyValuePair<string,string>(k,labels[k]),preset.Members.Contains(k));
                editor.Row("Startup order",members,false);
                var moves=new FlowLayoutPanel{AutoSize=true};
                foreach(int offset in new[]{-1,1}){
                    int step=offset;var move=Button(step<0?"Move up":"Move down");moves.Controls.Add(move);
                    move.Click+=delegate{int i=members.SelectedIndex,j=i+step;if(i<0 || j<0 || j>=members.Items.Count)return;
                        object item=members.Items[i];bool check=members.GetItemChecked(i);members.Items.RemoveAt(i);members.Items.Insert(j,item);members.SetItemChecked(j,check);members.SelectedIndex=j;};
                }
                editor.Row("Reorder",moves,false);
                var def=new CheckBox{Text="Use as default preset",Checked=preset.Id==model.DefaultId,AutoSize=true,Enabled=preset.Id!=model.DefaultId};
                editor.Row("Default",def,false);
                editor.Commit(delegate{
                    string label=name.Text.Trim();
                    if(label.Length==0 || label.Length>100 || model.Presets.Any(p=>p.Id!=preset.Id && String.Equals(p.Name,label,StringComparison.OrdinalIgnoreCase)))throw new InvalidDataException("Enter a unique name of 1 to 100 characters.");
                    preset.Name=label;preset.Members=members.CheckedItems.Cast<KeyValuePair<string,string>>().Select(i=>i.Key).ToList();
                    if(def.Checked)model.DefaultId=preset.Id;
                });
                return editor.ShowDialog(owner)==DialogResult.OK;
            }
        }
    }
}
