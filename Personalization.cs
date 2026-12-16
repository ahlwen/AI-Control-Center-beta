using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace AIControlCenter {
    public partial class AppSettings { public string SelectedTheme="Arcane Workshop"; }
    public partial class MainForm {
        VisualTheme applied;
        TableLayoutPanel themeRoot;
        Bitmap wall;
        ArcaneComboBox themePicker;
        ThemeSample themeSample;
        string ThemeDirectory {get{return Path.Combine(Path.GetDirectoryName(settingsPath),"themes");}}
        string ThemePath(string id){
            Guid guid;if(!Guid.TryParseExact(id,"N",out guid))throw new InvalidDataException("Unknown theme.");
            return Path.Combine(ThemeDirectory,guid.ToString("N")+".acctheme");
        }
        VisualTheme ResolveTheme(string id){
            var builtin=VisualTheme.Builtins.FirstOrDefault(x=>x.Id==id);if(builtin!=null)return builtin;
            var t=ThemeFiles.Read(ThemePath(id));t.Id=id;return t;
        }
        void LoadTheme(){
            try{applied=ResolveTheme(settings.SelectedTheme);}catch{applied=VisualTheme.Builtins[0];}
            ArcaneTheme.Current=applied;
        }
        readonly Timer wallpaperResize=new Timer{Interval=90};
        void RefreshWallpaper(){
            wallpaperResize.Stop();
            if(themeRoot==null)return;
            var previous=themeRoot.BackgroundImage;themeRoot.BackgroundImage=null;if(previous!=null)previous.Dispose();
            if(wall==null || !settings.ShowArtwork || themeRoot.Width<1 || themeRoot.Height<1)return;
            var image=new Bitmap(themeRoot.Width,themeRoot.Height);
            using(var g=Graphics.FromImage(image))ThemePainting.Draw(g,new Rectangle(Point.Empty,image.Size),wall,applied,settings.ArtworkIntensity);
            themeRoot.BackgroundImage=image;themeRoot.BackgroundImageLayout=ImageLayout.None;
        }
        void ApplySurface(){
            ArcaneTheme.Current=applied;ArcaneTheme.Apply(this);hero.Reload(applied);hero.SetAppearance(settings.ShowArtwork,settings.ArtworkIntensity);
            if(wall!=null)wall.Dispose();wall=ThemePainting.ImageFor(applied,false);
            foreach(Control c in themeRoot.Controls)if(c is FlowLayoutPanel || c is TableLayoutPanel){
                c.BackColor=Color.Transparent;foreach(Control child in c.Controls)if(child is FlowLayoutPanel)child.BackColor=Color.Transparent;
            }
            RefreshWallpaper();
            var caption=hero.Controls.Find("ThemeCaption",true).FirstOrDefault();if(caption!=null)caption.Text=applied.Name.ToUpperInvariant();
            if(tray.ContextMenuStrip!=null){tray.ContextMenuStrip.BackColor=ArcaneTheme.Panel;tray.ContextMenuStrip.ForeColor=ArcaneTheme.Text;}
            tips.BackColor=ArcaneTheme.Panel;tips.ForeColor=ArcaneTheme.Text;
            Invalidate(true);
        }
        void ActivateTheme(VisualTheme t,bool defaults){
            var saved=LoadSettings();saved.SelectedTheme=t.Id;
            saved.ArtworkIntensity=t.Opacity;saved.ShowArtwork=defaults || settings.ShowArtwork;WriteSettings(saved);
            settings.SelectedTheme=t.Id;settings.ArtworkIntensity=t.Opacity;settings.ShowArtwork=saved.ShowArtwork;
            applied=t;ApplySurface();
            var level=Controls.Find("ArtworkIntensity",true).FirstOrDefault() as NumericUpDown;
            var enabled=Controls.Find("ShowArtwork",true).FirstOrDefault() as CheckBox;
            if(level!=null)level.Value=settings.ArtworkIntensity;if(enabled!=null)enabled.Checked=settings.ShowArtwork;
            PopulateThemes(t.Id);ControlsForState();
        }
        sealed class Choice {
            internal string Id,Name;
            public override string ToString(){return Name;}
        }
        void PopulateThemes(string select){
            themePicker.BeginUpdate();
            try{
                themePicker.Items.Clear();
                foreach(var t in VisualTheme.Builtins)themePicker.Items.Add(new Choice{Id=t.Id,Name=t.Name});
                if(Directory.Exists(ThemeDirectory))foreach(var file in Directory.EnumerateFiles(ThemeDirectory,"*.acctheme").OrderBy(x=>x)){
                    Guid guid;string id=Path.GetFileNameWithoutExtension(file);if(!Guid.TryParseExact(id,"N",out guid))continue;
                    try{var t=ThemeFiles.Read(file,true);themePicker.Items.Add(new Choice{Id=id,Name=t.Name});}catch{ }
                }
                themePicker.SelectedItem=themePicker.Items.Cast<Choice>().FirstOrDefault(x=>x.Id==select)??(Choice)themePicker.Items[0];
            }finally{themePicker.EndUpdate();}
        }
        VisualTheme Selected(){return ResolveTheme(((Choice)themePicker.SelectedItem).Id);}
        void StoreTheme(VisualTheme t){
            Directory.CreateDirectory(ThemeDirectory);
            Guid id;if(!Guid.TryParseExact(t.Id,"N",out id))t.Id=Guid.NewGuid().ToString("N");
            ThemeFiles.Write(ThemePath(t.Id),t);
        }
        void UserThemeAction(Action action){try{action();}catch(Exception ex){MessageBox.Show(this,ex.GetBaseException().Message,"Personalization",MessageBoxButtons.OK,MessageBoxIcon.Warning);}}
        void EditSelected(){
            var original=applied;int intensity=settings.ArtworkIntensity;
            using(var dlg=new ThemeEditor(Selected(),delegate(VisualTheme t){
                applied=t;settings.ArtworkIntensity=t.Opacity;ApplySurface();
            })){
                DialogResult result;
                try{result=dlg.ShowDialog(this);}
                finally{applied=original;settings.ArtworkIntensity=intensity;ApplySurface();}
                if(result==DialogResult.OK){var t=dlg.Result;StoreTheme(t);ActivateTheme(t,false);}
            }
        }
        void AddThemeOptions(TableLayoutPanel grid){
            themePicker=new ArcaneComboBox{AccessibleName="Theme selection",Width=190,DropDownStyle=ComboBoxStyle.DropDownList};
            themeSample=new ThemeSample();themePicker.SelectedIndexChanged+=delegate{
                if(themePicker.SelectedItem!=null)try{themeSample.SetSample(Selected());}catch{themeSample.SetSample(VisualTheme.Builtins[0]);}
            };
            var tools=new FlowLayoutPanel{AutoSize=true,Dock=DockStyle.Fill};tools.Controls.Add(themePicker);
            Action<string,Action> command=(name,action)=>{var b=WorkflowEditor.Button(name);tools.Controls.Add(b);b.Click+=delegate{UserThemeAction(action);};};
            command("Apply theme",()=>ActivateTheme(Selected(),false));command("Customize theme",EditSelected);
            var more=WorkflowEditor.Button("Manage themes");tools.Controls.Add(more);var menu=ArcaneTheme.CreateMenu();
            Action<string,Action> item=(name,action)=>menu.Items.Add(name,null,delegate{UserThemeAction(action);});
            item("Duplicate",()=>{var t=Selected().Copy();t.Id=null;t.Name=t.Name.Substring(0,Math.Min(54,t.Name.Length))+" copy";StoreTheme(t);PopulateThemes(t.Id);});
            item("Rename / edit",EditSelected);
            item("Import theme...",()=>{using(var f=new OpenFileDialog{Filter="AI Control Center themes|*.acctheme;*.zip"})if(f.ShowDialog(this)==DialogResult.OK){
                var t=ThemeFiles.Read(f.FileName);StoreTheme(t);PopulateThemes(t.Id);
            }});
            item("Export theme...",()=>{var t=Selected();using(var f=new SaveFileDialog{Filter="AI Control Center theme|*.acctheme",FileName="Workshop-theme.acctheme"})if(f.ShowDialog(this)==DialogResult.OK)ThemeFiles.Write(f.FileName,t);});
            item("Delete custom theme",()=>{var t=Selected();Guid id;
                if(!Guid.TryParseExact(t.Id,"N",out id))throw new IOException("Built-in themes are permanent.");
                if(MessageBox.Show(this,"Delete "+t.Name+"?",Text,MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
                if(applied.Id==t.Id)ActivateTheme(VisualTheme.Builtins[0],true);File.Delete(ThemePath(t.Id));PopulateThemes(applied.Id);
            });
            more.Click+=delegate{menu.BackColor=ArcaneTheme.Panel;menu.Show(more,0,more.Height);};more.Disposed+=delegate{menu.Dispose();};
            int row=grid.RowCount++;grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));grid.Controls.Add(tools,0,row);grid.SetColumnSpan(tools,2);
            row=grid.RowCount++;grid.RowStyles.Add(new RowStyle(SizeType.Absolute,84));grid.Controls.Add(themeSample,0,row);grid.SetColumnSpan(themeSample,2);
            PopulateThemes(applied.Id);
            // Keep the last image during a drag. Theme and intensity edits still render immediately.
            wallpaperResize.Tick+=delegate{
                wallpaperResize.Stop();
                if(!WindowClosed)RefreshWallpaper();
            };
            themeRoot.SizeChanged+=delegate{
                if(WindowClosed || wall==null || !settings.ShowArtwork)return;
                wallpaperResize.Stop();wallpaperResize.Start();
            };
            Disposed+=delegate{wallpaperResize.Dispose();if(wall!=null)wall.Dispose();if(themeRoot.BackgroundImage!=null)themeRoot.BackgroundImage.Dispose();};
        }
    }
}
