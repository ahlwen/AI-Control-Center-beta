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
        async Task LaunchTray()
        {
            desktopPath=VpnDesktopPath(LocateVpn());
            if(desktopPath==null)throw new IOException("The Tailscale desktop application was not found beside its CLI.");
            trayState=await Task.Run(()=>ReadTray(desktopPath));
            if(trayState=="Running"){VpnLine("Tailscale is already running in the notification area.");return;}
            if(trayState=="Unknown")throw new IOException("Cannot verify the existing Tailscale tray process for this Windows session.");
            if(!launchAge.IsRunning || launchAge.Elapsed.TotalSeconds>=5)
            {
                OpenTray(desktopPath);
                launchAge.Restart();
            }
            var wait=Stopwatch.StartNew();
            do
            {
                await Task.Delay(200);
                trayState=await Task.Run(()=>ReadTray(desktopPath));
                if(trayState=="Running"){VpnLine("Tailscale is running in the Windows notification area.");return;}
            }while(wait.Elapsed.TotalSeconds<4);
            throw new IOException("Windows accepted the launch request, but the Tailscale tray process could not be verified.");
        }
        async Task PrepareVpn()
        {
            if(LocateVpn()==null)throw new IOException("Tailscale CLI missing. Check the installation or PATH.");
            if(serviceState=="Stopped")
            {
                VpnLine("Starting the Tailscale Windows service.");
                try{await Task.Run((Action)StartDaemon);}
                catch(Exception ex){throw new IOException("Windows could not start the Tailscale service. Check permission to start it in Windows Services. "+ex.GetBaseException().Message);}
            }
            if(desktopPath!=null && trayState=="Closed") await LaunchTray();
            var timer=Stopwatch.StartNew();
            do
            {
                await RefreshVpn();
                if(vpn.BackendState!=null && vpn.BackendState!="Starting" && vpn.BackendState!="NoState")return;
                if(serviceState!="StartPending" && serviceState!="Stopped" && vpn.BackendState==null && timer.Elapsed.TotalSeconds>=3)return;
                await Task.Delay(300);
            }while(timer.Elapsed.TotalSeconds<Math.Max(2,settings.StartupTimeoutSeconds));
        }
        async Task ReadVpnComponents(string cli)
        {
            desktopPath=VpnDesktopPath(cli);
            trayState=await Task.Run(()=>ReadTray(desktopPath));
            serviceState=cli==null?"Unavailable":await Task.Run((Func<string>)ReadDaemon);
        }
    }
}
