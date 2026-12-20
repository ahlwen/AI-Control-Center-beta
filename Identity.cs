using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Management;

namespace AIControlCenter
{
    // Query the kernel's listener table. An inspection failure is never an empty table.
    internal static class Identity
    {
        internal static int[] Descendants(int root){
            var parents=new Dictionary<int,int>();
            using(var query=new ManagementObjectSearcher("SELECT ProcessId,ParentProcessId FROM Win32_Process"))
            using(var rows=query.Get())foreach(ManagementObject row in rows)try{parents[Convert.ToInt32(row["ProcessId"])]=Convert.ToInt32(row["ParentProcessId"]);}finally{row.Dispose();}
            var result=new HashSet<int>();var frontier=new HashSet<int>{root};bool changed;
            do{changed=false;foreach(var item in parents)if(frontier.Contains(item.Value)&&item.Key!=root&&result.Add(item.Key)){frontier.Add(item.Key);changed=true;}}while(changed);
            return result.ToArray();
        }
        [DllImport("iphlpapi")] static extern uint GetExtendedTcpTable(IntPtr table, ref int size, bool sort, int family, int type, int reserved);
        [DllImport("ntdll")] static extern int NtQueryInformationProcess(IntPtr process, int kind, IntPtr buffer, int size, out int written);
        [DllImport("kernel32", SetLastError=true)] static extern IntPtr OpenProcess(int access, bool inherit, int pid);
        [DllImport("kernel32")] static extern bool CloseHandle(IntPtr handle);
        [DllImport("kernel32", CharSet=CharSet.Unicode, SetLastError=true)]
        static extern bool QueryFullProcessImageName(IntPtr handle,int flags,System.Text.StringBuilder image,ref int size);

        // Image lookup for duplicate prevention needs no access to process memory.
        static string PendingImage(int pid)
        {
            IntPtr handle=OpenProcess(0x1000,false,pid);
            if(handle==IntPtr.Zero)throw new Win32Exception(Marshal.GetLastWin32Error());
            try{
                int size=512;
                var image=new System.Text.StringBuilder(size);
                if(!QueryFullProcessImageName(handle,0,image,ref size)){
                    int error=Marshal.GetLastWin32Error();
                    if(error!=122)throw new Win32Exception(error);
                    size=32768;image.EnsureCapacity(size);
                    if(!QueryFullProcessImageName(handle,0,image,ref size))throw new Win32Exception(Marshal.GetLastWin32Error());
                }
                return image.ToString();
            }finally{CloseHandle(handle);}
        }
        [DllImport("kernel32")] static extern bool ReadProcessMemory(IntPtr handle, IntPtr address, byte[] bytes, int size, out IntPtr read);
        [DllImport("shell32", CharSet=CharSet.Unicode)] static extern IntPtr CommandLineToArgvW(string cmd, out int count);
        [DllImport("kernel32")] static extern IntPtr LocalFree(IntPtr memory);

        internal static int[] Listeners(int port)
        {
            var ids = new HashSet<int>();
            foreach (int family in new[] { 2, 23 })
            {
                int size = 0;
                uint error = GetExtendedTcpTable(IntPtr.Zero, ref size, false, family, 3, 0);
                while (error == 122)
                {
                    IntPtr table = Marshal.AllocHGlobal(size);
                    try
                    {
                        error = GetExtendedTcpTable(table, ref size, false, family, 3, 0);
                        if (error != 0) continue;
                        int count = Marshal.ReadInt32(table);
                        int stride = family == 2 ? 24 : 56;
                        for (int i=0; i<count; i++)
                        {
                            IntPtr row = IntPtr.Add(table, 4+i*stride);
                            int offset = family == 2 ? 8 : 20;
                            int localPort = Marshal.ReadByte(row,offset)*256 + Marshal.ReadByte(row,offset+1);
                            if (localPort == port) ids.Add(Marshal.ReadInt32(row,stride-4));
                        }
                    }
                    finally { Marshal.FreeHGlobal(table); }
                }
                if (error != 0) throw new Win32Exception((int)error);
            }
            return ids.ToArray();
        }

        static byte[] Read(IntPtr handle, long address, int count)
        {
            var bytes = new byte[count];
            IntPtr read;
            if (!ReadProcessMemory(handle, new IntPtr(address), bytes, count, out read) || read.ToInt64()!=count)
                throw new IOException("Cannot verify the server's working directory.");
            return bytes;
        }

        // Relative script names such as "node server.js" must resolve inside the configured install.
        // Read only the current-directory field of the target's Windows process parameters.
        static string DirectoryOf(int pid)
        {
            IntPtr handle = OpenProcess(0x410,false,pid);
            if (handle==IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
            IntPtr info = Marshal.AllocHGlobal(48);
            try
            {
                int written;
                if (NtQueryInformationProcess(handle,26,info,8,out written)!=0) throw new IOException("Cannot inspect process architecture.");
                long peb = Marshal.ReadInt64(info);
                bool wow = peb!=0;
                if (!wow)
                {
                    if (NtQueryInformationProcess(handle,0,info,48,out written)!=0) throw new IOException("Cannot inspect process directory.");
                    peb = Marshal.ReadInt64(info,8);
                }
                byte[] pointer = Read(handle,peb+(wow?16:32),wow?4:8);
                long parameters = wow ? BitConverter.ToUInt32(pointer,0) : BitConverter.ToInt64(pointer,0);
                byte[] descriptor = Read(handle,parameters+(wow?36:56),wow?8:16);
                int length = BitConverter.ToUInt16(descriptor,0);
                long buffer = wow ? BitConverter.ToUInt32(descriptor,4) : BitConverter.ToInt64(descriptor,8);
                return System.Text.Encoding.Unicode.GetString(Read(handle,buffer,length));
            }
            finally { Marshal.FreeHGlobal(info); CloseHandle(handle); }
        }

        static string[] Arguments(int pid)
        {
            IntPtr handle = OpenProcess(0x1000,false,pid);
            if (handle==IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
            IntPtr data = Marshal.AllocHGlobal(131072);
            try
            {
                int written;
                if (NtQueryInformationProcess(handle,60,data,131072,out written)!=0) throw new IOException("Cannot verify process command line.");
                string cmd = Marshal.PtrToStringUni(Marshal.ReadIntPtr(data,8), (ushort)Marshal.ReadInt16(data)/2);
                return SplitCommand(cmd);
            }
            finally { Marshal.FreeHGlobal(data); CloseHandle(handle); }
        }

        internal static string[] SplitCommand(string cmd){
                int n;
                IntPtr argv = CommandLineToArgvW(cmd,out n);
                if(argv==IntPtr.Zero) throw new IOException("Cannot parse process arguments.");
                try { return Enumerable.Range(0,n).Select(i=>Marshal.PtrToStringUni(Marshal.ReadIntPtr(argv,i*IntPtr.Size))).ToArray(); }
                finally { LocalFree(argv); }
        }
        static bool Same(string a,string b)
        { return String.Equals(Path.GetFullPath(a),Path.GetFullPath(b),StringComparison.OrdinalIgnoreCase); }

        static bool PythonMatches(string image,string configured)
        {
            if (!Safety.PlainLocal(image) || !Safety.PlainLocal(configured)) return false;
            if (Same(image,configured)) return true;
            string scripts=Path.GetDirectoryName(configured);
            if (String.IsNullOrEmpty(scripts)) return false;
            DirectoryInfo parent=Directory.GetParent(scripts);
            if (parent==null) return false;
            string cfg=Path.Combine(parent.FullName,"pyvenv.cfg");
            if (!Safety.PlainLocal(cfg) || !File.Exists(cfg) || new FileInfo(cfg).Length>65536) return false;
            foreach(string line in File.ReadLines(cfg))
            {
                string[] pair=line.Split(new[]{'='},2);
                if(pair.Length!=2) continue;
                string value=pair[1].Trim();
                if(!Path.IsPathRooted(value)) continue;
                switch(pair[0].Trim().ToLowerInvariant())
                {
                    case "base-executable": case "executable": if(Same(image,value)) return true; break;
                    case "home": if(Same(image,Path.Combine(value,"python.exe"))) return true; break;
                }
            }
            return false;
        }

        internal static bool Matches(Process process,string key,string directory,string python)
        {
            string image=process.MainModule.FileName;
            string[] args=Arguments(process.Id);
            if(key=="talemate"){
                string root=Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
                string full=Path.GetFullPath(image);
                bool under=full.StartsWith(root,StringComparison.OrdinalIgnoreCase);
                string command=String.Join(" ",args).ToLowerInvariant();
                return under && (command.Contains("run.py")||command.Contains("talemate")||command.Contains("frontend"));
            }
            if(key=="ollama") return Same(image,python) && args.Length>=2 && args[1]=="serve";
            bool comfy=key=="comfy";
            if(comfy ? !PythonMatches(image,python) : !String.Equals(image,Discovery.OnPath("node.exe"),StringComparison.OrdinalIgnoreCase)) return false;
            int index=1;
            while(comfy && index<args.Length && new[]{"-u","-s","-E","-I","-B","-O"}.Contains(args[index])) index++;
            if(index>=args.Length || args[index].StartsWith("-")) return false;
            string script=args[index];
            if(!Path.IsPathRooted(script)) script=Path.Combine(DirectoryOf(process.Id),script);
            return Same(script,Path.Combine(directory,comfy?"main.py":"server.js"));
        }

        // A verified server may already be loading models or extensions before it binds.
        // This scan only prevents a second launch. Shutdown always requires a verified listener.
        internal static int PendingServer(string key,string directory,string executable,int port)
        {
            bool uncertain;
            return FindPending(key,directory,executable,port,out uncertain);
        }
        internal static int FindPending(string key,string directory,string executable,int port,out bool uncertain){
            string detail;
            int pid=ScanPending(key,directory,executable,port,out detail);
            uncertain=pid==0 && detail!=null;
            return pid;
        }
        internal static int ScanPending(string key,string directory,string executable,int port,out string detail){
            detail=null;
            if(key=="talemate")return ScanTalematePending(directory,out detail);
            string name=key=="tavern"?"node":Path.GetFileNameWithoutExtension(executable);
            foreach(Process candidate in Process.GetProcessesByName(name))
            using(candidate)
            {
                try
                {
                    string image=PendingImage(candidate.Id);
                    if(key=="tavern"){
                        string node=Discovery.OnPath("node.exe");
                        if(String.IsNullOrEmpty(node)){detail="Cannot locate the configured Node runtime to check a pending instance.";continue;}
                        if(!Same(image,node))continue;
                    }else if(key=="comfy"){
                        if(!PythonMatches(image,executable))continue;
                    }else if(!Same(image,executable))continue;

                    string[] args=Arguments(candidate.Id);
                    int index=Array.IndexOf(args,"--port");
                    if(index>=0 && index+1<args.Length && args[index+1]!=port.ToString())continue;
                    if(key=="ollama"){
                        if(args.Length>=2 && args[1]=="serve")return candidate.Id;
                        continue;
                    }
                    int script=1;
                    if(key=="comfy")while(script<args.Length && new[]{"-u","-s","-E","-I","-B","-O"}.Contains(args[script]))script++;
                    if(script>=args.Length || args[script].StartsWith("-"))continue;
                    string entry=args[script],expected=Path.Combine(directory,key=="comfy"?"main.py":"server.js");
                    if(Path.IsPathRooted(entry)){
                        if(Same(entry,expected))return candidate.Id;
                        continue;
                    }
                    if(!String.Equals(Path.GetFileName(entry),Path.GetFileName(expected),StringComparison.OrdinalIgnoreCase))continue;
                    if(Same(Path.Combine(DirectoryOf(candidate.Id),entry),expected))return candidate.Id;
                    // A matching relative entry point may have changed its directory after launch.
                    if(detail==null)detail="PID "+candidate.Id+" uses a matching relative entry point, but its service directory cannot be confirmed.";
                }
                catch(InvalidOperationException) { }
                catch(ArgumentException) { }
                catch(Win32Exception) { if(detail==null)detail=PendingAccessDetail(candidate.Id); }
                catch(IOException) { if(detail==null)detail=PendingAccessDetail(candidate.Id); }
                catch(UnauthorizedAccessException) { if(detail==null)detail=PendingAccessDetail(candidate.Id); }
            }
            return 0;
        }
        static int ScanTalematePending(string directory,out string detail){
            detail=null;string root;
            try{root=Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar)+Path.DirectorySeparatorChar;}
            catch(ArgumentException){return 0;}
            foreach(Process candidate in Process.GetProcesses())using(candidate){
                try{
                    string name=candidate.ProcessName;
                    if(!new[]{"python","node","cmd"}.Contains(name,StringComparer.OrdinalIgnoreCase))continue;
                    string[] args=Arguments(candidate.Id);string command=String.Join(" ",args).ToLowerInvariant();
                    if(name.Equals("cmd",StringComparison.OrdinalIgnoreCase)){
                        string cwd=DirectoryOf(candidate.Id);
                        if(command.Contains("start.bat")&&String.Equals(Path.GetFullPath(cwd).TrimEnd('\\')+"\\",root,StringComparison.OrdinalIgnoreCase))return candidate.Id;
                        continue;
                    }
                    string image=PendingImage(candidate.Id);string full=Path.GetFullPath(image);
                    if(full.StartsWith(root,StringComparison.OrdinalIgnoreCase)&&
                       (command.Contains("run.py")||command.Contains("talemate")||command.Contains("frontend")))return candidate.Id;
                }catch(InvalidOperationException){}catch(ArgumentException){}
                catch(Win32Exception){}catch(IOException){}catch(UnauthorizedAccessException){}
            }
            return 0;
        }
        static string PendingAccessDetail(int pid){
            return "Cannot verify possible service PID "+pid+" before it opens the port. Check this process before starting another instance.";
        }
        internal static bool Graceful(Process process)
        {
            // A console broadcast cannot be limited to this verified process.
            return process.CloseMainWindow();
        }
    }
}
