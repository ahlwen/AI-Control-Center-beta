using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AIControlCenter;

class UpdateChecks
{
    static int passed;
    static void Check(bool v,string label){if(!v)throw new Exception(label);Console.WriteLine("PASS "+label);passed++;}
    static void Reject(Action f,string label){try{f();}catch(Exception){Check(true,label);return;}throw new Exception("Accepted "+label);}
    static MemoryStream Bytes(string s){return new MemoryStream(Encoding.UTF8.GetBytes(s));}
    static readonly Version Installed=typeof(UpdateInstall).Assembly.GetName().Version;
    static string tag,name;
    static string Asset(string file,string digest,int size){
        return "{\"name\":\""+file+"\",\"digest\":\"sha256:"+digest+"\",\"size\":"+size+",\"state\":\"uploaded\",\"browser_download_url\":\"https://github.com/"+ReleaseFeed.Repo+"/releases/download/"+tag+"/"+file+"\"}";
    }
    class Handler:HttpMessageHandler {
        public Func<HttpRequestMessage,HttpResponseMessage> Reply;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token){return Task.FromResult(Reply(request));}
    }
    static PublicRelease Parse(string json){using(var stream=Bytes(json))return ReleaseFeed.Parse(stream,Installed);}
    static void MakePackage(string path,string newer,string extra){
        using(var zip=new ZipArchive(File.Create(path),ZipArchiveMode.Create)){
            foreach(string file in UpdateInstall.Allowed){
                using(var dest=zip.CreateEntry(file).Open()){
                    if(file.StartsWith("AIControlCenter.exe")){using(var src=File.OpenRead(Path.Combine(newer,file)))src.CopyTo(dest);}
                    else dest.WriteByte(65);
                }
            }
            if(extra!=null)zip.CreateEntry(extra);
        }
    }
    static void RecoveryStates(UpdateInstall install,string candidate){
        byte[] original=File.ReadAllBytes(install.Target);
        string old=ReleaseFeed.FileHash(install.Target),next=ReleaseFeed.FileHash(candidate);
        string record=old+"\n"+next+"\n";
        File.WriteAllText(install.Journal,record);
        install.Recover();
        Check(!File.Exists(install.Journal) && original.SequenceEqual(File.ReadAllBytes(install.Target)),"interruption before backup");
        File.WriteAllBytes(install.Backup,original);
        File.WriteAllText(install.Journal,record);
        install.Recover();
        Check(old==ReleaseFeed.FileHash(install.Backup),"interruption after backup before swap");
        File.Delete(install.Target);File.Delete(install.Backup);
        File.WriteAllText(install.Journal,record);
        Reject(install.Recover,"absent target and missing backup");
        File.WriteAllText(install.Backup,"incomplete");
        Reject(install.Recover,"absent target and truncated backup");
        File.Copy(candidate,install.Backup,true);
        Reject(install.Recover,"intact backup from wrong version");
        Check(File.ReadAllText(install.Journal)==record && !File.Exists(install.Target) && next==ReleaseFeed.FileHash(install.Backup),"failed recovery retains all evidence");
        File.WriteAllBytes(install.Backup,original);
        File.WriteAllText(install.Journal,"truncated");
        Reject(install.Recover,"invalid journal with valid backup");
        File.WriteAllText(install.Journal,record);
        File.WriteAllText(install.Target,"unknown");
        Reject(install.Recover,"unknown installed file preserved");
        File.Delete(install.Target);
        install.Recover();install.Recover();
        Check(original.SequenceEqual(File.ReadAllBytes(install.Target)) && original.SequenceEqual(File.ReadAllBytes(install.Backup)) && !File.Exists(install.Journal),"missing executable recovered exactly and repeat succeeds");
        File.Copy(candidate,install.Target,true);File.WriteAllText(install.Journal,record);
        using(var locked=new FileStream(install.Target,FileMode.Open,FileAccess.Read,FileShare.Read)){
            Reject(install.Recover,"interrupted rollback with locked replacement");
        }
        Check(File.Exists(install.Journal) && ReleaseFeed.FileHash(install.Backup)==old,"rollback failure keeps verified backup and journal");
        using(var held=new FileStream(install.Journal,FileMode.Open,FileAccess.Read,FileShare.Read)){
            Reject(install.Recover,"real file lock interrupts recovery after restoring bytes");
            Check(old==ReleaseFeed.FileHash(install.Target) && old==ReleaseFeed.FileHash(install.Backup),"interrupted recovery retains both known-good copies");
        }
        install.Recover();
        // Recreate the state after restoring the executable but before retiring the journal.
        File.WriteAllText(install.Journal,record);install.Recover();
        Check(original.SequenceEqual(File.ReadAllBytes(install.Target)) && ReleaseFeed.FileHash(install.Backup)==old,"recovery after restore and before journal cleanup");
    }
    static void Standalone(string folder,string candidate,string original){
        var acl=new System.Security.AccessControl.DirectorySecurity();
        acl.SetAccessRuleProtection(true,false);
        using(var identity=System.Security.Principal.WindowsIdentity.GetCurrent()){
            acl.AddAccessRule(new System.Security.AccessControl.FileSystemAccessRule(identity.User,
                System.Security.AccessControl.FileSystemRights.FullControl,
                System.Security.AccessControl.InheritanceFlags.ContainerInherit|System.Security.AccessControl.InheritanceFlags.ObjectInherit,
                System.Security.AccessControl.PropagationFlags.None,System.Security.AccessControl.AccessControlType.Allow));
        }
        Directory.CreateDirectory(folder,acl);
        var rescue=new UpdateInstall(folder);Directory.CreateDirectory(rescue.Stage);
        File.Copy(original,rescue.Worker);File.Copy(original,rescue.Backup);
        File.WriteAllText(rescue.Journal,ReleaseFeed.FileHash(original)+"\n"+ReleaseFeed.FileHash(candidate)+"\n");
        for(int attempt=0;attempt<2;attempt++){
            using(var process=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(rescue.Worker,"--recover-only"){UseShellExecute=false})){
                if(!process.WaitForExit(12000)){process.Kill();throw new Exception("Standalone helper did not exit in private fixture "+folder);}
                Check(process.ExitCode==0,"standalone worker exit on attempt "+(attempt+1));
            }
        }
        Check(File.ReadAllBytes(rescue.Target).SequenceEqual(File.ReadAllBytes(original)) && File.ReadAllBytes(rescue.Backup).SequenceEqual(File.ReadAllBytes(original)) && !File.Exists(rescue.Journal),"independent native worker restored exact executable without primary EXE or runtime config");
    }
    static void Run(string root,string newer,string profile,string package){
        var target=System.Reflection.AssemblyName.GetAssemblyName(Path.Combine(newer,"AIControlCenter.exe")).Version;
        tag="v"+target.ToString(3);
        name="AI-Control-Center-"+tag+"-Windows-x64.zip";
        Check(Installed==System.Reflection.AssemblyName.GetAssemblyName(Path.Combine(root,"AIControlCenter.exe")).Version,
              "test harness uses the installed updater");
        if(package!=null){
            Check(Installed<target && Installed.Revision==0 && target.Revision==0,"published updater "+Installed+" and candidate "+target);
            Check(Path.GetFileName(package)==name && Path.GetFullPath(profile)==Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AIControlCenter"),
                "release asset name and isolated profile");
        }
        Check(new AppSettings().UpdateMode==UpdatePreference.Manual,"new and legacy profiles default to manual");
        Check(Enum.GetValues(typeof(UpdatePreference)).Cast<UpdatePreference>().All(m=>MainForm.InstallAtExit(m,true)==(m==UpdatePreference.InstallOnExit) && !MainForm.InstallAtExit(m,false)),"only explicit opt-in installs a complete package on exit");
        Reject(()=>UpdateInstall.RequireSpace(32*1024*1024),"insufficient disk space fixture");
        var install=new UpdateInstall(root);Directory.CreateDirectory(install.Stage);
        string config=Path.Combine(profile,"settings.xml");
        string workflow=Path.Combine(profile,"workflows.xml");
        var plan=Workflows.ReadFile(workflow);
        var app=new RegisteredApp{Name="Profile fixture",Target=Path.Combine(root,"fixture.exe"),Mode=MonitorMode.LaunchOnly};
        plan.Applications.Add(app);
        plan.ServiceTabs[0].Visible=false;
        plan.ServiceTabs=new[]{new ServiceTab{Id=app.Id}}.Concat(plan.ServiceTabs).ToArray();
        plan.Save(workflow);
        string themes=Directory.CreateDirectory(Path.Combine(profile,"themes")).FullName;
        string theme=Path.Combine(themes,"1234567890abcdef1234567890abcdef.acctheme");
        var custom=VisualTheme.Builtins[0].Copy();custom.Name="Profile fixture";
        ThemeFiles.Write(theme,custom);
        string themeHash=ReleaseFeed.FileHash(theme);
        string prefs=ReleaseFeed.FileHash(config),presets=ReleaseFeed.FileHash(Path.Combine(profile,"workflows.xml"));
        Action<string> verifyProfile=stage=>{
            var saved=Workflows.ReadFile(workflow);
            Check(prefs==ReleaseFeed.FileHash(config) && presets==ReleaseFeed.FileHash(workflow) &&
                themeHash==ReleaseFeed.FileHash(theme) && ThemeFiles.Read(theme).Name==custom.Name &&
                saved.Applications.Single().Id==app.Id && saved.ServiceTabs[0].Id==app.Id &&
                !saved.ServiceTabs[1].Visible,stage+" retains settings, preset, custom application, tab layout and theme");
        };
        var dir=Path.Combine(root,"checks");Directory.CreateDirectory(dir);
        string source=package??Path.Combine(dir,"fixture.zip");
        if(package==null)MakePackage(source,newer,null);
        string digest=ReleaseFeed.FileHash(source),line=digest+"  "+name+Environment.NewLine;
        if(package!=null)Check(File.ReadAllText(package+".sha256")==line,"exact release ZIP and checksum");
        byte[] payload=File.ReadAllBytes(source);
        string json="{\"tag_name\":\""+tag+"\",\"draft\":false,\"prerelease\":false,\"body\":\"fixture notes\",\"assets\":["+
            Asset(name,digest,payload.Length)+","+Asset(name+".sha256",digest,line.Length)+"]}";
        var release=Parse(json);
        Check(release.Version==target && release.body=="fixture notes","new stable release and notes");
        Check(Parse(json.Replace(tag,"v"+Installed.ToString(3)))==null && Parse(json.Replace(tag,"v1.7.99"))==null,"equal and older releases skipped");
        var nextMinor=new Version(Installed.Major,Installed.Minor+1,0,0);
        Check(Parse(json.Replace(tag,"v"+nextMinor.ToString(3))).Version==nextMinor,"numeric minor version comparison");
        Check(Parse(json.Replace("\"draft\":false","\"draft\":true"))==null && Parse(json.Replace("\"prerelease\":false","\"prerelease\":true"))==null,"draft and prerelease ignored");
        Reject(()=>Parse(json.Replace("github.com/","example.invalid/")),"untrusted asset URL");
        Reject(()=>Parse(json.Replace("sha256:","md5:")),"invalid API digest");
        Reject(()=>Parse(json.Replace(".zip.sha256",".zip.txt")),"missing checksum asset");
        Reject(()=>ReleaseFeed.VerifyChecksum(release,new string('0',64)+"  "+name),"checksum mismatch");
        Check(!ReleaseFeed.Delivery(new Uri("https://release-assets.githubusercontent.com.example.invalid/file")) &&
              !ReleaseFeed.Delivery(new Uri("http://release-assets.githubusercontent.com/file")) && ReleaseFeed.Delivery(new Uri("https://release-assets.githubusercontent.com/file")),"strict HTTPS redirect host validation");
        var handler=new Handler();
        using(var client=new HttpClient(handler)){
            handler.Reply=r=>new HttpResponseMessage((HttpStatusCode)429);Reject(()=>ReleaseFeed.Latest(Installed,CancellationToken.None,client).GetAwaiter().GetResult(),"GitHub rate limit");
            handler.Reply=r=>new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);Reject(()=>ReleaseFeed.Latest(Installed,CancellationToken.None,client).GetAwaiter().GetResult(),"GitHub service failure");
            handler.Reply=r=>new HttpResponseMessage(HttpStatusCode.NotFound);Check(ReleaseFeed.Latest(Installed,CancellationToken.None,client).Result==null,"no published release");
            handler.Reply=r=>{throw new HttpRequestException("Offline");};Reject(()=>ReleaseFeed.Latest(Installed,CancellationToken.None,client).GetAwaiter().GetResult(),"offline transport");
            handler.Reply=r=>new HttpResponseMessage(HttpStatusCode.OK){Content=new ByteArrayContent(r.RequestUri.AbsolutePath.EndsWith(".sha256")?Encoding.ASCII.GetBytes(line):new byte[8])};
            Reject(()=>ReleaseFeed.Download(release,Path.Combine(dir,"partial"),null,CancellationToken.None,client).GetAwaiter().GetResult(),"truncated transfer");
            handler.Reply=r=>new HttpResponseMessage(HttpStatusCode.OK){Content=new ByteArrayContent(r.RequestUri.AbsolutePath.EndsWith(".sha256")?Encoding.ASCII.GetBytes(line):payload)};
            handler.Reply=r=>new HttpResponseMessage(HttpStatusCode.OK){Content=new ByteArrayContent(r.RequestUri.AbsolutePath.EndsWith(".sha256")?Encoding.ASCII.GetBytes(line):new byte[payload.Length+1])};
            Reject(()=>ReleaseFeed.Download(release,Path.Combine(dir,"oversized"),p=>{if(p>100)throw new Exception("Invalid progress");},CancellationToken.None,client).GetAwaiter().GetResult(),"extra response bytes rejected");
            var bad=(byte[])payload.Clone();bad[0]^=1;
            handler.Reply=r=>new HttpResponseMessage(HttpStatusCode.OK){Content=new ByteArrayContent(r.RequestUri.AbsolutePath.EndsWith(".sha256")?Encoding.ASCII.GetBytes(line):bad)};
            Reject(()=>ReleaseFeed.Download(release,Path.Combine(dir,"tampered"),null,CancellationToken.None,client).GetAwaiter().GetResult(),"full-length tampered ZIP");
            handler.Reply=r=>new HttpResponseMessage(HttpStatusCode.OK){Content=new ByteArrayContent(r.RequestUri.AbsolutePath.EndsWith(".sha256")?Encoding.ASCII.GetBytes(line):payload)};
            ReleaseFeed.Download(release,install.Package,null,CancellationToken.None,client).Wait();
        }
        string candidate=Path.Combine(dir,"candidate.exe");install.Unpack(install.Package,release,candidate);
        Check(ReleaseFeed.FileHash(candidate)==ReleaseFeed.FileHash(Path.Combine(newer,"AIControlCenter.exe")),"verified complete download and exact extracted executable");
        var old=ReleaseFeed.FileHash(install.Target);
        RecoveryStates(install,candidate);
        Standalone(Path.Combine(dir,"private"),candidate,install.Target);
        using(var locked=new FileStream(install.Target,FileMode.Open,FileAccess.Read,FileShare.Read)){
            Reject(()=>install.Apply(release,candidate,()=>true),"Windows locked executable");
        }
        Check(old==ReleaseFeed.FileHash(install.Target) && !File.Exists(install.Journal),"failed file replacement preserves installation");
        File.WriteAllText(install.Journal,old+"\n"+ReleaseFeed.FileHash(candidate)+"\n");
        Reject(()=>install.Apply(release,candidate,()=>true),"second transaction while recovery pending");
        install.Recover();
        byte[] fixtureSettings=File.ReadAllBytes(config);
        try{File.WriteAllText(config,"<invalid");Reject(()=>install.Apply(release,candidate,()=>install.Boot(true)),"actual replacement startup failure rolls back");}
        finally{File.WriteAllBytes(config,fixtureSettings);}
        Check(old==ReleaseFeed.FileHash(install.Target),"previous executable restored byte for byte");
        if(package!=null)Check(install.Boot(true),"restored prior release acknowledges startup with the original profile");
        verifyProfile("Rollback");
        install.Unpack(install.Package,release,candidate);
        File.WriteAllText(install.Journal,old+"\n"+ReleaseFeed.FileHash(candidate)+"\n");
        File.Replace(candidate,install.Target,install.Backup);install.Recover();
        Check(old==ReleaseFeed.FileHash(install.Target),"interrupted swap recovered");
        install.Unpack(install.Package,release,candidate);
        install.Apply(release,candidate,()=>install.Boot(true));
        Check(ReleaseFeed.FileHash(install.Target)==ReleaseFeed.FileHash(Path.Combine(newer,"AIControlCenter.exe")) && old==ReleaseFeed.FileHash(install.Backup),"actual Windows v"+Installed.ToString(3)+" to "+tag+" swap and native startup acknowledgement");
        Check(install.Boot(false),"actual restarted Windows application confirmed readiness and stayed open");
        foreach(var instance in System.Diagnostics.Process.GetProcessesByName("AIControlCenter")){
            using(instance){try{if(String.Equals(instance.MainModule.FileName,install.Target,StringComparison.OrdinalIgnoreCase)){instance.Kill();instance.WaitForExit();}}catch(System.ComponentModel.Win32Exception){}}
        }
        Check(prefs==ReleaseFeed.FileHash(config) && presets==ReleaseFeed.FileHash(Path.Combine(profile,"workflows.xml")),"settings and presets preserved byte for byte");
        verifyProfile("Upgrade");
        Reject(()=>install.Apply(release,candidate,()=>true),"install equal version refused");
        release.Version=new Version(1,7,0,0);Reject(()=>install.Apply(release,candidate,()=>true),"downgrade refused");
        foreach(var entry in new[]{"../escape","C:/escape","AIControlCenter.exe"}){
            var unsafeZip=Path.Combine(dir,Guid.NewGuid()+".zip");MakePackage(unsafeZip,newer,entry);
            release.Package.digest="sha256:"+ReleaseFeed.FileHash(unsafeZip);Reject(()=>install.Unpack(unsafeZip,release,candidate),"unsafe or duplicate ZIP entry");
        }
        Check(!File.Exists(Path.Combine(root,"escape")),"no archive traversal");
    }
    [STAThread] static int Main(string[] args){try{Run(args[0],args[1],args[2],args.Length>3?args[3]:null);Console.WriteLine(passed+" updater checks passed.");return 0;}catch(Exception ex){Console.WriteLine(ex);return 1;}}
}
