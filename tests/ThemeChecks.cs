using System;
using System.IO;
using System.IO.Compression;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using System.Reflection;
using System.Xml.Serialization;
using AIControlCenter;

internal class ThemeChecks {
    static int count;
    static void Check(bool good,string label){if(!good)throw new Exception(label);Console.WriteLine("PASS "+label);count++;}
    static void Refuse(Action action,string name){try{action();}catch{Check(true,name);return;}throw new Exception(name);}
    static object Member(MainForm f,string n){return typeof(MainForm).GetField(n,BindingFlags.NonPublic|BindingFlags.Instance).GetValue(f);}
    static object Call(MainForm f,string n,params object[] args){return typeof(MainForm).GetMethod(n,BindingFlags.NonPublic|BindingFlags.Instance).Invoke(f,args);}
    static void Snapshot(Form form,string file){using(var b=new Bitmap(form.Width,form.Height)){form.DrawToBitmap(b,new Rectangle(Point.Empty,b.Size));b.Save(file,System.Drawing.Imaging.ImageFormat.Png);}}
    static void Pump(){var end=DateTime.UtcNow.AddMilliseconds(120);do{Application.DoEvents();System.Threading.Thread.Sleep(8);}while(DateTime.UtcNow<end);}
    static Control[] Children(Control parent){return parent.Controls.Cast<Control>().SelectMany(c=>new[]{c}.Concat(Children(c))).ToArray();}
    static void Click(Control parent,string caption){Children(parent).OfType<Button>().Single(b=>b.Text==caption).PerformClick();}
    internal static void CheckImportLabel(TabPage settings){
        var button=Children(settings).OfType<Button>().Single(b=>b.Text=="Import / Restore Configuration");
        Font original=button.Font;
        using(var larger=new Font(original.FontFamily,original.Size*1.25f,original.Style,original.Unit)){
            try{
                foreach(var font in new[]{original,larger}){
                    button.Font=font;button.Parent.PerformLayout();Pump();
                    var text=TextRenderer.MeasureText(button.Text,font);
                    Check(button.AutoSize && button.Width>=button.PreferredSize.Width &&
                        button.ClientSize.Width>=text.Width && button.ClientSize.Height>=text.Height &&
                        button.Right<=button.Parent.ClientSize.Width,
                        "Import / Restore Configuration fits "+(font==original?"normal":"125%")+" font");
                }
            }finally{button.Font=original;}
        }
    }
    static string Config(string root){
        Directory.CreateDirectory(root);var config=Path.Combine(root,"settings.xml");
        var prefs=new AppSettings{ManageTavern=false,ManageComfy=false,ManageOllama=false,ManageVpn=false,ArtworkIntensity=27};
        using(var s=File.Create(config))new XmlSerializer(typeof(AppSettings)).Serialize(s,prefs);
        var xml=new System.Xml.XmlDocument();xml.Load(config);var id=xml.DocumentElement.SelectSingleNode("SelectedTheme");xml.DocumentElement.RemoveChild(id);xml.Save(config);return config;
    }
    static void Run(string screenshots,string image){
        var temp=Path.Combine(Path.GetTempPath(),"Theme-check-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(screenshots);
        var cfg=Config(Path.Combine(temp,"profile"));var second=Config(Path.Combine(temp,"second"));string savedId;
        using(var form=new MainForm(cfg)){
            form.Show();Pump();Check(ArcaneTheme.Current.Id=="Arcane Workshop" && ((AppSettings)Member(form,"settings")).ArtworkIntensity==27,"legacy artwork preferences");
            var tabs=(TabControl)Member(form,"tabs");
            var settingsPage=(TabPage)Member(form,"settingsPage");
            if(!tabs.TabPages.Contains(settingsPage))throw new Exception("Missing Settings");
            var dashboard=tabs.TabPages["ollama"]??tabs.SelectedTab;
            tabs.SelectedTab=settingsPage;Pump();
            CheckImportLabel(tabs.SelectedTab);
            foreach(var t in VisualTheme.Builtins){
                Call(form,"ActivateTheme",t,false);Pump();Check(t.ContrastWarning()=="" && form.BackColor==t.ColorOf("Background"),t.Name+" palette and text contrast");
                Check(ArcaneTheme.Status("Ready")==ArcaneTheme.Cyan && ArcaneTheme.Status("Port Conflict")==ArcaneTheme.Error &&
                    ArcaneTheme.Status("Unresponsive")==ArcaneTheme.Warning,t.Name+" semantic status colors");
                foreach(TabPage page in tabs.TabPages){tabs.SelectedTab=page;Pump();if(!page.Visible || page.BackColor!=t.ColorOf("Panel"))throw new Exception(page.Text+" page did not theme");}
                var support=Children(settingsPage).OfType<Button>().Single(b=>b.Text=="Review / export diagnostic report");
                Check(support.Width>=support.PreferredSize.Width && support.ForeColor!=support.BackColor,t.Name+" support action has readable text");
                tabs.SelectedTab=dashboard;Pump();Snapshot(form,Path.Combine(screenshots,t.Name.Replace(" ","-")+".png"));
            }
            form.Size=form.MinimumSize;Pump();form.WindowState=FormWindowState.Maximized;Pump();Check(tabs.Visible,"small and maximized window");
            var custom=VisualTheme.Builtins[1].Copy();custom.Name="My Observatory";custom.Id=null;custom.Header=ThemeFiles.ImportImage(image);custom.Wallpaper=custom.Header;custom.Colors["Meter"]="#17CFAE";
            custom.Mode="Fit";custom.Position="Top";custom.Opacity=53;
            Call(form,"StoreTheme",custom);savedId=custom.Id;Call(form,"ActivateTheme",custom,false);
            bool temporary=false,reset=false;Exception editorFailure=null;
            using(var timer=new System.Windows.Forms.Timer{Interval=100}){
                timer.Tick+=delegate{
                    var dialog=Application.OpenForms.OfType<ThemeEditor>().FirstOrDefault();if(dialog==null)return;timer.Stop();
                    try{
                        var name=(TextBox)typeof(ThemeEditor).GetField("nameBox",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(dialog);
                        name.Text="Temporary";Click(dialog,"Apply");temporary=ArcaneTheme.Current.Name=="Temporary";
                        Click(dialog,"Reset");reset=name.Text==custom.Name;Click(dialog,"Cancel");
                    }catch(Exception ex){editorFailure=ex;dialog.Close();}
                };
                timer.Start();Call(form,"EditSelected");
            }
            if(editorFailure!=null)throw editorFailure;
            Check(temporary && reset && ArcaneTheme.Current.Name==custom.Name,"editor Apply, Reset and Cancel restore original appearance");
            Check(ArcaneTheme.Cyan==ColorTranslator.FromHtml("#17CFAE") && ((TableLayoutPanel)Member(form,"themeRoot")).BackgroundImage!=null,"custom color and main artwork applied");
            var surface=(TableLayoutPanel)Member(form,"themeRoot");
            form.WindowState=FormWindowState.Normal;form.Width=form.MinimumSize.Width+90;Pump();Pump();
            var previousImage=surface.BackgroundImage;
            int initialWidth=form.Width;
            form.Width-=15;form.Width-=15;form.Width=initialWidth;
            Check(surface.BackgroundImage==previousImage,"resize burst reuses the last wallpaper");
            Pump();Pump();
            Check(surface.BackgroundImage!=null && surface.BackgroundImage!=previousImage &&
                surface.BackgroundImage.Size==surface.Size,"custom wallpaper settles at final dimensions");
            var package=Path.Combine(temp,"export.acctheme");ThemeFiles.Write(package,custom);
            using(var other=new MainForm(second)){
                var imported=ThemeFiles.Read(package);Call(other,"StoreTheme",imported);Call(other,"ActivateTheme",imported,false);
                Check(imported.Id!=savedId && imported.Header!=null && imported.Wallpaper!=null && imported.Position=="Top","portable export and isolated import");
                imported.Name="Renamed";Call(other,"StoreTheme",imported);
                Check(((VisualTheme)Call(other,"ResolveTheme",imported.Id)).Name=="Renamed","rename retains identity");
                var copy=imported.Copy();copy.Id=null;Call(other,"StoreTheme",copy);Check(copy.Id!=imported.Id,"duplicate independent identity");
            }
            using(var b=new Bitmap(80,40))using(var g=Graphics.FromImage(b))using(var art=new Bitmap(20,20)){
                using(var brush=Graphics.FromImage(art))brush.Clear(Color.Red);
                foreach(var mode in VisualTheme.Modes){custom.Mode=mode;custom.Position="Right";ThemePainting.Draw(g,new Rectangle(0,0,80,40),art,custom,100);
                    Check(b.GetPixel(79,20).R==255 && (mode=="Fill" || b.GetPixel(0,20).R!=255),mode+" right placement");}
                ThemePainting.Draw(g,new Rectangle(0,0,80,40),art,custom,0);Check(b.GetPixel(79,20).ToArgb()==custom.ColorOf("Background").ToArgb(),"zero opacity");
            }
            ArcaneTheme.Current=custom;
            using(var editor=new ThemeEditor(custom,delegate{})){
                editor.Show();Pump();Snapshot(editor,Path.Combine(screenshots,"Custom-theme-editor.png"));editor.Close();
            }
            var file=Path.Combine(temp,"bad.acctheme");
            foreach(var entry in new[]{"../outside.png","script.exe","theme.json"}){
                File.Copy(package,file,true);using(var z=new ZipArchive(File.Open(file,FileMode.Open,FileAccess.ReadWrite),ZipArchiveMode.Update))z.CreateEntry(entry);
                Refuse(()=>ThemeFiles.Read(file),"reject unexpected or duplicate "+entry);
            }
            var bad=custom.Copy();bad.Colors["Text"]="invalid";Refuse(()=>ThemeFiles.Write(file,bad),"invalid color refused");
            bad=custom.Copy();bad.Opacity=105;Refuse(()=>ThemeFiles.Write(file,bad),"invalid intensity refused");
            Refuse(()=>ThemeFiles.Normalize(new byte[]{1,2,3}),"malformed image refused");
            var oversize=(byte[])custom.Header.Clone();oversize[16]=127;Refuse(()=>ThemeFiles.Normalize(oversize),"excessive image dimensions refused");
            using(var f=File.Create(file))f.SetLength(15*1024*1024);Refuse(()=>ThemeFiles.Read(file),"large package refused");
        }
        using(var reopened=new MainForm(cfg)){Check(ArcaneTheme.Current.Id==savedId && ArcaneTheme.Current.Header!=null,"restart restores selected theme and managed artwork");}
        string managed=Path.Combine(Path.GetDirectoryName(cfg),"themes",savedId+".acctheme");File.WriteAllText(managed,"invalid");
        using(var reopened=new MainForm(cfg))Check(ArcaneTheme.Current.Id=="Arcane Workshop","corrupted selected theme fallback");
        File.Delete(managed);using(var reopened=new MainForm(cfg))Check(ArcaneTheme.Current.Id=="Arcane Workshop","missing theme fallback");
        Console.WriteLine(count+" theme checks passed.");
    }
    [STAThread] static int Main(string[] args){try{Application.EnableVisualStyles();Run(args[0],args[1]);return 0;}catch(Exception ex){Console.WriteLine(ex);return 1;}}
}
