using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace AIControlCenter {
    internal sealed class ThemeEditor:Form {
        readonly VisualTheme start;
        VisualTheme draft;
        readonly ThemeSample preview=new ThemeSample();
        readonly Label warning=new Label {AutoSize=true};
        readonly TextBox nameBox=new ArcaneTextBox{Width=240,MaxLength=60,AccessibleName="Custom theme name"};
        readonly Dictionary<string,TextBox> fields=new Dictionary<string,TextBox>();
        readonly Dictionary<string,Button> swatches=new Dictionary<string,Button>();
        readonly ComboBox placement=List(VisualTheme.Positions),sizing=List(VisualTheme.Modes),artChoice=List(new[]{"Lantern","Orbital","Cottage","None"});
        readonly NumericUpDown opacity=new NumericUpDown{Minimum=0,Maximum=100,Width=70,AccessibleName="Artwork opacity percent"};
        readonly Label headerInfo=new Label{AutoSize=true},wallInfo=new Label{AutoSize=true};
        bool binding;
        internal VisualTheme Result{get{return draft.Copy();}}
        static ComboBox List(string[] values){var c=new ArcaneComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Width=138};c.Items.AddRange(values);return c;}
        static FlowLayoutPanel Flow(){return new FlowLayoutPanel{AutoSize=true,Dock=DockStyle.Fill,Margin=Padding.Empty};}
        static TableLayoutPanel Grid(TabPage tab){
            var scroll=new Panel{Dock=DockStyle.Fill,AutoScroll=true,Padding=new Padding(12)};
            var g=new TableLayoutPanel{Dock=DockStyle.Top,AutoSize=true,ColumnCount=2};
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,160));g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            scroll.Controls.Add(g);tab.Controls.Add(scroll);return g;
        }
        static void Row(TableLayoutPanel g,string label,Control c){
            int row=g.RowCount++;g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            g.Controls.Add(new Label{Text=label,AutoSize=true,Anchor=AnchorStyles.Left,Margin=new Padding(0,5,8,5)},0,row);
            c.AccessibleName=label;g.Controls.Add(c,1,row);
        }
        static Button ActionButton(FlowLayoutPanel panel,string title,Action action){
            var b=WorkflowEditor.Button(title);b.Click+=delegate{action();};panel.Controls.Add(b);return b;
        }
        internal ThemeEditor(VisualTheme selected,Action<VisualTheme> apply){
            start=selected.Copy();draft=start.Copy();Guid custom;
            if(!Guid.TryParseExact(draft.Id,"N",out custom)){draft.Id=null;draft.Name=selected.Name+" custom";}
            Text="Customize theme";Icon=Branding.ApplicationIcon;StartPosition=FormStartPosition.CenterParent;
            Font=new Font("Segoe UI",9);AutoScaleMode=AutoScaleMode.Font;MinimumSize=new Size(580,510);Size=new Size(740,735);
            var root=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(14),ColumnCount=1,RowCount=5};
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));root.RowStyles.Add(new RowStyle(SizeType.Absolute,78));
            root.RowStyles.Add(new RowStyle(SizeType.Percent,100));root.RowStyles.Add(new RowStyle(SizeType.AutoSize));root.RowStyles.Add(new RowStyle(SizeType.AutoSize));Controls.Add(root);
            var names=Flow();names.Controls.Add(new Label{Text="Theme name",AutoSize=true,Margin=new Padding(0,6,10,0)});names.Controls.Add(nameBox);root.Controls.Add(names,0,0);
            root.Controls.Add(preview,0,1);var tabs=new ArcaneTabControl{Dock=DockStyle.Fill};root.Controls.Add(tabs,0,2);
            var colors=new TabPage("Colors");var images=new TabPage("Artwork");tabs.TabPages.AddRange(new[]{colors,images});
            tabs.SelectedTab=colors;
            var palette=Grid(colors);foreach(string key in VisualTheme.Keys){
                string field=key;var tools=Flow();var box=new ArcaneTextBox{Width=110,MaxLength=7,AccessibleName=field+" hex color"};fields.Add(field,box);tools.Controls.Add(box);
                var picker=ActionButton(tools,"Choose...",delegate{
                    using(var dlg=new ColorDialog{FullOpen=true,Color=draft.ColorOf(field)})if(dlg.ShowDialog(this)==DialogResult.OK)
                        box.Text=String.Format("#{0:X2}{1:X2}{2:X2}",dlg.Color.R,dlg.Color.G,dlg.Color.B);
                });
                picker.AccessibleName="Choose "+field+" color";swatches.Add(field,picker);box.TextChanged+=delegate{Changed();};Row(palette,field,tools);
            }
            var art=Grid(images);Row(art,"Original artwork",artChoice);Row(art,"Display mode",sizing);Row(art,"Anchor",placement);Row(art,"Opacity (%)",opacity);
            foreach(bool header in new[]{true,false}){
                bool isHeader=header;var actions=Flow();
                ActionButton(actions,"Browse...",delegate{try{using(var dialog=new OpenFileDialog{Filter="PNG or JPEG images|*.png;*.jpg;*.jpeg"}){
                    if(dialog.ShowDialog(this)!=DialogResult.OK)return;
                    var data=ThemeFiles.ImportImage(dialog.FileName);if(isHeader)draft.Header=data;else draft.Wallpaper=data;Changed();
                }}catch(Exception ex){MessageBox.Show(this,ex.GetBaseException().Message,Text);}});
                ActionButton(actions,isHeader?"Use original":"Remove",delegate{if(isHeader)draft.Header=null;else draft.Wallpaper=null;Changed();});
                actions.Controls.Add(isHeader?headerInfo:wallInfo);Row(art,isHeader?"Custom header":"Main background",actions);
            }
            nameBox.TextChanged+=delegate{Changed();};sizing.SelectedIndexChanged+=delegate{Changed();};placement.SelectedIndexChanged+=delegate{Changed();};
            artChoice.SelectedIndexChanged+=delegate{Changed();};opacity.ValueChanged+=delegate{Changed();};
            root.Controls.Add(warning,0,3);var buttons=Flow();root.Controls.Add(buttons,0,4);
            ActionButton(buttons,"Apply",delegate{if(ValidDraft()){apply(draft.Copy());ArcaneTheme.Apply(this);Changed();}});
            ActionButton(buttons,"Save",delegate{if(ValidDraft()){DialogResult=DialogResult.OK;Close();}});
            var cancel=ActionButton(buttons,"Cancel",delegate{DialogResult=DialogResult.Cancel;Close();});CancelButton=cancel;
            ActionButton(buttons,"Reset",delegate{string id=draft.Id;draft=start.Copy();draft.Id=id;if(id==null)draft.Name=start.Name+" custom";Bind();});
            ArcaneTheme.Apply(this);Bind();
        }
        void Bind(){
            binding=true;nameBox.Text=draft.Name;foreach(var key in fields.Keys)fields[key].Text=draft.Colors[key];
            sizing.SelectedItem=draft.Mode;placement.SelectedItem=draft.Position;artChoice.SelectedItem=draft.Art;opacity.Value=draft.Opacity;
            binding=false;Changed();
        }
        bool ValidDraft(){try{draft.Validate();return true;}catch{MessageBox.Show(this,"Enter a name and a six-digit #RRGGBB value for every color.",Text);return false;}}
        void Changed(){
            if(binding)return;draft.Name=nameBox.Text.Trim();
            foreach(var key in fields.Keys)draft.Colors[key]=fields[key].Text;
            draft.Mode=(string)sizing.SelectedItem;draft.Position=(string)placement.SelectedItem;draft.Art=(string)artChoice.SelectedItem;draft.Opacity=(int)opacity.Value;
            headerInfo.Text=draft.Header==null?"Original":"Imported";wallInfo.Text=draft.Wallpaper==null?"None":"Imported";
            try{draft.Validate();foreach(var key in swatches.Keys){var color=draft.ColorOf(key);swatches[key].BackColor=color;
                    swatches[key].ForeColor=VisualTheme.Contrast(Color.White,color)>VisualTheme.Contrast(Color.Black,color)?Color.White:Color.Black;}
                preview.SetSample(draft);warning.Text=draft.ContrastWarning();}
            catch{warning.Text="Enter a theme name and valid hex colors (#RRGGBB).";}
            warning.ForeColor=ArcaneTheme.Warning;
        }
    }
}
