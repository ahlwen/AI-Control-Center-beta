using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace AIControlCenter
{
    [DataContract]
    internal class VpnStatus
    {
        [DataMember] public string BackendState {get;set;}
        [DataMember] public string[] TailscaleIPs {get;set;}
        internal string IPv4
        {
            get
            {
                if(BackendState!="Running" || TailscaleIPs==null) return null;
                return TailscaleIPs.FirstOrDefault(ip=>{
                    IPAddress parsed;
                    return IPAddress.TryParse(ip,out parsed) && parsed.AddressFamily==AddressFamily.InterNetwork;
                });
            }
        }
        internal static VpnStatus Parse(string json)
        {
            using(var stream=new MemoryStream(Encoding.UTF8.GetBytes(json)))
            {
                var status=(VpnStatus)new DataContractJsonSerializer(typeof(VpnStatus)).ReadObject(stream);
                if(status==null || string.IsNullOrEmpty(status.BackendState)) throw new IOException("Unrecognized Tailscale status.");
                return status;
            }
        }
    }
    public partial class MainForm
    {
        readonly Button vpnStart=new ArcaneButton(), vpnStop=new ArcaneButton();
        Button copyRemote;
        readonly Label vpnIndicator=new ArcaneStatusIndicator{AutoSize=true,Font=new Font("Segoe UI Semibold",13F)};
        readonly Label vpnDetail=new Label{Dock=DockStyle.Fill,AutoEllipsis=true};
        readonly TextBox vpnLog=new ArcaneLogView{Dock=DockStyle.Fill,ReadOnly=true,Multiline=true,ScrollBars=ScrollBars.Vertical,
            BackColor=Color.FromArgb(14,17,22),ForeColor=Color.Gainsboro,Font=new Font("Consolas",9F)};
        VpnStatus vpn=new VpnStatus();
        string lastVpnLine="";
        Task<CliResult> pendingChange, pendingProbe;
        bool pendingConnect;
        internal Func<string> LocateVpn;
        string ConfiguredVpn(){if(settings.Problem("tailscale")!=null)return null;string p=settings.ProgramPath("tailscale");return p==""?DefaultVpn():(File.Exists(p)?p:null);}
        internal static string DefaultVpn()
        {
            var dirs=new[]{Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)}
                .Select(d=>Path.Combine(d,"Tailscale"));
            foreach(string raw in dirs)
            {
                string dir=raw.Trim().Trim('"');
                if(!Path.IsPathRooted(dir)) continue;
                string path=Path.Combine(dir,"tailscale.exe");
                if(Safety.PlainLocal(path) && File.Exists(path)) return path;
            }
            return null;
        }
        class CliResult { public int Code; public string Output,Error; }
        async Task<CliResult> InvokeVpn(string exe,string args)
        {
            using(var p=new Process{StartInfo=new ProcessStartInfo(exe,args){WorkingDirectory=String.IsNullOrEmpty(settings.VpnWork)?Path.GetDirectoryName(exe):settings.VpnWork,UseShellExecute=false,CreateNoWindow=true,
                RedirectStandardOutput=true,RedirectStandardError=true,RedirectStandardInput=true}})
            {
                p.Start(); p.StandardInput.Close();
                var stdout=Safety.ReadLimited(p.StandardOutput,262144); var stderr=Safety.ReadLimited(p.StandardError,16384);
                bool probe=args.StartsWith("status ",StringComparison.Ordinal);
                if(probe && !await Task.Run(()=>p.WaitForExit(3000)).ConfigureAwait(false)) {
                    try {p.Kill();}catch(InvalidOperationException){}
                    throw new IOException("Tailscale status probe timed out.");
                }
                await Task.Run(()=>p.WaitForExit()).ConfigureAwait(false);
                await Task.WhenAll(stdout,stderr).ConfigureAwait(false);
                return new CliResult{Code=p.ExitCode,Output=await stdout.ConfigureAwait(false),Error=await stderr.ConfigureAwait(false)};
            }
        }
        static string Diagnostic(string raw)
        {
            string detail=(raw??"").Trim();
            if(detail.Length>500) detail=detail.Substring(0,500);
            if(detail.IndexOf("denied",StringComparison.OrdinalIgnoreCase)>=0 || detail.IndexOf("permission",StringComparison.OrdinalIgnoreCase)>=0)
                return "Permission denied. Use the Windows account allowed to control Tailscale.";
            if(detail.IndexOf("login",StringComparison.OrdinalIgnoreCase)>=0 || detail.IndexOf("log in",StringComparison.OrdinalIgnoreCase)>=0)
                return "Sign in from the Tailscale tray app, then retry.";
            return "Check that the Tailscale Windows service is running.";
        }
        void VpnLine(string line)
        {
            if(vpnLog.TextLength>30000) vpnLog.Text=vpnLog.Text.Substring(15000);
            vpnLog.AppendText("["+DateTime.Now.ToString("HH:mm:ss")+"] "+line+Environment.NewLine);
        }
        void VpnDisplay(string state,string detail)
        {
            if(vpnIndicator.Text!=state)events.Record(Area.Tailscale,state=="Unknown"?Decision.IdentityUncertain:Decision.StateChanged,true);
            vpnIndicator.Text=state;
            vpnIndicator.ForeColor=ArcaneTheme.Status(state);
            vpnDetail.Text=vpnOutcome="Desktop: "+trayState+"   |   Service: "+serviceState+"   |   "+detail;
            string line=state=="Connected"?"Online | VPN connected.":state+" | "+detail;
            if(line!=lastVpnLine){VpnLine(line);lastVpnLine=line;}
        }
        Task RefreshVpn(){return RefreshVpnCore(System.Threading.CancellationToken.None);}
        async Task RefreshVpnCore(System.Threading.CancellationToken token)
        {
            try
            {
                string exe=LocateVpn();
                await ReadVpnComponents(exe,token);token.ThrowIfCancellationRequested();vpn=new VpnStatus();
                if(serviceState=="Stopped"){VpnDisplay("Offline","Tailscale installed. Windows service stopped.");return;}
                if(exe==null){VpnDisplay(settings.ManageVpn?"Not Installed":"Not Configured",settings.ManageVpn?("Tailscale CLI missing or unavailable. "+settings.Problem("tailscale")+" Configure or scan in Settings."):"Management is off.");return;}
                if(pendingProbe==null) pendingProbe=InvokeVpn(exe,"status --json --peers=false");
                if(await Task.WhenAny(pendingProbe,Task.Delay(2500,token))!=pendingProbe)
                {token.ThrowIfCancellationRequested();VpnDisplay("Unknown","VPN status unavailable. Waiting for the local service.");return;}
                var completed=pendingProbe; pendingProbe=null;
                var r=await completed;token.ThrowIfCancellationRequested();
                // Some versions return valid backend JSON with a nonzero code when stopped or signed out.
                if(!r.Output.TrimStart().StartsWith("{")) throw new IOException(Diagnostic(r.Error+" "+r.Output));
                vpn=VpnStatus.Parse(r.Output);
                events.Record(Area.Tailscale,vpn.BackendState=="Running"?Decision.Ready:vpn.BackendState=="Stopped"?Decision.Offline:vpn.BackendState=="Starting"?Decision.Starting:Decision.IdentityUncertain,false);
                switch(vpn.BackendState)
                {
                    case "Running": VpnDisplay("Connected","Tailscale IPv4: "+(vpn.IPv4??"not assigned"));break;
                    case "Stopped": VpnDisplay("Disconnected","VPN disconnected.");break;
                    case "NoState": VpnDisplay("Unknown","The backend has not reported its VPN state.");break;
                    case "Starting": VpnDisplay("Connecting","Waiting for the Tailscale backend.");break;
                    case "NeedsLogin": VpnDisplay("Sign-in required","Sign in from the Tailscale tray app. Status will refresh automatically.");break;
                    case "NeedsMachineAuth": VpnDisplay("Device approval required","Device approval required. Open the admin console or contact your tailnet administrator.");break;
                    default: VpnDisplay("Error","Unrecognized Tailscale backend state. Check the tray app.");break;
                }
            }
            catch(OperationCanceledException){throw;}catch(Exception ex){token.ThrowIfCancellationRequested();vpn=new VpnStatus();events.Record(Area.Tailscale,Decision.TransportFailure,false);VpnDisplay("Unknown","VPN status unavailable. "+Diagnostic(ex.Message));}
        }
        bool VpnIdle { get {return pendingChange==null || pendingChange.IsCompleted;} }
        string vpnOutcome="";
        bool CanConnectVpn {get{return VpnIdle && (vpn.BackendState=="Stopped" || serviceState=="Stopped" || (vpn.BackendState==null && trayState=="Closed"));}}
        bool CanDisconnectVpn {get{return VpnIdle && vpn.BackendState=="Running";}}
        void VpnControls(bool enabled)
        {
            launchVpn.Enabled=enabled && desktopPath!=null;
            vpnStart.Enabled=enabled && CanConnectVpn;
            vpnStop.Enabled=enabled && CanDisconnectVpn;
            copyRemote.Enabled=enabled && vpn.IPv4!=null;
        }
        internal string RemoteUrl()
        {
            if(vpn.IPv4==null) throw new InvalidOperationException("Connect Tailscale to obtain the PC's IPv4 address.");
            var front=new Uri(Frontend.Address(settings.TavernHost,services["tavern"].Port));
            return new UriBuilder(front.Scheme,vpn.IPv4,services["tavern"].Port).Uri.AbsoluteUri;
        }
        Task<bool> ChangeVpn(bool connect){return ChangeVpnCore(connect,System.Threading.CancellationToken.None);}
        async Task<bool> ChangeVpnCore(bool connect,System.Threading.CancellationToken token,bool freshlyObserved=false)
        {
            try
            {
                if(!freshlyObserved)await RefreshVpnCore(token);token.ThrowIfCancellationRequested();
                if(!settings.ManageVpn)return false;
                if(connect && VpnIdle && (serviceState=="Stopped" || trayState=="Closed" || serviceState=="StartPending")) await PrepareVpn(token);
                if(!connect && serviceState=="Stopped") return true;
                string desired=connect?"Running":"Stopped";
                if(vpn.BackendState==desired) return true;
                if(!connect && (vpn.BackendState=="NeedsLogin" || vpn.BackendState=="NeedsMachineAuth")) return true;
                if(!VpnIdle || vpn.BackendState!=(connect?"Stopped":"Running")) return false;
                string exe=LocateVpn();
                if(exe==null) throw new IOException("Tailscale CLI is unavailable.");
                int seconds=Math.Max(2,connect?settings.StartupTimeoutSeconds:settings.ShutdownTimeoutSeconds);
                var clock=Stopwatch.StartNew();
                VpnDisplay(connect?"Starting":"Stopping",connect?"Connecting with the saved Tailscale profile.":"Disconnecting remote access.");
                token.ThrowIfCancellationRequested();events.Record(Area.Tailscale,connect?Decision.VpnUpIssued:Decision.VpnDownIssued,true);pendingConnect=connect;pendingChange=InvokeVpn(exe,connect?"up":"down");if(presetCancel!=null)presetLaunchIssued=true;
                if(await Task.WhenAny(pendingChange,Task.Delay(TimeSpan.FromSeconds(seconds),token))!=pendingChange)
                    {token.ThrowIfCancellationRequested();throw new IOException("Tailscale has not finished. Check the tray app. No second command will run while the first is pending.");}
                var result=await pendingChange;
                if(result.Code!=0) {await RefreshVpnCore(token);token.ThrowIfCancellationRequested(); if(vpn.BackendState==desired)return true; throw new IOException(Diagnostic(result.Error+" "+result.Output));}
                do
                {
                    await RefreshVpnCore(token);token.ThrowIfCancellationRequested();
                    if(vpn.BackendState==desired) return true;
                    if(vpn.BackendState=="NeedsLogin" || vpn.BackendState=="NeedsMachineAuth") return false;
                    await Task.Delay(300,token);
                } while(clock.Elapsed.TotalSeconds<seconds);
                throw new IOException("Tailscale did not reach the requested connection state within the configured timeout.");
            }
            catch(OperationCanceledException){throw;}catch(Exception ex){VpnDisplay("Error",ex.Message);return false;}
        }
        async Task<string> VpnExitDecision(){
            if(!settings.DisconnectTailscaleOnExit || !settings.ManageVpn || LocateVpn()==null)return null;
            bool issued=false;
            using(var limit=new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(Math.Max(2,settings.ShutdownTimeoutSeconds)))){
                var token=limit.Token;
                try{
                    if(!VpnIdle){
                        // An earlier user command can outlive its UI timeout. Wait for it before deciding.
                        issued=!pendingConnect;
                        var previous=pendingChange;
                        await Task.WhenAny(previous,Task.Delay(System.Threading.Timeout.Infinite,token));
                        token.ThrowIfCancellationRequested();
                        try{await previous;}catch(Exception){ /* The new observation determines the result. */ }
                    }
                    // A probe left by the cancelled dashboard poll predates this exit request.
                    if(pendingProbe!=null){
                        var old=pendingProbe;
                        await Task.WhenAny(old,Task.Delay(TimeSpan.FromSeconds(4),token));
                        token.ThrowIfCancellationRequested();
                        if(!old.IsCompleted)return "The previous status request is still pending. No disconnect command was issued. Check the Windows service and retry.";
                        try{await old;}catch(Exception){ /* Discard the old observation. */ }
                        pendingProbe=null;
                    }
                    for(int attempt=0;attempt<2;attempt++){
                        await RefreshVpnCore(token);token.ThrowIfCancellationRequested();
                        if(serviceState=="Stopped" || vpn.BackendState=="Stopped" || vpn.BackendState=="NeedsLogin" || vpn.BackendState=="NeedsMachineAuth"){
                            events.Record(Area.Tailscale,Decision.VpnAlreadyOffline,true);return null;
                        }
                        if(vpn.BackendState=="Running" && VpnIdle && !issued){
                            issued=true;
                            if(await ChangeVpnCore(false,token,true)){
                                events.Record(Area.Tailscale,Decision.VpnDownVerified,true);return null;
                            }
                            break;
                        }
                        if(attempt==1 && vpn.BackendState=="NoState" && VpnIdle && !issued){
                            if(ConfirmCloseAnyway()){
                                events.Record(Area.Tailscale,Decision.VpnExitOverride,true);
                                return null;
                            }
                            // The user already chose to stay. Do not display a second warning.
                            return String.Empty;
                        }
                        if(attempt==0)await Task.Delay(300,token);
                    }
                }catch(OperationCanceledException){events.Record(Area.Tailscale,Decision.Timeout,true);}
            }
            events.Record(Area.Tailscale,Decision.VpnExitBlocked,true);
            return issued?"The disconnect command failed or the backend did not confirm disconnection. Check the Tailscale tab before retrying exit.":
                "Disconnect on exit is enabled, but the backend has not confirmed whether the VPN is active. No disconnect command was issued. Check Tailscale status and retry.";
        }
        internal virtual bool ConfirmCloseAnyway(){
            Show();WindowState=FormWindowState.Normal;
            using(var dialog=new Form{Text="Tailscale status unknown",StartPosition=FormStartPosition.CenterParent,
                FormBorderStyle=FormBorderStyle.FixedDialog,MinimizeBox=false,MaximizeBox=false,ShowInTaskbar=false,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink}){
                var layout=new TableLayoutPanel{AutoSize=true,Dock=DockStyle.Fill,Padding=new Padding(14),ColumnCount=1};
                layout.Controls.Add(new Label{AutoSize=true,MaximumSize=new Size(410,0),
                    Text="Tailscale has not reported whether the VPN is connected. Closing AI Control Center now will leave Tailscale as it is. Your Disconnect on exit setting will be kept."});
                var buttons=new FlowLayoutPanel{AutoSize=true,Anchor=AnchorStyles.Right,WrapContents=false};
                var stay=MakeButton("Stay open",ButtonRole.Primary,110);
                var close=MakeButton("Close anyway",ButtonRole.Secondary,125);
                stay.DialogResult=DialogResult.Cancel;close.DialogResult=DialogResult.OK;
                buttons.Controls.Add(stay);buttons.Controls.Add(close);layout.Controls.Add(buttons);dialog.Controls.Add(layout);
                dialog.AcceptButton=stay;dialog.CancelButton=stay;dialog.ActiveControl=stay;
                ArcaneTheme.Apply(dialog);
                return dialog.ShowDialog(this)==DialogResult.OK;
            }
        }
        void AddVpnTab()
        {
            var page=vpnPage=new TabPage("Tailscale"){BackColor=Color.FromArgb(25,29,36),ForeColor=ForeColor};
            var layout=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=4,Padding=new Padding(16)};
            foreach(int height in new[]{52,38,52})layout.RowStyles.Add(new RowStyle(SizeType.Absolute,height));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));page.Controls.Add(layout);
            var row=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=false};
            row.Controls.Add(vpnIndicator);
            foreach(var button in new[]{vpnStart,vpnStop})
            {
                bool start=button==vpnStart;
                button.Text=start?"Connect":"Disconnect";button.Width=110;button.Height=38;
                button.FlatStyle=FlatStyle.Flat;button.ForeColor=Color.White;
                ((ArcaneButton)button).SetRole(start?ButtonRole.Success:ButtonRole.Danger);
                button.Click+=async delegate { await Run(async delegate {await ChangeVpn(start);}); };
                row.Controls.Add(button);
            }
            launchVpn=MakeButton("Launch Tailscale",ButtonRole.Secondary,145);
            launchVpn.Click+=async delegate { await Run(async delegate {
                try {await LaunchTray();await RefreshVpn();}
                catch(Exception ex){VpnDisplay("Error","Launch failed. "+ex.GetBaseException().Message);}
            }); };
            row.Controls.Add(launchVpn);
            layout.Controls.Add(row,0,0);layout.Controls.Add(vpnDetail,0,1);
            var actions=new FlowLayoutPanel{Dock=DockStyle.Fill};
            copyRemote=MakeButton("Copy remote SillyTavern URL",ButtonRole.Secondary,215);
            copyRemote.Click+=async delegate { await Run(async delegate {await RefreshVpn(); try{Clipboard.SetText(RemoteUrl());VpnLine("Remote SillyTavern URL copied.");}catch(Exception ex){VpnLine(ex.Message);}}); };
            var admin=MakeButton("Open admin console",ButtonRole.Secondary,165);
            admin.Click+=delegate {OpenUrl("https://login.tailscale.com/admin/machines");};
            actions.Controls.Add(copyRemote);actions.Controls.Add(admin);layout.Controls.Add(actions,0,2);
            layout.Controls.Add(vpnLog,0,3);VpnDisplay("Checking","Looking for Tailscale.");
        }
    }
}
