using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.ServiceProcess;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace AIControlCenter
{
    public partial class MainForm
    {
        Button launchVpn;
        string desktopPath, trayState="Unknown", serviceState="Unknown";
        readonly Stopwatch launchAge=new Stopwatch();

        internal virtual string VpnDesktopPath(string cli)
        {
            if(cli==null)return null;
            string path=String.IsNullOrWhiteSpace(settings.VpnTray)?Path.Combine(Path.GetDirectoryName(cli),"tailscale-ipn.exe"):settings.VpnTray;
            return Safety.PlainLocal(path) && File.Exists(path)?path:null;
        }
        internal virtual string ReadTray(string path)
        {
            if(path==null)return "Unavailable";
            bool unknown=false;
            int session;
            using(var self=Process.GetCurrentProcess())session=self.SessionId;
            foreach(Process candidate in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(path)))
            using(candidate)
            {
                try
                {
                    if(candidate.SessionId==session && String.Equals(candidate.MainModule.FileName,path,StringComparison.OrdinalIgnoreCase))
                        return "Running";
                }
                catch(InvalidOperationException) {}
                catch(Win32Exception){unknown=true;}
            }
            return unknown?"Unknown":"Closed";
        }
        internal virtual string ReadDaemon()
        {
            try{using(var service=new ServiceController("Tailscale"))return service.Status.ToString();}
            catch(InvalidOperationException){return "Unknown";}
            catch(Win32Exception){return "Unknown";}
        }
        internal virtual void StartDaemon()
        {
            using(var service=new ServiceController("Tailscale"))
                if(service.Status==ServiceControllerStatus.Stopped)service.Start();
        }
        internal virtual void OpenTray(string path)
        {
            using(Process p=Process.Start(new ProcessStartInfo(path,settings.VpnTrayArgs??""){UseShellExecute=false,WorkingDirectory=String.IsNullOrEmpty(settings.VpnWork)?Path.GetDirectoryName(path):settings.VpnWork})){}
        }
        Task LaunchTray(){return LaunchTrayCore(System.Threading.CancellationToken.None);}
        async Task LaunchTrayCore(System.Threading.CancellationToken token)
        {
            desktopPath=VpnDesktopPath(LocateVpn());
            if(desktopPath==null)throw new IOException("The Tailscale desktop application was not found beside its CLI.");
            trayState=await Task.Run(()=>ReadTray(desktopPath));
            if(trayState=="Running"){VpnLine("Tailscale is already running in the notification area.");return;}
            if(trayState=="Unknown")throw new IOException("Cannot verify the existing Tailscale tray process for this Windows session.");
            if(!launchAge.IsRunning || launchAge.Elapsed.TotalSeconds>=5)
            {
                token.ThrowIfCancellationRequested();OpenTray(desktopPath);
                launchAge.Restart();
            }
            var wait=Stopwatch.StartNew();
            do
            {
                await Task.Delay(200,token);
                trayState=await Task.Run(()=>ReadTray(desktopPath));
                if(trayState=="Running"){VpnLine("Tailscale is running in the Windows notification area.");return;}
            }while(wait.Elapsed.TotalSeconds<4);
            throw new IOException("Windows accepted the launch request, but the Tailscale tray process could not be verified.");
        }
        async Task PrepareVpn(System.Threading.CancellationToken token)
        {
            if(LocateVpn()==null)throw new IOException("Tailscale CLI missing. Check the installation or PATH.");
            if(serviceState=="Stopped")
            {
                VpnLine("Starting the Tailscale Windows service.");
                try{token.ThrowIfCancellationRequested();await Task.Run((Action)StartDaemon,token);}
                catch(OperationCanceledException){throw;}
                catch(Exception ex){throw new IOException("Windows could not start the Tailscale service. Check permission to start it in Windows Services. "+ex.GetBaseException().Message);}
            }
            token.ThrowIfCancellationRequested();if(desktopPath!=null && trayState=="Closed") await LaunchTrayCore(token);
            var timer=Stopwatch.StartNew();
            do
            {
                await RefreshVpnCore(token);token.ThrowIfCancellationRequested();
                if(vpn.BackendState!=null && vpn.BackendState!="Starting" && vpn.BackendState!="NoState")return;
                if(serviceState!="StartPending" && serviceState!="Stopped" && vpn.BackendState==null && timer.Elapsed.TotalSeconds>=3)return;
                await Task.Delay(300,token);
            }while(timer.Elapsed.TotalSeconds<Math.Max(2,settings.StartupTimeoutSeconds));
        }
        async Task ReadVpnComponents(string cli,System.Threading.CancellationToken token)
        {
            string path=VpnDesktopPath(cli);
            string tray=await Task.Run(()=>ReadTray(path));token.ThrowIfCancellationRequested();
            string daemon=cli==null?"Unavailable":await Task.Run((Func<string>)ReadDaemon);
            token.ThrowIfCancellationRequested();desktopPath=path;trayState=tray;serviceState=daemon;
            if(daemon=="Running" || daemon=="Stopped")events.Record(Area.Tailscale,daemon=="Running"?Decision.VpnServiceRunning:Decision.VpnServiceStopped,false);
        }
    }
}
