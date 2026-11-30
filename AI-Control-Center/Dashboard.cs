using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Xml;

namespace AIControlCenter
{
    public partial class MainForm
    {
        readonly Dictionary<string,CheckBox> switches=new Dictionary<string,CheckBox>();
        static readonly string[] serviceKeys={"tavern","ollama","comfy","tailscale"};
        static readonly string[] preferenceNames={"IncludeTavern","IncludeOllama","IncludeComfy","IncludeTailscale"};
        bool restoringSwitch;

        // Update only dashboard fields: editing a switch does not commit pending edits in Settings.
        void WriteSelection(string changed)
        {
            var doc=new XmlDocument{PreserveWhitespace=true,XmlResolver=null};
            if(File.Exists(settingsPath)) {using(var reader=Safety.SettingsReader(settingsPath))doc.Load(reader);}
            else doc.AppendChild(doc.CreateElement("AppSettings"));
            var root=doc.DocumentElement;
            if(root==null || root.Name!="AppSettings") throw new IOException("Unrecognized settings file.");
            bool modified=false;
            for(int i=0;i<serviceKeys.Length;i++)
            {
                var element=root[preferenceNames[i]];
                if(element!=null && changed!=serviceKeys[i]) continue;
                if(element==null){element=doc.CreateElement(preferenceNames[i]);root.AppendChild(element);}
                element.InnerText=XmlConvert.ToString(switches[serviceKeys[i]].Checked);
                modified=true;
            }
            if(!modified)return;
            Directory.CreateDirectory(Path.GetDirectoryName(settingsPath));
            string temporary=settingsPath+"."+Guid.NewGuid().ToString("N")+".tmp";
            try
            {
                using(var stream=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None))doc.Save(stream);
                if(File.Exists(settingsPath))
                {
                    string backup=settingsPath+".pre-v1.4.bak";
                    if(changed==null && !File.Exists(backup)) File.Copy(settingsPath,backup);
                    File.Replace(temporary,settingsPath,null);
                }
                else File.Move(temporary,settingsPath);
            }
            finally {if(File.Exists(temporary)) File.Delete(temporary);}
        }
        void AddDashboard(TableLayoutPanel layout)
        {
            var strip=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=false};
            strip.Controls.Add(new Label{Text="Include in Start All",AutoSize=true,Margin=new Padding(0,8,14,0)});
            bool[] initial={settings.IncludeTavern,settings.IncludeOllama,settings.IncludeComfy,settings.IncludeTailscale};
            string[] names={"SillyTavern","Ollama","ComfyUI","Tailscale"};
            for(int i=0;i<serviceKeys.Length;i++)
            {
                string key=serviceKeys[i];
                var box=new ArcaneToggle{Text=names[i],Appearance=Appearance.Normal,FlatStyle=FlatStyle.Flat,
                    Checked=initial[i],TextAlign=ContentAlignment.MiddleCenter,Width=98,Height=30,Margin=new Padding(0,0,8,0),
                    BackColor=Color.FromArgb(50,55,65),ForeColor=Color.White,AccessibleName="Include "+names[i]+" in Start All"};
                box.FlatAppearance.CheckedBackColor=ArcaneTheme.Selection;
                switches.Add(key,box);strip.Controls.Add(box);
                box.CheckedChanged+=delegate {
                    if(restoringSwitch)return;
                    try
                    {
                        var next=workflows.Copy();next.Active.Members.Remove(key);if(box.Checked)next.Active.Members.Add(key);SaveWorkflows(next);
                        settings.IncludeTavern=switches["tavern"].Checked;
                        settings.IncludeOllama=switches["ollama"].Checked;
                        settings.IncludeComfy=switches["comfy"].Checked;
                        settings.IncludeTailscale=switches["tailscale"].Checked;
                    }
                    catch(Exception ex)
                    {
                        restoringSwitch=true; box.Checked=!box.Checked; restoringSwitch=false;
                        MessageBox.Show(this,"Could not save Start All selection. "+ex.Message,Text);
                    }
                    ControlsForState();
                };
            }
            layout.Controls.Add(strip,0,2);AddPresetControls((FlowLayoutPanel)layout.GetControlFromPosition(0,1),strip);
            try{if(!fresh){if(!File.Exists(WorkflowPath)){if(!File.Exists(settingsPath+".pre-v1.7.bak"))File.Copy(settingsPath,settingsPath+".pre-v1.7.bak");WriteSelection(null);workflows.Save(WorkflowPath);}}}catch(Exception ex){MessageBox.Show(this,"Could not migrate the Start All preferences. "+ex.Message,Text);}
        }
    }
}
