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
    static readonly Version Installed=new Version(1,8,0,0);
    const string tag="v1.8.1", name="AI-Control-Center-v1.8.1-Windows-x64.zip";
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
    static void Run(string root,string newer){
        Check(new AppSettings().UpdateMode==UpdatePreference.Manual,"new and legacy profiles default to manual");
        Check(Enum.GetValues(typeof(UpdatePreference)).Cast<UpdatePreference>().All(m=>MainForm.InstallAtExit(m,true)==(m==UpdatePreference.InstallOnExit) && !MainForm.InstallAtExit(m,false)),"only explicit opt-in installs a complete package on exit");
        Reject(()=>UpdateInstall.RequireSpace(32*1024*1024),"insufficient disk space fixture");
        var install=new UpdateInstall(root);Directory.CreateDirectory(install.Stage);
        string config=Path.Combine(root,".acc-preview","settings.xml");
        string prefs=ReleaseFeed.FileHash(config),presets=ReleaseFeed.FileHash(Path.Combine(root,".acc-preview","workflows.xml"));
        var dir=Path.Combine(root,"checks");Directory.CreateDirectory(dir);
        string source=Path.Combine(dir,"fixture.zip");MakePackage(source,newer,null);
        string digest=ReleaseFeed.FileHash(source),line=digest+"  "+name+"\n";
        byte[] payload=File.ReadAllBytes(source);
        string json="{\"tag_name\":\""+tag+"\",\"draft\":false,\"prerelease\":false,\"body\":\"fixture notes\",\"assets\":["+
            Asset(name,digest,payload.Length)+","+Asset(name+".sha256",digest,line.Length)+"]}";
        var release=Parse(json);
        Check(release.Version==new Version(1,8,1,0) && release.body=="fixture notes","new stable release and notes");
        Check(Parse(json.Replace(tag,"v1.8.0"))==null && Parse(json.Replace(tag,"v1.7.99"))==null,"equal and older releases skipped");
        Check(Parse(json.Replace(tag,"v1.10.0")).Version>Installed,"numeric minor version comparison");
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
        using(var locked=new FileStream(install.Target,FileMode.Open,FileAccess.Read,FileShare.Read)){
            Reject(()=>install.Apply(release,candidate,()=>true),"Windows locked executable");
        }
        Check(old==ReleaseFeed.FileHash(install.Target) && !File.Exists(install.Journal),"failed file replacement preserves installation");
        File.WriteAllText(install.Journal,old+"\n"+ReleaseFeed.FileHash(candidate)+"\n");
        Reject(()=>install.Apply(release,candidate,()=>true),"second transaction while recovery pending");
        install.Recover();
        byte[] fixtureSettings=File.ReadAllBytes(config);
        try{File.WriteAllText(config,"<invalid");Reject(()=>install.Apply(release,candidate,()=>install.Boot(true,true)),"actual replacement startup failure rolls back");}
        finally{File.WriteAllBytes(config,fixtureSettings);}
        Check(old==ReleaseFeed.FileHash(install.Target),"previous executable restored byte for byte");
        install.Unpack(install.Package,release,candidate);
        File.WriteAllText(install.Journal,old+"\n"+ReleaseFeed.FileHash(candidate)+"\n");
        File.Replace(candidate,install.Target,install.Backup);install.Recover();
        Check(old==ReleaseFeed.FileHash(install.Target),"interrupted swap recovered");
        install.Unpack(install.Package,release,candidate);
        install.Apply(release,candidate,()=>install.Boot(true,true));
        Check(ReleaseFeed.FileHash(install.Target)==ReleaseFeed.FileHash(Path.Combine(newer,"AIControlCenter.exe")) && old==ReleaseFeed.FileHash(install.Backup),"actual Windows v1.8.0 to v1.8.1 swap and native startup acknowledgement");
        Check(install.Boot(true,false),"actual restarted Windows application confirmed readiness and stayed open");
        foreach(var instance in System.Diagnostics.Process.GetProcessesByName("AIControlCenter")){
            using(instance){try{if(String.Equals(instance.MainModule.FileName,install.Target,StringComparison.OrdinalIgnoreCase)){instance.Kill();instance.WaitForExit();}}catch(System.ComponentModel.Win32Exception){}}
        }
        Check(prefs==ReleaseFeed.FileHash(config) && presets==ReleaseFeed.FileHash(Path.Combine(root,".acc-preview","workflows.xml")),"settings and presets preserved byte for byte");
        Reject(()=>install.Apply(release,candidate,()=>true),"install equal version refused");
        release.Version=new Version(1,7,0,0);Reject(()=>install.Apply(release,candidate,()=>true),"downgrade refused");
        foreach(var entry in new[]{"../escape","C:/escape","AIControlCenter.exe"}){
            var unsafeZip=Path.Combine(dir,Guid.NewGuid()+".zip");MakePackage(unsafeZip,newer,entry);
            release.Package.digest="sha256:"+ReleaseFeed.FileHash(unsafeZip);Reject(()=>install.Unpack(unsafeZip,release,candidate),"unsafe or duplicate ZIP entry");
        }
        Check(!File.Exists(Path.Combine(root,"escape")),"no archive traversal");
    }
    [STAThread] static int Main(string[] args){try{Run(args[0],args[1]);Console.WriteLine(passed+" updater checks passed.");return 0;}catch(Exception ex){Console.WriteLine(ex);return 1;}}
}
