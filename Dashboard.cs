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
            foreach(var member in LegacyMember.Dashboard)
            {
                var element=root[member.Element];
                if(element!=null && changed!=member.Key) continue;
                if(element==null){element=doc.CreateElement(member.Element);root.AppendChild(element);}
                element.InnerText=XmlConvert.ToString(member.Included(settings));
                modified=true;
            }
            if(!modified)return;
            Directory.CreateDirectory(Path.GetDirectoryName(settingsPath));
            string backup=settingsPath+".pre-v1.4.bak";
            if(changed==null && File.Exists(settingsPath) && !File.Exists(backup))File.Copy(settingsPath,backup);
            settings.Revision=ProfileFiles.Save(settingsPath,doc,settings.Revision,false);
        }
        void AddDashboard(TableLayoutPanel layout,FlowLayoutPanel actions)
        {
            var strip=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=false};
            strip.Controls.Add(new Label{Text="Include in preset Start All",AutoSize=true,Margin=new Padding(0,8,14,0)});
            foreach(var member in LegacyMember.Dashboard)
            {
                string key=member.Key;
                var box=new ArcaneToggle{Text=member.Name,Appearance=Appearance.Normal,FlatStyle=FlatStyle.Flat,
                    Checked=member.Included(settings),TextAlign=ContentAlignment.MiddleCenter,Width=98,Height=30,Margin=new Padding(0,0,8,0),
                    BackColor=Color.FromArgb(50,55,65),ForeColor=Color.White,AccessibleName="Include "+member.Name+" in Start All"};
                box.FlatAppearance.CheckedBackColor=ArcaneTheme.Selection;
                switches.Add(key,box);strip.Controls.Add(box);
                box.CheckedChanged+=delegate {
                    if(restoringSwitch)return;
                    try
                    {
                        var next=workflows.Copy();next.Active.Members.Remove(key);if(box.Checked)next.Active.Members.Add(key);SaveWorkflows(next);
                    }
                    catch(Exception ex)
                    {
                        restoringSwitch=true; box.Checked=!box.Checked; restoringSwitch=false;
                        MessageBox.Show(this,"Could not save Start All selection. "+ex.Message,Text);
                    }
                    ControlsForState();
                };
            }
            strip.Controls.Add(presetProgress);layout.Controls.Add(strip,0,2);AddPresetControls(actions);
            try{if(!fresh){if(!File.Exists(WorkflowPath)){if(!File.Exists(settingsPath+".pre-v1.7.bak"))File.Copy(settingsPath,settingsPath+".pre-v1.7.bak");WriteSelection(null);workflows.Save(WorkflowPath);}}}catch(Exception ex){MessageBox.Show(this,"Could not migrate the Start All preferences. "+ex.Message,Text);}
        }
    }
}
