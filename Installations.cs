using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using Microsoft.Win32;

namespace AIControlCenter
{
    internal sealed class Installation
    {
        public string Key, Root, Program, Desktop;
        public override string ToString(){return Root+"   ["+Program+"]";}
    }

    internal static class Discovery
    {
        internal static Installation Detect(string key,AppSettings settings){
            var roots=new List<string>{AppDomain.CurrentDomain.BaseDirectory};
            foreach(string env in new[]{"ProgramFiles","ProgramFiles(x86)","LOCALAPPDATA","APPDATA","USERPROFILE"}){
                string value=Environment.GetEnvironmentVariable(env);if(!Safety.PlainLocal(value))continue;
                foreach(string suffix in new[]{"RisuAI","Programs\\RisuAI","AI\\Talemate","Talemate"})roots.Add(Path.Combine(value,suffix));
            }
            roots.AddRange(RegistryDirs());
            roots.Add(settings.TalemateDirectory??"");
            foreach(string root in roots.Where(x=>!String.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase))
                foreach(var match in At(root))if(match.Key==key)return match;
            return null;
        }
        internal static string OnPath(string name)
        {
            foreach(string dir in (Environment.GetEnvironmentVariable("PATH")??"").Split(';'))
            {
                string clean=dir.Trim().Trim('"');
                if(Safety.LocalPath(clean) && Safety.PlainLocal(Path.Combine(clean,name)) && File.Exists(Path.Combine(clean,name)))return Path.Combine(clean,name);
            }
            return "";
        }
        static string[] Children(string path)
        {
            try{
                var children=Directory.EnumerateDirectories(path).Take(4097).ToArray();
                if(children.Length>4096)throw new InvalidOperationException("Folder has too many subdirectories. Scan a narrower folder.");
                return children;
            }
            catch(IOException){return new string[0];}
            catch(UnauthorizedAccessException){return new string[0];}
            catch(System.Security.SecurityException){return new string[0];}
        }
        internal static List<Installation> At(string dir)
        {
            var found=new List<Installation>();
            Func<string,bool> has=f=>Safety.PlainLocal(Path.Combine(dir,f)) && File.Exists(Path.Combine(dir,f));
            if(has("server.js") && has("package.json") && has("Start.bat"))
                found.Add(new Installation{Key="tavern",Root=dir,Program=Path.Combine(dir,"Start.bat")});
            if(has("main.py") && (has("nodes.py") || has(@"comfy\model_management.py")))
            {
                var python=new[]{@"venv\Scripts\python.exe",@".venv\Scripts\python.exe",@"..\python_embeded\python.exe"}
                    .Select(f=>Path.GetFullPath(Path.Combine(dir,f))).FirstOrDefault(f=>Safety.PlainLocal(f) && File.Exists(f));
                found.Add(new Installation{Key="comfy",Root=dir,Program=python??""});
            }
            if(has("ollama.exe"))found.Add(new Installation{Key="ollama",Root=dir,Program=Path.Combine(dir,"ollama.exe")});
            if(has("tailscale.exe"))found.Add(new Installation{Key="tailscale",Root=dir,Program=Path.Combine(dir,"tailscale.exe"),
                Desktop=has("tailscale-ipn.exe")?Path.Combine(dir,"tailscale-ipn.exe"):""});
            if(has("start.bat") && (has(@"embedded_python\python.exe") || has("install.bat")))
                found.Add(new Installation{Key="talemate",Root=dir,Program=Path.Combine(dir,"start.bat")});
            if(has("RisuAI.exe"))found.Add(new Installation{Key="risuai",Root=dir,Program=Path.Combine(dir,"RisuAI.exe")});
            return found;
        }
        static IEnumerable<string> RegistryDirs()
        {
            var result=new List<string>();
            foreach(var hive in new[]{RegistryHive.LocalMachine,RegistryHive.CurrentUser})
            foreach(var view in new[]{RegistryView.Registry64,RegistryView.Registry32})
            try{
                using(var baseKey=RegistryKey.OpenBaseKey(hive,view))
                using(var root=baseKey.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall"))
                if(root!=null)foreach(string id in root.GetSubKeyNames())
                using(var item=root.OpenSubKey(id)){
                    if(item==null)continue;
                    string name=Convert.ToString(item.GetValue("DisplayName")).ToLowerInvariant();
                    if(!new[]{"ollama","tailscale","sillytavern","comfy","stability matrix","risuai"}.Any(name.Contains))continue;
                    string loc=Convert.ToString(item.GetValue("InstallLocation")).Trim('"');
                    if(Safety.PlainLocal(loc) && Directory.Exists(loc)) result.Add(loc);
                }
            }catch(System.Security.SecurityException){}catch(UnauthorizedAccessException){}catch(IOException){}
            return result;
        }
        internal static IEnumerable<KeyValuePair<string,int>> Roots(AppSettings s)
        {
            var roots=new List<KeyValuePair<string,int>>();
            Action<string,int> add=(d,n)=>{if(!String.IsNullOrWhiteSpace(d)&&Safety.PlainLocal(d)&&Directory.Exists(d))roots.Add(new KeyValuePair<string,int>(d,n));};
            foreach(string d in new[]{s.TavernDirectory,s.ComfyDirectory,s.OllamaDirectory,s.VpnDirectory})add(d,0);
            foreach(var d in RegistryDirs()){add(d,1);add(Path.Combine(d,@"Data\Packages"),1);}
            foreach(string d in (Environment.GetEnvironmentVariable("PATH")??"").Split(';'))add(d.Trim().Trim('"'),0);
            foreach(string env in new[]{"ProgramFiles","ProgramFiles(x86)","LOCALAPPDATA","APPDATA","USERPROFILE"})
            {
                string d=Environment.GetEnvironmentVariable(env);if(!Safety.PlainLocal(d))continue;
                foreach(string suffix in new[]{"SillyTavern","ComfyUI","ComfyUI_windows_portable","Ollama","Tailscale","Talemate","RisuAI","Programs","Apps","AI","StabilityMatrix","StabilityMatrix\\Data\\Packages","Documents\\AI","PortableApps"})add(Path.Combine(d,suffix),2);
                foreach(string child in Children(d))
                {
                    string name=Path.GetFileName(child).ToLowerInvariant();
                    if(new[]{"tavern","comfy","ollama","tailscale","stability","risuai"}.Any(name.Contains))add(child,3);
                }
            }
            add(AppDomain.CurrentDomain.BaseDirectory,1);
            foreach(var drive in DriveInfo.GetDrives())
                if(drive.DriveType==DriveType.Fixed || drive.DriveType==DriveType.Removable)
                    foreach(string name in new[]{"AI","Apps","Tools","PortableApps","ComfyUI_windows_portable","SillyTavern","StabilityMatrix"})
                        add(Path.Combine(drive.Name,name),4);
            return roots;
        }
        internal static List<Installation> Scan(IEnumerable<KeyValuePair<string,int>> roots,CancellationToken token,Action<string> progress)
        {
            var results=new List<Installation>();var seen=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
            var queue=new Queue<KeyValuePair<string,int>>(roots);
            var ignored=new HashSet<string>(new[]{".git","node_modules","venv",".venv","python_embeded","__pycache__","models","outputs","$Recycle.Bin","System Volume Information"},StringComparer.OrdinalIgnoreCase);
            int count=0;
            while(queue.Count>0){
                token.ThrowIfCancellationRequested();var node=queue.Dequeue();
                string path=Path.GetFullPath(node.Key);int depth;
                if(seen.TryGetValue(path,out depth)&&depth>=node.Value)continue;
                if(!Safety.PlainLocal(path))continue;
                if(!seen.ContainsKey(path)){
                    results.AddRange(At(path));
                    if(File.Exists(Path.Combine(path,".sm-portable")) || File.Exists(Path.Combine(path,"StabilityMatrix.db"))){
                        string packages=Path.Combine(path,"Packages");
                        if(Directory.Exists(packages))queue.Enqueue(new KeyValuePair<string,int>(packages,1));
                    }
                    if(File.Exists(Path.Combine(path,"StabilityMatrix.exe"))){
                        string packages=Path.Combine(path,@"Data\Packages");
                        if(Directory.Exists(packages))queue.Enqueue(new KeyValuePair<string,int>(packages,1));
                    }
                }
                seen[path]=node.Value;
                if(++count>50000 || queue.Count>50000) throw new InvalidOperationException("Scan limit reached. Choose a narrower folder.");
                if(count%24==1)progress(path);
                if(node.Value>0)foreach(var child in Children(path))
                    if(!ignored.Contains(Path.GetFileName(child)))queue.Enqueue(new KeyValuePair<string,int>(child,node.Value-1));
            }
            return results;
        }
    }

    public partial class AppSettings
    {
        public string TavernWork="",ComfyWork="",OllamaDirectory="",OllamaExe="",OllamaWork="",VpnDirectory="",VpnCli="",VpnTray="",VpnWork="";
        public string TavernArgs="--port {port}",ComfyArgs="--port {port}",OllamaArgs="serve",VpnTrayArgs="";
        public bool ManageTavern=true,ManageComfy=true,ManageOllama=true,ManageVpn=true;
        internal AppSettings Copy(){return (AppSettings)MemberwiseClone();}
        internal bool Managed(string key){return key=="tavern"?ManageTavern:key=="comfy"?ManageComfy:key=="ollama"?ManageOllama:key=="talemate"?ManageTalemate:key=="risuai"?ManageRisuAI:ManageVpn;}
        internal int Port(string k){return k=="tavern"?TavernPort:k=="comfy"?ComfyPort:k=="talemate"?TalemateFrontendPort:k=="risuai"?0:OllamaPort;}
        internal string Root(string k){return k=="tavern"?TavernDirectory:k=="comfy"?ComfyDirectory:k=="ollama"?OllamaDirectory:k=="talemate"?TalemateDirectory:k=="risuai"?Path.GetDirectoryName(RisuAIExecutable??""):VpnDirectory;}
        internal string ProgramPath(string k)
        {
            string root=Root(k)??"";
            string file=k=="tavern"?TavernStartup:k=="comfy"?PythonPath:k=="ollama"?OllamaExe:k=="talemate"?TalemateStartup:k=="risuai"?RisuAIExecutable:VpnCli;
            if(String.IsNullOrWhiteSpace(file)){
                if(k=="ollama")return root!=""?Path.Combine(root,"ollama.exe"):Discovery.OnPath("ollama.exe");
                if(k=="tailscale")return root!=""?Path.Combine(root,"tailscale.exe"):(MainForm.DefaultVpn()??"");
                return "";
            }
            if(Path.IsPathRooted(file))return file;
            if(String.IsNullOrWhiteSpace(root) || !Safety.LocalPath(root))return "";
            string baseDir=Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar)+Path.DirectorySeparatorChar;
            string child=Path.GetFullPath(Path.Combine(baseDir,file));
            return child.StartsWith(baseDir,StringComparison.OrdinalIgnoreCase)?child:"";
        }
        internal string Work(string k){
            string v=k=="tavern"?TavernWork:k=="comfy"?ComfyWork:k=="ollama"?OllamaWork:k=="talemate"?TalemateWork:VpnWork;
            if(!String.IsNullOrWhiteSpace(v))return v;
            if(!String.IsNullOrWhiteSpace(Root(k)))return Root(k);
            if(k=="ollama" && String.IsNullOrWhiteSpace(OllamaExe))return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string path=ProgramPath(k);return String.IsNullOrEmpty(path)?"":(Path.GetDirectoryName(path)??"");
        }
        internal string Problem(string k){
            if(!Managed(k))return "Not Configured — management is off.";
            try{
                if(k!="tailscale" && k!="risuai" && (Port(k)<1 || Port(k)>65535))return "Not Configured - invalid server port.";
                if(k=="talemate" && (TalemateBackendPort<1 || TalemateBackendPort>65535 || TalemateBackendPort==TalemateFrontendPort))return "Not Configured - frontend and backend ports must be valid and different.";
                var exe=ProgramPath(k);
                if(String.IsNullOrWhiteSpace(exe))return "Not Configured — choose an installation in Settings.";
                if(!Safety.PlainLocal(exe) || !File.Exists(exe))return "Not Installed — file missing: "+exe;
                if(!String.IsNullOrEmpty(Root(k)) && (!Safety.PlainLocal(Root(k)) || !Directory.Exists(Root(k))))return "Not Installed — installation directory missing.";
                if(!Safety.PlainLocal(Work(k)) || !Directory.Exists(Work(k)))return "Not Configured — working directory missing.";
                if((k=="tavern" || k=="comfy")&&(!Safety.PlainLocal(Path.Combine(Root(k),k=="tavern"?"server.js":"main.py")) || !File.Exists(Path.Combine(Root(k),k=="tavern"?"server.js":"main.py"))))return "Not Configured — server entry point missing.";
                if((k=="tavern" || k=="talemate") && !new[]{".bat",".cmd"}.Contains(Path.GetExtension(exe),StringComparer.OrdinalIgnoreCase))return "Not Configured — choose a .bat or .cmd startup script.";
                if(k!="tavern" && k!="talemate" && !String.Equals(Path.GetExtension(exe),".exe",StringComparison.OrdinalIgnoreCase))return "Not Configured — select a Windows executable.";
                string name=Path.GetFileName(exe);
                if(k=="comfy" && !name.Equals("python.exe",StringComparison.OrdinalIgnoreCase))return "Not Configured - select python.exe.";
                if(k=="tailscale" && !String.IsNullOrWhiteSpace(VpnTray) &&
                    (!Safety.PlainLocal(VpnTray) || !String.Equals(Path.GetFileName(VpnTray),"tailscale-ipn.exe",StringComparison.OrdinalIgnoreCase)))
                    return "Not Configured - select the installed tailscale-ipn.exe.";
                if(k=="ollama" && !name.Equals("ollama.exe",StringComparison.OrdinalIgnoreCase))return "Not Configured — select ollama.exe.";
                if(k=="tailscale" && !name.Equals("tailscale.exe",StringComparison.OrdinalIgnoreCase))return "Not Configured — select tailscale.exe.";
                if(k=="ollama" && !System.Text.RegularExpressions.Regex.IsMatch(OllamaArgs??"",@"^serve(?:\s|$)"))return "Not Configured — Ollama arguments must start with serve.";
                return null;
            }catch(Exception ex){return "Not Configured — "+ex.Message;}
        }
    }
}
