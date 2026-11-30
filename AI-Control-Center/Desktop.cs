using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace AIControlCenter
{
    internal static class Frontend
    {
        internal static string Address(string host,int port)
        {
            if((host??"").Any(Char.IsControl)) throw new ArgumentException("Invalid hostname.");
            if(port<1 || port>65535) throw new ArgumentOutOfRangeException("port");
            Uri uri;
            host=(host??"").Trim();
            if(!Uri.TryCreate(host.Contains("://")?host:"http://"+host,UriKind.Absolute,out uri) ||
               (uri.Scheme!="http" && uri.Scheme!="https") || uri.UserInfo!="" || uri.Query!="" || uri.Fragment!="" || uri.AbsolutePath!="/")
                throw new ArgumentException("Enter a hostname or HTTP(S) address. Use the port field for the server port.");
            return new UriBuilder(uri){Port=port}.Uri.AbsoluteUri;
        }
        internal static string Chrome()
        {
            foreach(var root in new[]{Registry.CurrentUser,Registry.LocalMachine})
            using(var key=root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\chrome.exe"))
            {
                string file=key==null?"":Convert.ToString(key.GetValue("")).Trim('"');
                if(Safety.PlainLocal(file) && String.Equals(Path.GetFileName(file),"chrome.exe",StringComparison.OrdinalIgnoreCase) && File.Exists(file)) return file;
            }
            foreach(var folder in new[]{Environment.SpecialFolder.ProgramFiles,Environment.SpecialFolder.ProgramFilesX86,Environment.SpecialFolder.LocalApplicationData})
            {
                string file=Path.Combine(Environment.GetFolderPath(folder),@"Google\Chrome\Application\chrome.exe");
                if(Safety.PlainLocal(file) && String.Equals(Path.GetFileName(file),"chrome.exe",StringComparison.OrdinalIgnoreCase) && File.Exists(file)) return file;
            }
            return null;
        }
        internal static async Task Launch(string url,bool app,Func<string> find,Func<ProcessStartInfo,Task> launch)
        {
            if(app)
            {
                try
                {
                    string chrome=find();
                    if(chrome!=null) { await launch(new ProcessStartInfo(chrome,"--app=\""+url+"\""){UseShellExecute=false}); return; }
                }
                catch(System.ComponentModel.Win32Exception) {}
                catch(InvalidOperationException) {}
                catch(UnauthorizedAccessException) {}
                catch(System.Security.SecurityException) {}
            }
            await launch(new ProcessStartInfo(url){UseShellExecute=true});
        }
    }

    public partial class MainForm
    {
        string lastUrl;
        readonly Stopwatch lastOpened=new Stopwatch();
        readonly WindowsForChrome chromeWindows=new WindowsForChrome();
        async void OpenFrontend(Service service)
        {
            try
            {
                bool tavern=service.Key=="tavern";
                string url=Frontend.Address(tavern?settings.TavernHost:settings.ComfyHost,service.Port);
                if(lastUrl==url && lastOpened.IsRunning && lastOpened.ElapsedMilliseconds<1800) return;
                lastUrl=url; lastOpened.Restart();
                await Frontend.Launch(url,tavern?settings.TavernAppMode:settings.ComfyAppMode,Frontend.Chrome,
                    async info=>{if(info.UseShellExecute) {using(Process p=Process.Start(info)) {}} else await chromeWindows.Launch(service.Name,url,info);});
                lastUrl=url; lastOpened.Restart();
            }
            catch(Exception ex) { MessageBox.Show(this,ex.Message,"Open "+service.Name); }
        }
        readonly Label systemMetrics=new Label {AutoSize=true,Location=new Point(0,42)};
        [StructLayout(LayoutKind.Sequential)]
        class MemoryStatus
        {
            public uint Length=64,Load;
            public ulong Total,Available,PageTotal,PageAvailable,VirtualTotal,VirtualAvailable,Extended;
        }
        [DllImport("kernel32")] static extern bool GlobalMemoryStatusEx([In,Out] MemoryStatus status);
        [DllImport("kernel32")] static extern bool GetSystemTimes(out long idle,out long kernel,out long user);
        long lastIdle,lastTotal;
        void RefreshSystem()
        {
            long idle,kernel,user;
            string cpu="CPU …";
            if(GetSystemTimes(out idle,out kernel,out user))
            {
                long total=kernel+user;
                if(lastTotal>0 && total>lastTotal) {
                    int load=(int)Math.Round(Math.Max(0,Math.Min(100,100*(1-(double)(idle-lastIdle)/(total-lastTotal)))));
                    cpu="CPU "+load+"%";cpuMeter.Value=load;cpuMeter.Invalidate();
                }
                lastTotal=total; lastIdle=idle;
            }
            var mem=new MemoryStatus();
            systemMetrics.Text=cpu;
            if(GlobalMemoryStatusEx(mem) && mem.Total>0) {
                ramLabel.Text="RAM "+((mem.Total-mem.Available)/1073741824.0).ToString("0.0")+" / "+(mem.Total/1073741824.0).ToString("0.0")+" GB";
                ramMeter.Value=(int)(100.0*(mem.Total-mem.Available)/mem.Total);ramMeter.Invalidate();
            } else {ramLabel.Text="RAM unavailable";ramMeter.Value=0;ramMeter.Invalidate();}
        }
    }
}
