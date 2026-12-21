using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace AIControlCenter
{
    internal class UpdatePlan
    {
        public string Method, Before, Target, Manager;
        public bool Current, TrackingRepair;
        public Func<Task> Install;
    }

    internal class Updates
    {
        readonly Action<string> output;
        const int CheckMs=60000, RemoteMs=30000, FetchMs=300000, InstallMs=1800000, CleanupMs=2000;
        readonly CancellationToken cancellation;
        readonly int overrideLimit;
        internal Updates(Action<string> output,CancellationToken cancellation=default(CancellationToken),int timeoutMs=0) {
            this.output=output;this.cancellation=cancellation;overrideLimit=timeoutMs;
        }
        static async Task<string> Drain(StreamReader reader,int limit,bool enforceLimit){
            using(reader){
                var text=new StringBuilder();
                char[] buffer=new char[4096];
                int count;
                while((count=await reader.ReadAsync(buffer,0,buffer.Length).ConfigureAwait(false))>0)
                    text.Append(buffer,0,Math.Min(count,limit-text.Length));
                if(enforceLimit && text.Length==limit)throw new IOException("Command output exceeded the supported limit.");
                return text.ToString().Trim();
            }
        }
        static void ObserveFailure(Task task){
            task.ContinueWith(t=>{var ignored=t.Exception;},CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted|TaskContinuationOptions.ExecuteSynchronously,TaskScheduler.Default);
        }
        static void Need(bool condition,string message) { if(!condition) throw new InvalidOperationException(message); }
        static bool EqualPath(string a,string b)
        { return String.Equals(Path.GetFullPath(a).TrimEnd('\\','/'),Path.GetFullPath(b).TrimEnd('\\','/'),StringComparison.OrdinalIgnoreCase); }

        internal async Task<string> Command(string exe,string args,string dir)
        {
            if(!Path.IsPathRooted(exe))exe=Safety.Tool(exe);
            var info=new ProcessStartInfo(exe,args){WorkingDirectory=dir,UseShellExecute=false,CreateNoWindow=true,
                RedirectStandardOutput=true,RedirectStandardError=true,RedirectStandardInput=true};
            info.EnvironmentVariables["GIT_TERMINAL_PROMPT"]="0";
            info.EnvironmentVariables["GCM_INTERACTIVE"]="Never";
            bool git=String.Equals(Path.GetFileName(exe),"git.exe",StringComparison.OrdinalIgnoreCase);
            bool readRemote=git && args.Contains("remote get-url");
            if(git) {
                foreach(string variable in Environment.GetEnvironmentVariables().Keys)
                    if(variable.StartsWith("GIT_",StringComparison.OrdinalIgnoreCase))info.EnvironmentVariables.Remove(variable);
                info.EnvironmentVariables["GIT_TERMINAL_PROMPT"]="0";
                info.EnvironmentVariables["GIT_CONFIG_NOSYSTEM"]="1";
                info.EnvironmentVariables["GIT_CONFIG_GLOBAL"]="NUL";
            }
            output(Path.GetFileName(exe)+" "+args);
            int limit=overrideLimit>0?overrideLimit:git && args.Contains("ls-remote ")?RemoteMs:
                git && args.Contains("fetch ")?FetchMs:
                args.StartsWith("upgrade ") || args.StartsWith("-s -m pip install ") || (git && args.Contains("merge --ff-only"))?InstallMs:CheckMs;
            string name=Path.GetFileName(exe);
            string[] result=await Task.Run(async delegate {
                cancellation.ThrowIfCancellationRequested();
                using(var p=new Process{StartInfo=info}){
                    p.Start();
                    // Keep the original process handle. Never search by name or follow child processes.
                    IntPtr handle=p.Handle;
                    var clock=Stopwatch.StartNew();
                    p.StandardInput.Close();
                    var stdoutReader=p.StandardOutput;
                    var stderrReader=p.StandardError;
                    var stdout=Task.Run(()=>Drain(stdoutReader,4194304,true));
                    var stderr=Task.Run(()=>Drain(stderrReader,16384,false));
                    var streams=Task.WhenAll(stdout,stderr);
                    ObserveFailure(streams);
                    while(!p.WaitForExit(100)){
                        if(!cancellation.IsCancellationRequested && clock.ElapsedMilliseconds<limit)continue;
                        string cleanup="";
                        try{
                            if(!p.HasExited)p.Kill();
                            if(!p.WaitForExit(CleanupMs))cleanup=" Exit could not be confirmed.";
                        }catch(InvalidOperationException){if(!p.HasExited)cleanup=" Exit could not be confirmed.";}
                        catch(System.ComponentModel.Win32Exception){cleanup=" Exit could not be confirmed.";}
                        if(cancellation.IsCancellationRequested)throw new OperationCanceledException(name+" cancelled."+cleanup,cancellation);
                        throw new TimeoutException(name+" timed out."+cleanup);
                    }
                    // A helper can exit while a descendant still holds a pipe open.
                    if(await Task.WhenAny(streams,Task.Delay(CleanupMs,cancellation))!=streams){
                        cancellation.ThrowIfCancellationRequested();
                        throw new TimeoutException(name+" timed out draining output.");
                    }
                    string[] lines=await streams;
                    cancellation.ThrowIfCancellationRequested();
                    if(p.ExitCode!=0)throw new IOException(name+" exited with "+p.ExitCode+". "+(readRemote?"":lines[1]));
                    return lines;
                }
            });
            if(!readRemote)foreach(string value in result)if(value.Length>0)output(value);
            return result[0];
        }
        static string EffectiveAutocrlf(string value)
        {
            switch((value??"").Trim().ToLowerInvariant())
            {
                case "true": case "yes": case "on": case "1": return "true";
                case "false": case "no": case "off": case "0": return "false";
                case "input": return "input";
                default: throw new InvalidOperationException("Unsupported repository-local core.autocrlf value. Review the Git configuration before updating.");
            }
        }
        internal virtual async Task<string> Git(string dir,string args)
        {
            // Resolve only the repository-local setting. A missing value gets the Windows-compatible
            // default, while global and system Git configuration remain isolated for every command.
            string autocrlf=EffectiveAutocrlf(await Command("git.exe","-c core.hooksPath=NUL -c core.fsmonitor=false -c protocol.allow=never -c protocol.https.allow=always -c http.followRedirects=false -c fetch.recurseSubmodules=false config --local --no-includes --default true --get core.autocrlf",dir));
            return await Command("git.exe","-c core.autocrlf="+autocrlf+" -c core.hooksPath=NUL -c core.fsmonitor=false -c protocol.allow=never -c protocol.https.allow=always -c http.followRedirects=false -c fetch.recurseSubmodules=false "+args,dir);
        }
        internal async Task CheckRepository(string dir)
        {
            string metadata=Path.Combine(dir,".git");
            Need(Safety.PlainLocal(metadata) && Directory.Exists(metadata) && Safety.PlainLocal(Path.Combine(metadata,"config")),
                "Automatic maintenance requires a local standalone checkout. Use its owner to update linked or shared repositories.");
            string keys=await Git(dir,"config --local --no-includes --name-only --list");
            foreach(string key in keys.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries))
                Need(Regex.IsMatch(key,@"^(core\.(repositoryformatversion|filemode|bare|logallrefupdates|symlinks|ignorecase|autocrlf)|remote\.origin\.(url|fetch)|branch\.[a-zA-Z0-9_./-]+\.(remote|merge|vscode-merge-base)|user\.(name|email))$"),
                    "Nonstandard repository configuration. Use the installation's own updater.");
        }
        internal Task<string> Head(string dir) { return Git(dir,"rev-parse HEAD"); }

        internal async Task<UpdatePlan> Check(string key,AppSettings s)
        {
            if(key=="ollama") return await Ollama(s);
            bool comfy=key=="comfy";
            string dir=Path.GetFullPath(comfy?s.ComfyDirectory:s.TavernDirectory);
            Need(File.Exists(Path.Combine(dir,comfy?"main.py":"server.js")),"The configured installation does not contain its server entry point.");
            DirectoryInfo parent=Directory.GetParent(dir);
            Need(parent!=null,"Invalid installation directory.");
            string container=parent.FullName;
            if(comfy && parent.Name.Equals("Packages",StringComparison.OrdinalIgnoreCase))
            {
                string data=parent.Parent.FullName;
                Need(File.Exists(Path.Combine(data,"settings.json")) &&
                    (File.Exists(Path.Combine(data,".sm-portable")) || File.Exists(Path.Combine(data,"StabilityMatrix.db"))),
                    "Package manager could not be verified. Use the owning application's updater.");
                string manager=Path.Combine(Directory.GetParent(data).FullName,"StabilityMatrix.exe");
                Need(File.Exists(manager),"Open Stability Matrix and update this package from its Packages screen. Manager executable was not found beside the data directory.");
                await CheckRepository(dir);
                return new UpdatePlan {Method="Stability Matrix package update",Before=await Head(dir),Manager=manager};
            }
            bool portable=comfy && File.Exists(Path.Combine(container,@"python_embeded\python.exe"));
            Need(Directory.Exists(Path.Combine(dir,".git")) || File.Exists(Path.Combine(dir,".git")),"Unsupported installation. Could not verify a Git checkout or its package manager.");
            await CheckRepository(dir);
            Need(EqualPath(await Git(dir,"rev-parse --show-toplevel"),dir),"The configured folder is not the repository root.");
            string origin=(await Git(dir,"remote get-url origin")).TrimEnd('/');
            string official=comfy?@"(?:comfyanonymous|Comfy-Org)/ComfyUI":@"SillyTavern/SillyTavern";
            Need(Regex.IsMatch(origin,@"^https://github\.com/"+official+@"(?:\.git)?$",RegexOptions.IgnoreCase),"The origin is not the official upstream repository.");
            string before=await Head(dir);
            string target,reference,trackingRef=null,trackingAtCheck=null;
            if(portable)
            {
                Need(File.Exists(Path.Combine(container,@"update\update_comfyui_stable.bat")),"Portable layout is incomplete. Stable updater marker missing.");
                string tags=await Git(dir,"ls-remote --tags --refs "+origin);
                var stable=Regex.Matches(tags,@"(?m)^([0-9a-f]{40})\s+refs/tags/(v(\d+\.\d+\.\d+))\s*$")
                    .Cast<Match>().OrderByDescending(m=>new Version(m.Groups[3].Value)).FirstOrDefault();
                Need(stable!=null,"No stable ComfyUI tag was found.");
                reference="refs/tags/"+stable.Groups[2].Value;
                string tagLines=await Git(dir,"ls-remote "+origin+" "+reference+" "+reference+"^{}");
                target=tagLines.Split('\n').Last().Split('\t')[0].Trim();
            }
            else
            {
                string branch=await Git(dir,"symbolic-ref --short HEAD");
                Need(Regex.IsMatch(branch,@"^[A-Za-z0-9][A-Za-z0-9._/-]*$"),"Unsupported branch name.");
                Need(await Git(dir,"check-ref-format refs/remotes/origin/"+branch)=="","Unsupported branch name.");
                Need(await Git(dir,"rev-parse --abbrev-ref @{u}")=="origin/"+branch,"Branch must track its matching official origin branch.");
                reference="refs/heads/"+branch;
                string remote=await Git(dir,"ls-remote --exit-code "+origin+" "+reference);
                target=remote.Split('\t')[0].Trim();
                Need(Regex.IsMatch(target,"^[0-9a-f]{40}$"),"Unable to verify the upstream revision.");
                trackingRef="refs/remotes/origin/"+branch;
                trackingAtCheck=await Git(dir,"rev-parse --verify "+trackingRef+"^{commit}");
                Need(Regex.IsMatch(trackingAtCheck,"^[0-9a-f]{40}$"),"Unable to verify the matching remote-tracking reference.");
            }
            Need(Regex.IsMatch(target,"^[0-9a-f]{40}$"),"Unable to verify the upstream revision.");
            bool trackingRepair=trackingRef!=null && before==target && trackingAtCheck!=target;
            var plan=new UpdatePlan{Before=before,Target=target,Current=target==before && !trackingRepair,TrackingRepair=trackingRepair,
                Method=portable?"Portable ComfyUI • stable release in existing embedded Python":"Git fast-forward of "+reference};
            if(trackingRepair)plan.Method="Synchronize the validated origin/"+reference.Substring("refs/heads/".Length)+" tracking reference";
            string python=portable?Path.Combine(container,@"python_embeded\python.exe"):s.ProgramPath("comfy");
            if(comfy && !portable)
            {
                var scripts=Directory.GetParent(Path.GetFullPath(python));
                Need(File.Exists(python) && scripts!=null && scripts.Parent!=null && File.Exists(Path.Combine(scripts.Parent.FullName,"pyvenv.cfg")),
                    "Configure the existing ComfyUI virtual-environment Python before updating dependencies.");
            }
            plan.Install=async delegate {
                await CheckRepository(dir);
                Need(await Head(dir)==before,"The installed revision changed. Check again.");
                Need((await Git(dir,"status --porcelain --untracked-files=no")).Length==0,"Tracked files have local edits. Update stopped to preserve them.");
                string installTrackingRef=null,trackingBefore=null;
                if(!portable)
                {
                    string branch=reference.Substring("refs/heads/".Length);
                    Need(await Git(dir,"symbolic-ref --short HEAD")==branch,"The checked-out branch changed. Check again.");
                    Need(await Git(dir,"rev-parse --abbrev-ref @{u}")=="origin/"+branch,"Branch must track its matching official origin branch.");
                    Need((await Git(dir,"remote get-url origin")).TrimEnd('/')==origin,"The validated origin changed. Check again.");
                    installTrackingRef="refs/remotes/origin/"+branch;
                    trackingBefore=await Git(dir,"rev-parse --verify "+installTrackingRef+"^{commit}");
                    Need(Regex.IsMatch(trackingBefore,"^[0-9a-f]{40}$"),"Unable to verify the matching remote-tracking reference.");
                }
                await Git(dir,"fetch --no-tags "+origin+" "+reference);
                Need(await Git(dir,"rev-parse FETCH_HEAD^{commit}")==target,"The remote revision changed. Check again.");
                if(installTrackingRef!=null) await Git(dir,"merge-base --is-ancestor "+trackingBefore+" "+target);
                await Git(dir,"merge-base --is-ancestor "+before+" "+target);
                string changes=await Git(dir,"diff --no-renames --name-only "+before+" "+target);
                string[] paths=changes.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries);
                foreach(string file in paths)
                {
                    Need(!file.StartsWith("\"") && !Path.IsPathRooted(file),"Unusual upstream filename. Review the update manually.");
                    bool personal=Regex.IsMatch(file,@"^(?:data/|models/|user/|custom_nodes/|output/|input/|workflows/|extensions/|public/scripts/extensions/third-party/|config\.ya?ml$|extra_model_paths\.yaml$)",RegexOptions.IgnoreCase);
                    Need(!personal || !File.Exists(Path.Combine(dir,file)),"Upstream touches an existing protected file: "+file+". Review the change manually.");
                }
                if(before!=target) await Git(dir,"merge --ff-only --no-overwrite-ignore "+target);
                Need(await Head(dir)==target,"Could not verify the updated revision.");
                if(installTrackingRef!=null)
                {
                    string branch=reference.Substring("refs/heads/".Length);
                    Need(await Git(dir,"symbolic-ref --short HEAD")==branch &&
                         await Git(dir,"rev-parse --abbrev-ref @{u}")=="origin/"+branch &&
                         (await Git(dir,"remote get-url origin")).TrimEnd('/')==origin,
                         "The validated remote-tracking reference changed. The update was installed, but its tracking reference was not advanced.");
                    await Git(dir,"update-ref "+installTrackingRef+" "+target+" "+trackingBefore);
                    Need(await Git(dir,"rev-parse --verify "+installTrackingRef+"^{commit}")==target,"Could not verify the updated remote-tracking reference.");
                }
                if(comfy && paths.Any(f=>f.Equals("requirements.txt",StringComparison.OrdinalIgnoreCase)))
                    await Command(python,"-s -m pip install --disable-pip-version-check -r requirements.txt",dir);
            };
            return plan;
        }

        internal static UpdatePlan ParsePackage(string listing)
        {
            var m=Regex.Match(listing,@"(?im)^[^\r\n]*?\sOllama\.Ollama\s+(\d[\w.+-]*)(?:\s+(\d[\w.+-]*))?(?:\s+winget)?[ \t]*\r?$");
            Need(m.Success,"WinGet could not identify installed and available versions of Ollama.");
            return new UpdatePlan{Method="Official Ollama Windows installer via WinGet",Before=m.Groups[1].Value,
                Target=m.Groups[2].Value,Current=!m.Groups[2].Success || m.Groups[1].Value==m.Groups[2].Value};
        }
        async Task<UpdatePlan> Ollama(AppSettings s)
        {
            string exe=s.ProgramPath("ollama"), dir=Path.GetDirectoryName(exe);
            Need(File.Exists(Path.Combine(dir,"unins000.exe")) && File.Exists(Path.Combine(dir,"ollama app.exe")),
                "The PATH executable could not be matched to the Ollama Windows installer layout. Standalone ZIP installations require manual updating.");
            const string list="list --id Ollama.Ollama --exact --source winget --disable-interactivity";
            var plan=ParsePackage(await Command("winget.exe",list,dir));

            // Go CLI builds sometimes omit PE version metadata. Match the registered installation directory as well.
            const string uninstall=@"Software\Microsoft\Windows\CurrentVersion\Uninstall";
            bool registered=false;
            foreach(var hive in new[]{Microsoft.Win32.Registry.CurrentUser,Microsoft.Win32.Registry.LocalMachine})
            using(var root=hive.OpenSubKey(uninstall))
            {
                if(root==null) continue;
                foreach(string sub in root.GetSubKeyNames())
                using(var item=root.OpenSubKey(sub))
                {
                    if(item==null) continue;
                    string name=Convert.ToString(item.GetValue("DisplayName"));
                    string place=Convert.ToString(item.GetValue("InstallLocation"));
                    if(name.StartsWith("Ollama",StringComparison.OrdinalIgnoreCase) && place.Length>0 && EqualPath(place,dir) &&
                        Convert.ToString(item.GetValue("DisplayVersion"))==plan.Before) registered=true;
                }
            }
            Need(registered,"The registered Ollama version and directory do not match the PATH installation.");
            plan.Install=async delegate {
                await Command("winget.exe","upgrade --id Ollama.Ollama --exact --version "+plan.Target+" --source winget --disable-interactivity",dir);
                Need(ParsePackage(await Command("winget.exe",list,dir)).Before==plan.Target,"Installer returned, but the target version was not verified.");
            };
            return plan;
        }
    }

    public partial class MainForm
    {
        readonly Label updateStatus=new Label{Text="Ready",AutoSize=true};
        readonly TextBox updateOutput=new ArcaneLogView{Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,
            BackColor=Color.FromArgb(14,17,22),ForeColor=Color.Gainsboro,Dock=DockStyle.Fill};
        void EnableSettings(Control container,bool enabled)
        {
            foreach(Control child in container.Controls)
            {
                if(child is Button || child is CheckBox || (child is TextBox && child!=updateOutput)) child.Enabled=enabled;
                else if(child.HasChildren) EnableSettings(child,enabled);
            }
        }
        FlowLayoutPanel serviceUpdateActions;
        void MaintenanceLayout(TableLayoutPanel grid)
        {
            Action<Control,int> add=delegate(Control c,int height) {
                int row=grid.RowCount++; grid.RowStyles.Add(new RowStyle(SizeType.Absolute,height));
                grid.Controls.Add(c,0,row); grid.SetColumnSpan(c,2);
            };
            Section(grid,"Managed Service Updates");
            var buttons=serviceUpdateActions=new FlowLayoutPanel{Name="ServiceUpdateActions",Dock=DockStyle.Fill};
            foreach(string key in new[]{"tavern","ollama","comfy"})
            {
                Service service=services[key];
                var b=MakeButton("Update "+service.Name,ButtonRole.Secondary,150);
                b.Click+=async delegate {await Run(()=>Maintain(service));};
                buttons.Controls.Add(b);
            }
            add(buttons,46); add(updateStatus,28); add(updateOutput,150);
        }
        void UpdateLine(string line)
        {
            if(line.Length>4096)line=line.Substring(0,4096);
            if(InvokeRequired) { Invoke(new Action<string>(UpdateLine),line); return; }
            if(updateOutput.TextLength>90000) updateOutput.Text=updateOutput.Text.Substring(45000);
            updateOutput.AppendText(line+Environment.NewLine);
        }
        protected virtual bool ConfirmUpdate(string message)
        { return MessageBox.Show(this,message,Text,MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes; }

        CancellationTokenSource maintenanceCancel;
        internal Func<string,AppSettings,Task<UpdatePlan>> UpdateCheckOverride {get;set;}
        async Task Maintain(Service s)
        {
            updateOutput.Clear();
            using(var cancel=new CancellationTokenSource()){
                maintenanceCancel=cancel;
                try{
                    using(var timer=new System.Windows.Forms.Timer{Interval=1000}){
                        var elapsed=Stopwatch.StartNew();
                        timer.Tick+=delegate{
                            string label=updateStatus.Text.Split('|')[0].TrimEnd();
                            updateStatus.Text=label+" | "+(int)elapsed.Elapsed.TotalSeconds+"s elapsed";
                        };
                        timer.Start();
                        await MaintainCore(s,cancel.Token);
                    }
                }finally{maintenanceCancel=null;}
            }
        }
        async Task MaintainCore(Service s,CancellationToken token){
            var updater=new Updates(UpdateLine,token);
            try
            {
                if(settings.Problem(s.Key)!=null) throw new IOException(settings.Problem(s.Key));
                updateStatus.Text="Checking "+s.Name+"…";
                var plan=await (UpdateCheckOverride==null?updater.Check(s.Key,settings):UpdateCheckOverride(s.Key,settings));
                token.ThrowIfCancellationRequested();
                if(plan.Current){updateStatus.Text=s.Name+" is up to date.";return;}
                UpdateLine(plan.Method+" | Installed: "+plan.Before);
                if(plan.TrackingRepair)
                {
                    if(!ConfirmUpdate(s.Name+" is already at the verified upstream revision. Synchronize its origin tracking reference?\n\nThis changes only the matching Git reference; application files and user data are not changed."))
                    {updateStatus.Text="Cancelled before tracking reference synchronization.";return;}
                    updateStatus.Text="Synchronizing "+s.Name+" tracking reference…";
                    await plan.Install();
                    token.ThrowIfCancellationRequested();
                    updateStatus.Text=s.Name+" is up to date. Tracking reference synchronized.";
                    UpdateLine(updateStatus.Text);
                    return;
                }
                bool matrix=plan.Manager!=null;
                if(matrix)
                {
                    UpdateLine("Open your installed Stability Matrix from the Windows Start menu.");
                    if(!ConfirmUpdate("Open your installed Stability Matrix yourself. In Stability Matrix, open Packages → ComfyUI → Check for Updates. Is an update available that you want to install?"))
                    { updateStatus.Text="Manager check finished. No update requested.";return; }
                }
                else if(!ConfirmUpdate("Update "+s.Name+" from "+plan.Before+" to "+plan.Target+" using "+plan.Method+"?\n\nA running server will stop. Active generation may be interrupted. Installation commands stop after 30 minutes. Cancelling or timing out can leave partial changes."))
                {updateStatus.Text="Cancelled before installation.";return;}
                var observed=await Inspect(s);
                token.ThrowIfCancellationRequested();
                if(observed.Problem!=null || (observed.Pid!=0 && !observed.Healthy) || observed.PendingPid!=0 ||
                    (observed.Pid==0 && LauncherAlive(s))) throw new IOException("Cannot confirm a stable server state. "+observed.Problem);
                bool wasOnline=observed.Healthy;
                if(wasOnline) UpdateLine("Stopping "+s.Name+" for maintenance.");
                if(wasOnline && !await StopWithIntent(s,"Maintenance stop requested")) throw new IOException("Server shutdown was unsuccessful. Update cancelled.");
                var stopped=await Inspect(s);
                token.ThrowIfCancellationRequested();
                if(stopped.Pid!=0 || stopped.PendingPid!=0 || stopped.Problem!=null) throw new IOException("Server port is not free. Update cancelled.");
                updateStatus.Text="Updating "+s.Name+"…";
                if(matrix)
                {
                    UpdateLine("Use Update on the ComfyUI card. Package installation progress is displayed in Stability Matrix.");
                    if(!ConfirmUpdate("Click Update on the ComfyUI card in Stability Matrix. Wait for completion there.\n\nDid the package update finish successfully?"))
                        throw new IOException("Manager update was not confirmed. Check the package console.");
                    await updater.CheckRepository(settings.Root(s.Key));
                    string after=await updater.Head(settings.Root(s.Key));
                    if(after==plan.Before) throw new IOException("The ComfyUI revision is unchanged. An update could not be verified.");
                    UpdateLine("Installed revision: "+after);
                }
                else await plan.Install();
                token.ThrowIfCancellationRequested();
                if(wasOnline)
                {
                    await StartService(s);
                    if(s.Status!=State.Ready) throw new IOException("Update installed. Server readiness was not restored. See the service log.");
                }
                else
                {
                    var now=await Inspect(s);
                    if(now.Problem!=null || now.PendingPid!=0 || (now.Pid!=0 && !await StopWithIntent(s,"Maintenance stop requested")))
                        throw new IOException("Update installed. Could not verify or restore the previous offline state.");
                }
                updateStatus.Text=s.Name+" update verified.";UpdateLine(updateStatus.Text);
            }
            catch(OperationCanceledException ex){Interrupted("Maintenance cancelled.",ex);return;}
            catch(TimeoutException ex){Interrupted("Maintenance timed out.",ex);return;}
            catch(Exception ex){updateStatus.Text="Maintenance incomplete — see output.";UpdateLine(ex.Message);UpdateLine("Check the service tab for its current state before retrying.");}
            await RefreshStates();
        }
        void Interrupted(string status,Exception ex){
            updateStatus.Text=status;
            UpdateLine(status+" "+ex.Message);
            UpdateLine("Check the service and any separate installer before restarting or retrying. Changes may be incomplete.");
        }
    }
}
