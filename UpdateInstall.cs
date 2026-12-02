using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;

namespace AIControlCenter
{
    internal sealed class UpdateInstall
    {
        const string Exe="AIControlCenter.exe", Folder=".acc-update";
        internal readonly string Root, Stage, Target, Package, Worker, Journal, Backup;
        internal UpdateInstall(string root){
            Root=Path.GetFullPath(root);Stage=Path.Combine(Root,Folder);Target=Path.Combine(Root,Exe);
            Package=Path.Combine(Stage,"package.zip");Worker=Path.Combine(Stage,"UpdateWorker.exe");
            Journal=Path.Combine(Stage,"pending.txt");Backup=Path.Combine(Stage,"previous.exe");
        }
        static bool Elevated(){using(var id=WindowsIdentity.GetCurrent())return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);}
        static void CheckAccess(string path){
            if(!Safety.PlainLocal(path))throw new IOException("Updates require ordinary local files and folders.");
            var acl=Directory.Exists(path)?(FileSystemSecurity)Directory.GetAccessControl(path):File.GetAccessControl(path);
            using(var id=WindowsIdentity.GetCurrent()){
                var admins=new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid,null);
                var system=new SecurityIdentifier(WellKnownSidType.LocalSystemSid,null);
                var owner=acl.GetOwner(typeof(SecurityIdentifier));
                if(!owner.Equals(id.User) && !owner.Equals(admins) && !owner.Equals(system))throw new IOException("Untrusted installation owner.");
                foreach(FileSystemAccessRule rule in acl.GetAccessRules(true,true,typeof(SecurityIdentifier))){
                    if(rule.AccessControlType!=AccessControlType.Allow || (rule.PropagationFlags & PropagationFlags.InheritOnly)!=0)continue;
                    const FileSystemRights write=FileSystemRights.WriteData|FileSystemRights.AppendData|FileSystemRights.Delete|FileSystemRights.DeleteSubdirectoriesAndFiles|FileSystemRights.ChangePermissions|FileSystemRights.TakeOwnership|FileSystemRights.WriteAttributes|FileSystemRights.WriteExtendedAttributes;
                    if((rule.FileSystemRights & write)!=0 && !rule.IdentityReference.Equals(id.User) && !rule.IdentityReference.Equals(admins) && !rule.IdentityReference.Equals(system))
                        throw new IOException("Other accounts have write access. Use a private installation folder or update manually.");
                }
            }
        }
        internal void Prepare(bool recovery=false){
            if(Elevated())throw new IOException("Restart without administrator privileges to install updates.");
            CheckAccess(Root);
            if(!recovery || Present(Target))CheckAccess(Target);
            if(!recovery)CheckAccess(Target+".config");
            if(!recovery){
            var identity=AssemblyName.GetAssemblyName(Target);
            if(identity.Name!="AIControlCenter" || identity.ProcessorArchitecture!=ProcessorArchitecture.Amd64)
                throw new IOException("Unrecognized installed executable.");
            }
            string running=typeof(UpdateInstall).Assembly.Location;
            if(!String.Equals(running,Target,StringComparison.OrdinalIgnoreCase) && !String.Equals(running,Worker,StringComparison.OrdinalIgnoreCase))
                throw new IOException("Updates require the original AIControlCenter.exe filename.");
            Directory.CreateDirectory(Stage);CheckAccess(Stage);
            foreach(string f in Directory.GetFileSystemEntries(Stage))CheckAccess(f);
        }
        internal void Space(){RequireSpace(new DriveInfo(Path.GetPathRoot(Root)).AvailableFreeSpace);}
        internal static void RequireSpace(long free){if(free<100L*1024*1024)throw new IOException("At least 100 MiB of free space is required.");}
        internal static readonly string[] Allowed={Exe,Exe+".config","README.txt","CHANGELOG.txt","LICENSE"};
        internal void Unpack(string path,PublicRelease release,string output){
            using(var stream=File.OpenRead(path)){
                if(ReleaseFeed.Hash(stream)!=release.Package.digest.Substring(7))throw new InvalidDataException("Staged package digest mismatch.");
                stream.Position=0;
                using(var zip=new ZipArchive(stream,ZipArchiveMode.Read)){
                    if(!zip.Entries.Select(e=>e.FullName).OrderBy(n=>n,StringComparer.Ordinal).SequenceEqual(Allowed.OrderBy(n=>n,StringComparer.Ordinal)))
                        throw new InvalidDataException("Unexpected archive layout.");
                    foreach(var e in zip.Entries){
                        long max=e.FullName==Exe?32L*1024*1024:1024*1024;
                        if(e.Length<=0 || e.Length>max)throw new InvalidDataException("Unsupported archive entry size.");
                        if(e.FullName!=Exe && e.FullName!=Exe+".config")continue;
                        using(var input=e.Open())
                        using(var destination=e.FullName==Exe?(Stream)new FileStream(output,FileMode.CreateNew,FileAccess.Write,FileShare.None):new MemoryStream()){
                            byte[] buf=new byte[65536];long count=0;int n;
                            while((n=input.Read(buf,0,buf.Length))>0){
                                count+=n;if(count>e.Length)throw new InvalidDataException("Expanded archive limit exceeded.");
                                destination.Write(buf,0,n);
                            }
                            if(count!=e.Length)throw new InvalidDataException("Truncated package.");
                            if(e.FullName!=Exe){
                                destination.Position=0;
                                if(ReleaseFeed.Hash(destination)!=ReleaseFeed.FileHash(Target+".config"))throw new IOException("Runtime configuration differs. Install this version manually.");
                            }
                        }
                    }
                }
            }
            var binary=AssemblyName.GetAssemblyName(output);
            if(binary.Name!="AIControlCenter" || binary.Version!=release.Version || binary.ProcessorArchitecture!=ProcessorArchitecture.Amd64)
                throw new InvalidDataException("Unexpected application identity, architecture or version.");
        }
        internal void StageWorker(){
            if(File.Exists(Journal))throw new IOException("An earlier transaction needs recovery.");
            string copy=Path.Combine(Stage,Guid.NewGuid().ToString("N")+".tmp");
            try{File.Copy(Target,copy);if(File.Exists(Worker))File.Replace(copy,Worker,null);else File.Move(copy,Worker);}
            finally{if(File.Exists(copy))File.Delete(copy);}
        }
        internal static string Signal(string token){return @"Local\AIControlCenter-update-"+token;}
        static Process Start(string path,string args){
            return Process.Start(new ProcessStartInfo(path,args){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(path)});
        }
        internal void Begin(bool preview,bool recovery,bool closeAfter){
            if(!recovery)StageWorker();
            else {
                try{VerifyWorker();}catch(Exception ex){throw new IOException(ex.Message+" "+ManualRecovery);}
            }
            using(var parent=Process.GetCurrentProcess())
            using(var worker=Start(Worker,(recovery?"--recover ":"--install ")+parent.Id+" "+parent.StartTime.ToUniversalTime().Ticks+(preview?" preview":" normal")+(closeAfter?" close":""))){}
        }
        internal void Apply(PublicRelease release,string candidate,Func<bool> boot){
            var current=AssemblyName.GetAssemblyName(Target).Version;
            if(release.Version<=current)throw new IOException("Update must be newer than the installed version.");
            if(File.Exists(Journal))throw new IOException("Pending transaction exists.");
            var before=ReleaseFeed.FileHash(Target);
            string pending=Path.Combine(Stage,Guid.NewGuid().ToString("N")+".tmp");
            try{
                using(var file=new FileStream(pending,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                using(var writer=new StreamWriter(file)){writer.WriteLine(before);writer.WriteLine(ReleaseFeed.FileHash(candidate));writer.Flush();file.Flush(true);}
                File.Move(pending,Journal);
                CopyVerified(Target,Backup,before,Present(Backup));
                File.Replace(candidate,Target,null);
                if(!boot())throw new IOException("Updated application did not confirm startup.");
                File.Delete(Journal);
            }catch{Recover();throw;}
            finally{if(File.Exists(pending))File.Delete(pending);}
        }
        const string ManualRecovery="Close AI Control Center and keep the entire .acc-update folder. From the installation folder run .acc-update\\UpdateWorker.exe --recover-only. If verification still fails, obtain the previous version from the official release, verify its ZIP checksum and restore AIControlCenter.exe only. Keep settings and presets.";
        static bool Present(string path){
            try{File.GetAttributes(path);return true;}catch(FileNotFoundException){return false;}
        }
        string[] ReadJournal(){
            if(new FileInfo(Journal).Length>256)throw new IOException("Oversized recovery record.");
            string[] hashes=File.ReadAllLines(Journal);
            if(hashes.Length!=2 || hashes[0]==hashes[1] || hashes.Any(h=>!System.Text.RegularExpressions.Regex.IsMatch(h,@"\A[0-9a-f]{64}\z")))
                throw new IOException("Invalid recovery record.");
            return hashes;
        }
        void VerifyWorker(){
            if(ReleaseFeed.FileHash(Worker)!=ReadJournal()[0])throw new IOException("Recovery helper differs from the recorded original executable.");
        }
        void CopyVerified(string source,string destination,string expected,bool replace){
            string copy=Path.Combine(Stage,Guid.NewGuid().ToString("N")+".tmp");
            try{
                using(var input=File.OpenRead(source))
                using(var output=new FileStream(copy,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    input.CopyTo(output);output.Flush(true);
                }
                if(ReleaseFeed.FileHash(copy)!=expected)throw new IOException("Recovery copy failed SHA-256 verification.");
                if(replace)File.Replace(copy,destination,null);
                else File.Move(copy,destination);
            }finally{if(File.Exists(copy))File.Delete(copy);}
        }
        internal void Recover(){
            if(!Present(Journal))return;
            string[] hashes=ReadJournal();
            string installed=Present(Target)?ReleaseFeed.FileHash(Target):null;
            if(installed!=hashes[0]){
                if(installed!=null && installed!=hashes[1])throw new IOException("Unknown installed executable. "+ManualRecovery);
                CopyVerified(Backup,Target,hashes[0],installed!=null);
            }
            if(ReleaseFeed.FileHash(Target)!=hashes[0])throw new IOException("Restored executable failed verification.");
            File.Delete(Journal);
        }
        internal bool Boot(bool preview,bool closeAfter){
            string token=Guid.NewGuid().ToString("N");
            using(var ready=new EventWaitHandle(false,EventResetMode.ManualReset,Signal(token)))
            using(var process=Start(Target,(closeAfter?"--update-probe ":"--update-start ")+token+(preview?" --preview":""))){
                for(int i=0;i<300;i++){
                    if(process.HasExited)return closeAfter && process.ExitCode==0 && ready.WaitOne(0);
                    if(ready.WaitOne(200)){
                        if(!closeAfter)return !process.HasExited;
                        if(process.WaitForExit(10000))return process.ExitCode==0;
                        break;
                    }
                }
                if(!process.HasExited){process.Kill();process.WaitForExit(10000);}
                return false;
            }
        }
        internal static int WorkerMain(string[] args){
            try{
                var location=new FileInfo(typeof(UpdateInstall).Assembly.Location);
                bool standalone=args.Length==1 && args[0]=="--recover-only";
                if(location.Name!="UpdateWorker.exe" || location.Directory.Name!=Folder || (!standalone && (args.Length<3 || args.Length>5)))throw new IOException("Invalid updater invocation.");
                var install=new UpdateInstall(location.Directory.Parent.FullName);
                bool recovery=standalone || args[0]=="--recover";
                install.Prepare(recovery);
                bool preview=args.Length>=4 && args[3]=="preview";bool closeAfter=args.Length==5 && args[4]=="close";
                if(!standalone){
                int pid=int.Parse(args[1]);long birth=long.Parse(args[2]);
                try{using(var parent=Process.GetProcessById(pid)){
                    if(parent.StartTime.ToUniversalTime().Ticks==birth && !parent.WaitForExit(30000))throw new IOException("Application is still running.");
                }}catch(ArgumentException){}
                }
                using(var guard=new FileStream(Path.Combine(install.Stage,"install.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None)){
                    try{
                        if(recovery){
                            if(Present(install.Journal)){install.VerifyWorker();install.Recover();}
                            else if(!Present(install.Target) || ReleaseFeed.FileHash(install.Worker)!=ReleaseFeed.FileHash(install.Target))throw new IOException("No journal confirms this recovery state.");
                            if(!standalone){using(Start(install.Target,"--update-resume"+(preview?" --preview":""))){}}
                            return 0;
                        }
                        install.Space();
                        var release=ReleaseFeed.Latest(AssemblyName.GetAssemblyName(install.Target).Version,CancellationToken.None).GetAwaiter().GetResult();
                        if(release==null)throw new IOException("The staged release is no longer offered.");
                        string candidate=Path.Combine(install.Stage,Guid.NewGuid().ToString("N")+".exe");
                        try{install.Unpack(install.Package,release,candidate);install.Apply(release,candidate,()=>install.Boot(preview,closeAfter));}
                        finally{if(!File.Exists(install.Journal) && File.Exists(candidate))File.Delete(candidate);}
                    }catch(Exception ex){
                        if(recovery || File.Exists(install.Journal))throw;
                        if(!closeAfter){using(Start(install.Target,"--update-resume"+(preview?" --preview":""))){}}
                        MessageBox.Show("Update incomplete. "+ex.GetBaseException().Message,"AI Control Center update");return 1;
                    }
                }
                return 0;
            }catch(Exception ex){MessageBox.Show(ex.GetBaseException().Message+Environment.NewLine+ManualRecovery,"AI Control Center update recovery");return 1;}
        }
    }
}
