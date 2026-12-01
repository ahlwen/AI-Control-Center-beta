using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;

namespace AIControlCenter
{
    internal class WindowsForChrome
    {
        delegate bool Visitor(IntPtr window,IntPtr data);
        [DllImport("user32")] static extern bool EnumWindows(Visitor visit,IntPtr data);
        [DllImport("user32")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32")] static extern bool ShowWindowAsync(IntPtr h,int command);
        [DllImport("user32")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr h,out int pid);
        [DllImport("user32",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h,StringBuilder title,int size);
        [DllImport("user32",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h,StringBuilder name,int size);
        readonly Dictionary<string,IntPtr> known=new Dictionary<string,IntPtr>();
        static HashSet<IntPtr> Snapshot()
        {
            var windows=new HashSet<IntPtr>();
            EnumWindows(delegate(IntPtr h,IntPtr ignored){if(IsWindowVisible(h)) windows.Add(h);return true;},IntPtr.Zero);
            return windows;
        }
        static bool Match(IntPtr h,string service,string chrome)
        {
            var name=new StringBuilder(256);
            GetClassName(h,name,256);
            if(name.ToString()!="Chrome_WidgetWin_1") return false;
            var title=new StringBuilder(512);
            GetWindowText(h,title,512);
            string text=title.ToString();
            if(text.IndexOf(service,StringComparison.OrdinalIgnoreCase)<0 || text.EndsWith(" - Google Chrome",StringComparison.OrdinalIgnoreCase)) return false;
            int pid; GetWindowThreadProcessId(h,out pid);
            try { using(var p=Process.GetProcessById(pid)) return String.Equals(p.MainModule.FileName,chrome,StringComparison.OrdinalIgnoreCase); }
            catch(InvalidOperationException){return false;} catch(ArgumentException){return false;} catch(System.ComponentModel.Win32Exception){return false;}
        }
        internal async Task Launch(string service,string url,ProcessStartInfo info)
        {
            IntPtr h;
            if(known.TryGetValue(url,out h) && IsWindowVisible(h) && Match(h,service,info.FileName))
            {
                if(IsIconic(h)) ShowWindowAsync(h,9);
                SetForegroundWindow(h);
                return;
            }
            var before=Snapshot();
            using(var p=Process.Start(info)) {}
            for(int i=0;i<6;i++)
            {
                await Task.Delay(400);
                var after=Snapshot();after.ExceptWith(before);
                foreach(var window in after)
                    if(Match(window,service,info.FileName)) {known[url]=window;return;}
            }
        }
    }
}
