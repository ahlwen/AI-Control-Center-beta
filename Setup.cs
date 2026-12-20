using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace AIControlCenter
{
    internal sealed class Setup:Form
    {
        readonly TabControl pages=new ArcaneTabControl{Dock=DockStyle.Fill};
        readonly Label feedback=new Label{Dock=DockStyle.Fill,AutoEllipsis=true};
        readonly FlowLayoutPanel tools=new FlowLayoutPanel{Dock=DockStyle.Fill};
        readonly Button save=new ArcaneButton(), cancelScan=new ArcaneButton();
        readonly Dictionary<string,Dictionary<string,Control>> fields=new Dictionary<string,Dictionary<string,Control>>();
        readonly AppSettings draft;
        CancellationTokenSource cancel;
        internal AppSettings Result{get{return draft;}}
        internal Setup(AppSettings current,bool fresh)
        {
            Icon=Branding.ApplicationIcon;
            draft=current.Copy();
            Text=fresh?"AI Control Center • First-time setup":"Service installations";
            BackColor=Color.FromArgb(25,29,36);ForeColor=Color.Gainsboro;Font=new Font("Segoe UI",9);
            AutoScaleMode=AutoScaleMode.Font;StartPosition=FormStartPosition.CenterParent;MinimumSize=new Size(730,525);Size=new Size(850,600);
            var layout=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=5,Padding=new Padding(14)};
            foreach(int height in new[]{35,43})layout.RowStyles.Add(new RowStyle(SizeType.Absolute,height));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,36));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,40));Controls.Add(layout);
            layout.Controls.Add(new Label{Text="Choose trusted local installations. Scan suggests paths; verify the publisher and port before enabling a service.",Dock=DockStyle.Fill},0,0);
            var scan=ButtonOf("Scan for Installations");scan.Click+=async delegate{await Scan(null);};tools.Controls.Add(scan);
            var deep=ButtonOf("Scan drive / folder…");deep.Click+=async delegate{using(var picker=new FolderBrowserDialog()){if(picker.ShowDialog(this)==DialogResult.OK)await Scan(picker.SelectedPath);}};tools.Controls.Add(deep);
            Style(cancelScan,"Cancel scan");cancelScan.Enabled=false;cancelScan.Click+=delegate{if(cancel!=null)cancel.Cancel();};tools.Controls.Add(cancelScan);
            layout.Controls.Add(tools,0,1);layout.Controls.Add(pages,0,2);layout.Controls.Add(feedback,0,3);
            foreach(var member in LegacyMember.Dashboard.Concat(LegacyMember.Optional))BuildPage(member.Key,member.Name,fresh);
            pages.SelectTab("tavern");
            var footer=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.RightToLeft};
            Style(save,fresh?"Finish setup":"Save configuration");save.Click+=delegate{if(Collect())DialogResult=DialogResult.OK;};
            footer.Controls.Add(save);var back=ButtonOf("Cancel");back.Click+=delegate{if(cancel!=null)cancel.Cancel();else DialogResult=DialogResult.Cancel;};footer.Controls.Add(back);
            layout.Controls.Add(footer,0,4);
            ((ArcaneButton)save).SetRole(ButtonRole.Primary);
            ArcaneTheme.Apply(this);
            FormClosing+=delegate(object sender,FormClosingEventArgs e){if(cancel!=null){cancel.Cancel();e.Cancel=true;}};
        }
        static Button ButtonOf(string text){var b=new ArcaneButton();Style(b,text);return b;}
        static void Style(Button b,string text){b.Text=text;b.AutoSize=true;b.Height=31;b.FlatStyle=FlatStyle.Flat;b.ForeColor=Color.White;((ArcaneButton)b).SetRole(ButtonRole.Secondary);}
        void BuildPage(string key,string name,bool fresh){
            var page=new TabPage(name){BackColor=BackColor,ForeColor=ForeColor,AutoScroll=true};page.Name=key;pages.TabPages.Add(page);
            var grid=new TableLayoutPanel{Dock=DockStyle.Top,AutoSize=true,ColumnCount=3,Padding=new Padding(12)};
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,158));grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,85));page.Controls.Add(grid);
            var f=fields[key]=new Dictionary<string,Control>();
            Action<string,string,bool> check=(id,label,on)=>{int row=grid.RowCount++;var c=new CheckBox{Text=label,Checked=on,AutoSize=true};f[id]=c;grid.Controls.Add(c,0,row);grid.SetColumnSpan(c,3);};
            check("manage","Manage "+name,!fresh && draft.Managed(key));
            check("include","Include in Start All",LegacyMember.For(key).Included(draft));
            Action<string,string,string,int> field=(id,label,value,kind)=>{
                int row=grid.RowCount++;grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));grid.Controls.Add(new Label{Text=label,AutoSize=true,Anchor=AnchorStyles.Left},0,row);
                var t=new ArcaneTextBox{Text=value??"",Dock=DockStyle.Fill,BackColor=Color.FromArgb(17,20,25),ForeColor=Color.White};f[id]=t;grid.Controls.Add(t,1,row);
                if(kind==0)return;var browse=ButtonOf("Browse…");grid.Controls.Add(browse,2,row);
                browse.Click+=delegate{if(kind==1){using(var d=new FolderBrowserDialog()){if(Directory.Exists(t.Text))d.SelectedPath=t.Text;if(d.ShowDialog(this)==DialogResult.OK)t.Text=d.SelectedPath;}}
                else using(var d=new OpenFileDialog()){d.Filter=key=="tavern"||key=="talemate"?"Startup scripts|*.bat;*.cmd":"Executables|*.exe";if(d.ShowDialog(this)==DialogResult.OK)t.Text=d.FileName;}};
            };
            if(key!="risuai")field("root","Installation directory",draft.Root(key),1);
            field("exe",key=="tavern"||key=="talemate"?"Startup script":key=="comfy"?"Python executable":key=="tailscale"?"Tailscale CLI":key=="risuai"?"Desktop executable":"Ollama executable",
                key=="tavern"?draft.TavernStartup:key=="comfy"?draft.PythonPath:key=="ollama"?draft.OllamaExe:key=="talemate"?draft.TalemateStartup:key=="risuai"?draft.RisuAIExecutable:draft.VpnCli,2);
            if(key=="tailscale")field("tray","Desktop executable",draft.VpnTray,2);
            if(key!="risuai")field("work","Working directory",key=="tavern"?draft.TavernWork:key=="comfy"?draft.ComfyWork:key=="ollama"?draft.OllamaWork:key=="talemate"?draft.TalemateWork:draft.VpnWork,1);
            if(key!="risuai")field("args",key=="tailscale"?"Desktop arguments":"Launch arguments",key=="tavern"?draft.TavernArgs:key=="comfy"?draft.ComfyArgs:key=="ollama"?draft.OllamaArgs:draft.VpnTrayArgs,0);
            if(key!="tailscale"&&key!="risuai")field("port",key=="talemate"?"Frontend port":"Server port",draft.Port(key).ToString(),0);
            if(key=="talemate")field("backend","Backend port",draft.TalemateBackendPort.ToString(),0);
            var hint=new Label{AutoSize=true,MaximumSize=new Size(640,0),Text=key=="tailscale"?"VPN operations use the CLI. The desktop path defaults to tailscale-ipn.exe beside the CLI.":
                "Leave working directory blank to use the installation folder. {port} inserts the configured server port."};
            int last=grid.RowCount++;grid.Controls.Add(hint,0,last);grid.SetColumnSpan(hint,3);
        }
        internal bool Collect(){
            var ports=new HashSet<int>();
            foreach(var member in LegacyMember.Dashboard.Concat(LegacyMember.Optional)){
                string k=member.Key;
                var f=fields[k];Func<string,string> get=id=>f[id].Text.Trim();bool managed=((CheckBox)f["manage"]).Checked, include=((CheckBox)f["include"]).Checked;
                // An optional unmanaged app has no launch-time validation. Keep its
                // saved settings without letting stale paths or ports block setup.
                string exe=get("exe"),root=f.ContainsKey("root")?get("root"):String.IsNullOrWhiteSpace(exe)?"":Path.GetDirectoryName(exe),work=f.ContainsKey("work")?get("work"):"",args=f.ContainsKey("args")?get("args"):"";int port=0;
                if(k!="tailscale"&&k!="risuai"){
                    int parsed;
                    if(!int.TryParse(get("port"),out parsed)||parsed<1||parsed>65535){if(managed)return Invalid(k,FieldName(k,"port"),"Enter a port between 1 and 65535.");port=draft.Port(k);}
                    else port=parsed;
                    if(managed&&!ports.Add(port))return Invalid(k,FieldName(k,"port"),"Enter a unique port between 1 and 65535.");
                }
                member.Set(draft,include);
                switch(k){
                    case "tavern":draft.ManageTavern=managed;draft.TavernDirectory=root;draft.TavernStartup=exe;draft.TavernWork=work;draft.TavernArgs=args;draft.TavernPort=port;break;
                    case "ollama":draft.ManageOllama=managed;draft.OllamaDirectory=root;draft.OllamaExe=exe;draft.OllamaWork=work;draft.OllamaArgs=args;draft.OllamaPort=port;break;
                    case "comfy":draft.ManageComfy=managed;draft.ComfyDirectory=root;draft.PythonPath=exe;draft.ComfyWork=work;draft.ComfyArgs=args;draft.ComfyPort=port;break;
                    case "talemate":int backend;if(!int.TryParse(get("backend"),out backend)||backend<1||backend>65535||backend==port||(managed&&!ports.Add(backend))){if(managed)return Invalid(k,"backend port","Enter a different, unused backend port between 1 and 65535.");backend=draft.TalemateBackendPort;}draft.ManageTalemate=managed;draft.IncludeTalemateInStartAll=include;draft.TalemateDirectory=root;draft.TalemateStartup=exe;draft.TalemateWork=work;draft.TalemateFrontendPort=port;draft.TalemateBackendPort=backend;break;
                    case "risuai":draft.ManageRisuAI=managed;draft.IncludeRisuAIInStartAll=include;draft.RisuAIExecutable=exe;break;
                    default:draft.ManageVpn=managed;draft.VpnDirectory=root;draft.VpnCli=exe;draft.VpnTray=get("tray");draft.VpnWork=work;draft.VpnTrayArgs=args;break;
                }
                if(managed){
                    string issue=draft.Problem(k);
                    if(k=="tailscale" && get("tray")!=""&&!Safety.PlainLocal(get("tray")))issue="Desktop executable does not exist.";
                    if(issue!=null)return Invalid(k,FieldForIssue(k,issue),issue+" Correct this field or clear Manage to skip this application.");
                }
            }
            return true;
        }
        internal void SelectServicePage(string key){pages.SelectTab(key);}
        static string FieldName(string k,string id){return id=="port"?(k=="talemate"?"frontend port":"server port"):id;}
        static string FieldForIssue(string k,string issue){
            if(issue.IndexOf("port",StringComparison.OrdinalIgnoreCase)>=0)return k=="talemate"&&issue.IndexOf("backend",StringComparison.OrdinalIgnoreCase)>=0?"backend port":k=="talemate"?"frontend port":"server port";
            if(issue.IndexOf("working directory",StringComparison.OrdinalIgnoreCase)>=0)return "working directory";
            if(issue.IndexOf("installation directory",StringComparison.OrdinalIgnoreCase)>=0)return "installation directory";
            if(k=="tavern"||k=="talemate")return "startup script";
            if(k=="risuai")return "desktop executable";
            if(k=="comfy")return "Python executable";
            if(k=="ollama")return "Ollama executable";
            return "Tailscale CLI";
        }
        internal static string ValidationMessage(string k,string field,string issue){return LegacyMember.For(k).Name+" — "+field+": "+issue;}
        bool Invalid(string k,string field,string msg){msg=ValidationMessage(k,field,msg);SelectServicePage(k);feedback.Text=msg;MessageBox.Show(this,msg,Text);return false;}
        internal void ApplyCandidate(Installation c){
            var f=fields[c.Key];if(f.ContainsKey("root"))f["root"].Text=c.Root;f["exe"].Text=c.Program;if(f.ContainsKey("work"))f["work"].Text=c.Root;
            if(c.Key=="tailscale")f["tray"].Text=c.Desktop??"";
            ((CheckBox)f["manage"]).Checked=true;
        }
        async Task Scan(string folder){
            if(cancel!=null)return;
            cancel=new CancellationTokenSource();var token=cancel.Token;
            save.Enabled=false;pages.Enabled=false;foreach(Control c in tools.Controls)c.Enabled=c==cancelScan;
            feedback.Text="Scanning installation locations…";
            IProgress<string> progress=new Progress<string>(p=>{if(cancel!=null)feedback.Text=p;});
            try{
                var result=await Task.Run(()=>Discovery.Scan(folder==null?Discovery.Roots(draft):new[]{new KeyValuePair<string,int>(folder,int.MaxValue)},token,p=>progress.Report(p)));
                token.ThrowIfCancellationRequested();
                feedback.Text=result.Count+" installation(s) found. Verify the publisher and folder before selecting a match.";
                if(result.Count==0)return;
                using(var dialog=new Form{Icon=Branding.ApplicationIcon,Text="Choose installations to apply",StartPosition=FormStartPosition.CenterParent,Size=new Size(840,310),BackColor=BackColor,ForeColor=ForeColor}){
                    var grid=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=8,Padding=new Padding(12)};grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,115));grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));dialog.Controls.Add(grid);
                    var choices=new List<ComboBox>();
                    foreach(var member in LegacyMember.Dashboard.Concat(LegacyMember.Optional)){
                        int i=choices.Count;
                        var box=new ArcaneComboBox{Dock=DockStyle.Fill,DropDownStyle=ComboBoxStyle.DropDownList,DropDownWidth=750};
                        box.Items.Add("Keep current configuration");foreach(var hit in result.Where(c=>c.Key==member.Key))box.Items.Add(hit);
                        box.SelectedIndex=0;grid.Controls.Add(new Label{Text=member.Name,AutoSize=true},0,i);grid.Controls.Add(box,1,i);choices.Add(box);
                    }
                    var apply=ButtonOf("Use selected paths");apply.DialogResult=DialogResult.OK;grid.Controls.Add(apply,1,6);
                    ArcaneTheme.Apply(dialog);
                    if(dialog.ShowDialog(this)==DialogResult.OK)foreach(var box in choices){var c=box.SelectedItem as Installation;if(c!=null)ApplyCandidate(c);}
                }
            }catch(OperationCanceledException){feedback.Text="Scan cancelled.";}
            catch(Exception ex){feedback.Text="Scan failed: "+ex.Message;}
            finally{cancel.Dispose();cancel=null;save.Enabled=true;pages.Enabled=true;foreach(Control c in tools.Controls)c.Enabled=c!=cancelScan;}
        }
        internal void BeginScan(){Shown+=async delegate{await Scan(null);};}
    }
}
