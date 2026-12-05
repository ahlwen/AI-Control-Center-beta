using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Management;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Text.RegularExpressions;

namespace AIControlCenter {
    internal enum Area {Controller,Tavern,Comfy,Ollama,Tailscale,Custom,Preset,Profile,Updater}
    internal enum Decision {StartRequested,StopRequested,ExitObserved,ExternalDisappearance,LauncherExit,StateChanged,Offline,Starting,Stopping,NotConfigured,NotInstalled,Unresponsive,ListenerVerified,PortConflict,IdentityUncertain,InspectionDenied,PendingInstance,NoListener,Ready,NoResponse,Refused,Timeout,UnexpectedStatus,TransportFailure,Waiting,Skipped,Cancelled,StaleObservation,Validated,ValidationFailed,Recovered,Restored,Checking,Download,Failed,VpnUpIssued,VpnDownIssued,VpnAlreadyOffline,VpnDownVerified,VpnExitBlocked,VpnServiceRunning,VpnServiceStopped,VpnExitOverride}
    internal sealed class SupportEvents {
        const int Max=2048;
        readonly Stopwatch clock=Stopwatch.StartNew();
        internal const int Minutes=15;
        readonly Queue<string> recent=new Queue<string>();
        readonly List<string> session=new List<string>();
        long started;bool enabled;string status="Off";int serial;
        internal string Status{get{Expire();return status;}}
        internal bool Active{get{Expire();return enabled;}}
        internal void Start(){Clear();serial++;started=clock.ElapsedMilliseconds;enabled=true;status="Recording";}
        internal void Stop(){if(enabled){enabled=false;status="Stopped";}}
        internal void Clear(){enabled=false;session.Clear();status="Off";}
        internal void Expire(){if(enabled && clock.ElapsedMilliseconds-started>=Minutes*60000L){enabled=false;status="Stopped at 15 minutes";}}
        internal string[] Recent(){return recent.ToArray();}
        internal string[] Session(){Expire();return session.ToArray();}
        internal void Record(Area area,Decision decision,bool important,int number=0,long duration=-1){
            if(!important && !enabled)return;
            Expire();if(!important && !enabled)return;
            string severity=decision==Decision.Failed||decision==Decision.ValidationFailed?"error":
                decision==Decision.Timeout||decision==Decision.PortConflict||decision==Decision.InspectionDenied||decision==Decision.IdentityUncertain||decision==Decision.VpnExitBlocked||decision==Decision.Skipped?"warning":"info";
            string line=DateTime.UtcNow.ToString("o")+" "+severity+" "+area+" "+decision+
                (number!=0?" value="+number:"")+(duration>=0?" duration_ms="+duration:"");
            if(important){if(recent.Count==64)recent.Dequeue();recent.Enqueue(line);}
            if(enabled){session.Add("session="+serial+" "+line);if(session.Count==Max){enabled=false;status="Stopped at 2048 events";}}
        }
    }
    [DataContract]
    internal sealed class ReportRow {
        [DataMember]public string Section;
        [DataMember]public string Value;
        public override string ToString(){return Section+" | "+Value;}
    }
    [DataContract]
    internal sealed class SupportReport {
        [DataMember]public int Format=1;
        [DataMember]public string ApplicationVersion=typeof(MainForm).Assembly.GetName().Version.ToString(3);
        [DataMember]public string GeneratedUtc=DateTime.UtcNow.ToString("o");
        [DataMember]public List<ReportRow> Rows=new List<ReportRow>();
        internal void Add(string section,string value){Rows.Add(new ReportRow{Section=section,Value=value});}
        internal void Write(string path){
            string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{
                using(var file=new FileStream(temp,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None)){
                    using(var zip=new ZipArchive(file,ZipArchiveMode.Create,true)){
                        using(var w=new StreamWriter(zip.CreateEntry("Diagnostic-Report.md").Open(),new UTF8Encoding(false))){
                            w.WriteLine("# AI Control Center "+ApplicationVersion);w.WriteLine("Diagnostic format "+Format+" | "+GeneratedUtc);
                            foreach(var row in Rows)w.WriteLine("- "+row);
                        }
                        using(var stream=zip.CreateEntry("Diagnostic-Data.json").Open())new DataContractJsonSerializer(typeof(SupportReport)).WriteObject(stream,this);
                        if(Rows.Any(x=>x.Section=="Debug"))using(var w=new StreamWriter(zip.CreateEntry("Debug-Session.log").Open()))
                            foreach(var row in Rows.Where(x=>x.Section=="Debug"))w.WriteLine(row.Value);
                    }
                    file.Flush(true);
                }
                if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
            }finally{File.Delete(temp);}
        }
        [DataContract]sealed class PackageMetadata{[DataMember(Name="version")]public string Version {get;set;}}
        internal static string ServiceVersion(string root,bool tavern){
            if(!Safety.LocalPath(root))return "Unavailable";
            string path=Path.Combine(root,tavern?"package.json":"pyproject.toml");
            if(!Safety.PlainLocal(path))return "Unavailable";
            try{
                using(var f=File.OpenRead(path)){
                    if(f.Length>65536)return "Unavailable";
                    string version=null;
                    if(tavern){var metadata=(PackageMetadata)new DataContractJsonSerializer(typeof(PackageMetadata)).ReadObject(f);if(metadata!=null)version=metadata.Version;}
                    else using(var text=new StreamReader(f)){
                        bool project=false;string line;
                        while((line=text.ReadLine())!=null){
                            line=line.Trim();if(line.StartsWith("["))project=line=="[project]";
                            if(project){var match=Regex.Match(line,"^version\\s*=\\s*[\"']([0-9.]+)[\"']$");if(match.Success){version=match.Groups[1].Value;break;}}
                        }
                    }
                    Version parsed;if(version!=null && version.Length<32 && Version.TryParse(version,out parsed))return parsed.ToString();
                }
            }catch(IOException){}catch(UnauthorizedAccessException){}catch(SerializationException){}catch(System.Xml.XmlException){}
            return "Unavailable";
        }
        internal static string HardwareName(string name,bool gpu){
            if(name==null)return "Unavailable";
            string pattern=gpu?@"\b(?:NVIDIA (?:GeForce |RTX )?(?:RTX |GTX )?\d{3,4}(?: Ti| SUPER)?|(?:AMD )?Radeon RX \d{3,4}(?: XT)?|Intel(?:\(R\))? (?:UHD Graphics|Arc A) ?\d{2,4})\b":
                @"\b(?:i[3579]-\d{4,5}[A-Z]{0,3}|AMD Ryzen [3579] \d{4}[A-Z0-9]{0,3}|Intel\(R\) Core\(TM\) Ultra [579] \d{3}[A-Z]?)\b";
            var match=Regex.Match(name,pattern,RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
            return match.Success?match.Value:"Unavailable";
        }
        internal static string ReadHardware(string query,string field,bool gpu){
            try{
                using(var search=new ManagementObjectSearcher(new ManagementScope(),new ObjectQuery(query),new EnumerationOptions{Timeout=TimeSpan.FromSeconds(2),ReturnImmediately=true}))
                using(var rows=search.Get()){
                    ulong bytes=0;foreach(ManagementObject row in rows)using(row){
                        if(field!="Capacity")return HardwareName(row[field] as string,gpu);
                        if(row[field]==null)return "Unavailable";bytes+=Convert.ToUInt64(row[field]);
                    }
                    if(bytes>0)return (bytes/(1024*1024))+" MiB";
                }
            }catch(ManagementException){}catch(UnauthorizedAccessException){}catch(System.Runtime.InteropServices.COMException){}
            return "Unavailable";
        }
    }
}
