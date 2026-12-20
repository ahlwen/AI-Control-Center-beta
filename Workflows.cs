using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Xml.Serialization;

namespace AIControlCenter
{
    public enum MonitorMode { Automatic, Process, Port, ProcessAndPort, LaunchOnly }

    public class RegisteredApp
    {
        public string Id = Guid.NewGuid().ToString("N"), Name="", Target="", Arguments="", Directory="", ProcessPath="", HealthPath="";
        public MonitorMode Mode;
        public int Port, Timeout=120, Delay;
        public bool Detect=true, AllowClose=false;
        public override string ToString() { return Name; }
        internal RegisteredApp Copy() { return (RegisteredApp)MemberwiseClone(); }
        internal bool Script { get { return !Target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase); } }
        internal string IdentityPath { get { return String.IsNullOrWhiteSpace(ProcessPath) ? (Script ? "" : Target) : ProcessPath; } }
        internal bool UsesPort { get { return Mode==MonitorMode.Port || Mode==MonitorMode.ProcessAndPort; } }
        internal bool LaunchOnly { get { return Mode==MonitorMode.LaunchOnly || (Mode==MonitorMode.Automatic && IdentityPath==""); } }
        internal static RegisteredApp FromShortcut(string shortcut){
                    if(!Safety.PlainLocal(shortcut))throw new IOException("Select a regular local shortcut.");
                    dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));dynamic link=null;
                    try{link=shell.CreateShortcut(shortcut);string path=(string)link.TargetPath;string work=(string)link.WorkingDirectory;string arguments=(string)link.Arguments;
                        var candidate=new RegisteredApp{Name="Shortcut",Target=path,Directory=work,Arguments=arguments};candidate.Validate(true);
                        return candidate;
                    }finally{if(link!=null)System.Runtime.InteropServices.Marshal.FinalReleaseComObject(link);System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell);}
        }
        internal void Validate(bool launching)
        {
            if(String.IsNullOrWhiteSpace(Name) || Name.Length>100) throw new InvalidDataException("Enter an application name (up to 100 characters).");
            if(Target==null || Arguments==null || ProcessPath==null || HealthPath==null || Directory==null)
                throw new InvalidDataException("Incomplete application configuration.");
            string ext=Path.GetExtension(Target).ToLowerInvariant();
            if(!Safety.LocalPath(Target) || !new[]{".exe",".bat",".cmd"}.Contains(ext))
                throw new InvalidDataException("Select a local EXE, BAT or CMD file. For shortcuts, select the underlying program.");
            if(Directory!="" && !Safety.LocalPath(Directory)) throw new InvalidDataException("Choose a local working directory.");
            if(ProcessPath!="" && (!Safety.LocalPath(ProcessPath) || !ProcessPath.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))) throw new InvalidDataException("Process identity must be a local executable path.");
            if(!Enum.IsDefined(typeof(MonitorMode),Mode) || ((Mode==MonitorMode.Process || Mode==MonitorMode.ProcessAndPort) && IdentityPath=="")) throw new InvalidDataException("Select an executable to identify the process.");
            if(UsesPort && (Port<1 || Port>65535)) throw new InvalidDataException("Enter a port from 1 to 65535.");
            if(HealthPath!="" && (!UsesPort || !HealthPath.StartsWith("/") || HealthPath.StartsWith("//") || HealthPath.Contains("\\") || HealthPath.Any(Char.IsControl))) throw new InvalidDataException("Health checks require a port and a local HTTP path beginning with /.");
            if(Delay<0 || Delay>120 || Timeout<2 || Timeout>900 || Arguments.Any(Char.IsControl)) throw new InvalidDataException("Invalid delay, startup timeout or arguments.");
            if(launching && (!Safety.PlainLocal(Target) || !File.Exists(Target) || !Safety.PlainLocal(WorkingDirectory) || !System.IO.Directory.Exists(WorkingDirectory))) throw new IOException("Target or working directory missing, inaccessible, or linked.");
        }
        internal string WorkingDirectory { get { return Directory=="" ? Path.GetDirectoryName(Target) : Directory; } }
    }

    public class StartupDependency
    {
        public string Prerequisite,Dependent;
        internal StartupDependency Copy(){return (StartupDependency)MemberwiseClone();}
    }

    public class StartupPreset
    {
        public string Id=Guid.NewGuid().ToString("N"), Name="Default";
        public List<string> Members=new List<string>();
        public List<StartupDependency> Dependencies=new List<StartupDependency>();
        public bool ShouldSerializeDependencies(){return Dependencies!=null && Dependencies.Count!=0;}
        internal StartupPreset Copy(){
            var copy=(StartupPreset)MemberwiseClone();
            copy.Members=Members.ToList();copy.Dependencies=Dependencies.Select(d=>d.Copy()).ToList();
            return copy;
        }
        internal string[] Ordered(Workflows model){
            if(Dependencies==null)throw new InvalidDataException("Invalid dependency list.");
            if(Dependencies.Count==0)return Members.ToArray();
            var index=Members.Select((id,i)=>new{id,i}).ToDictionary(item=>item.id,item=>item.i);
            var outgoing=Members.ToDictionary(id=>id,id=>new List<string>());
            var incoming=Members.ToDictionary(id=>id,id=>new HashSet<string>());
            foreach(var rule in Dependencies){
                if(rule==null || rule.Prerequisite==null || rule.Dependent==null || !index.ContainsKey(rule.Prerequisite) || !index.ContainsKey(rule.Dependent))
                    throw new InvalidDataException("Both members of a dependency must be selected.");
                if(!incoming[rule.Dependent].Add(rule.Prerequisite))throw new InvalidDataException("Duplicate startup dependency.");
                outgoing[rule.Prerequisite].Add(rule.Dependent);
                var app=model.Applications.FirstOrDefault(a=>a.Id==rule.Prerequisite);
                if(app!=null && app.LaunchOnly)throw new InvalidDataException("A launch-only application cannot be a prerequisite.");
            }
            var eligible=new SortedSet<int>(Members.Where(id=>incoming[id].Count==0).Select(id=>index[id]));
            var order=new List<string>(Members.Count);
            while(eligible.Count!=0){
                int first=eligible.Min;eligible.Remove(first);
                string next=Members[first];order.Add(next);
                foreach(string dependent in outgoing[next]){
                    incoming[dependent].Remove(next);
                    if(incoming[dependent].Count==0)eligible.Add(index[dependent]);
                }
            }
            if(order.Count!=Members.Count)throw new InvalidDataException("Circular startup dependency in "+Name+".");
            return order.ToArray();
        }
        public override string ToString() { return Name; }
    }

    public class ServiceTab
    {
        // Either a built-in service key or RegisteredApp.Id. Order is the array order.
        [XmlAttribute] public string Id;
        [XmlAttribute] public bool Visible=true;
    }

    // XML membership is keyed independently of dashboard, launch and tab order.
    internal sealed class LegacyMember {
        internal readonly string Key,Name,Element;
        internal readonly Func<AppSettings,bool> Included;
        internal readonly Action<AppSettings,bool> Set;
        LegacyMember(string key,string name,string element,Func<AppSettings,bool> read,Action<AppSettings,bool> write){
            Key=key;Name=name;Element=element;Included=read;Set=write;
        }
        internal static readonly LegacyMember[] Dashboard={
            new LegacyMember("tavern","SillyTavern","IncludeTavern",s=>s.IncludeTavern,(s,v)=>s.IncludeTavern=v),
            new LegacyMember("ollama","Ollama","IncludeOllama",s=>s.IncludeOllama,(s,v)=>s.IncludeOllama=v),
            new LegacyMember("comfy","ComfyUI","IncludeComfy",s=>s.IncludeComfy,(s,v)=>s.IncludeComfy=v),
            new LegacyMember("tailscale","Tailscale","IncludeTailscale",s=>s.IncludeTailscale,(s,v)=>s.IncludeTailscale=v)
        };
        internal static readonly LegacyMember[] Optional={
            new LegacyMember("talemate","Talemate","IncludeTalemate",s=>s.IncludeTalemate,(s,v)=>s.IncludeTalemate=v),
            new LegacyMember("risuai","RisuAI","IncludeRisuAI",s=>s.IncludeRisuAI,(s,v)=>s.IncludeRisuAI=v)
        };
        internal static LegacyMember For(string key){return Dashboard.Concat(Optional).Single(m=>m.Key==key);}
    }

    public class Workflows
    {
        internal static readonly string[] BuiltIns={"ollama","comfy","tavern","tailscale","talemate","risuai"};
        // Keep the display defaults independent of preset launch order.
        static readonly string[] DefaultTabIds={"ollama","comfy","tavern","tailscale"};
        static ServiceTab[] DefaultTabs(){
            return DefaultTabIds.Select(id=>new ServiceTab{Id=id}).Concat(new[]{new ServiceTab{Id="talemate",Visible=false},new ServiceTab{Id="risuai",Visible=false}}).ToArray();
        }
        [XmlArrayItem("Tab")]
        public ServiceTab[] ServiceTabs=DefaultTabs();

        internal void ResetServiceTabs(){ServiceTabs=DefaultTabs();}

        void NormalizeServiceTabs(HashSet<string> ids){
            // Preserve the first occurrence, including hidden tabs. Registrations are opt-in.
            var seen=new HashSet<string>();
            var result=new List<ServiceTab>();
            foreach(var tab in ServiceTabs??new ServiceTab[0]){
                if(tab!=null && ids.Contains(tab.Id) && seen.Add(tab.Id))result.Add(tab);
            }
            foreach(string id in DefaultTabIds.Concat(new[]{"talemate","risuai"}))
                if(seen.Add(id))result.Add(new ServiceTab{Id=id,Visible=id!="talemate"&&id!="risuai"});
            ServiceTabs=result.ToArray();
        }

        public List<RegisteredApp> Applications=new List<RegisteredApp>();
        public List<StartupPreset> Presets=new List<StartupPreset>();
        public string ActiveId, DefaultId;
        internal StartupPreset Active { get { return Presets.First(p=>p.Id==ActiveId); } }
        internal static Workflows Load(string path,AppSettings legacy)
        {
            return File.Exists(path)?ReadFile(path):Default(legacy);
        }
        internal string Revision;
        internal static Workflows Default(AppSettings legacy){
            var result=new Workflows();var first=new StartupPreset();
            first.Members.AddRange(LegacyMember.Dashboard.Concat(LegacyMember.Optional).Where(member=>member.Included(legacy)).Select(member=>member.Key));
            result.Presets.Add(first);result.ActiveId=result.DefaultId=first.Id;return result;
        }
        internal static Workflows ReadFile(string path){
            try {
                string version;var result=ProfileFiles.Read<Workflows>(path,out version);
                result.Validate();result.Revision=version;return result;
            }catch(InvalidOperationException ex){throw new InvalidDataException("Invalid workflows XML. "+ex.GetBaseException().Message,ex);}
             catch(System.Xml.XmlException ex){throw new InvalidDataException("Invalid workflows XML. "+ex.Message,ex);}
        }
        internal void Validate()
        {
            if(Applications==null || Presets==null || Applications.Any(a=>a==null) || Presets.Any(p=>p==null || p.Members==null))
                throw new InvalidDataException("Missing application or preset data.");
            var ids=new HashSet<string>(BuiltIns);
            foreach(var app in Applications){
                Guid id;if(!Guid.TryParseExact(app.Id,"N",out id) || !ids.Add(app.Id))throw new InvalidDataException("Duplicate or invalid application ID.");
                app.Validate(false);
            }
            NormalizeServiceTabs(ids);
            var presetIds=new HashSet<string>();var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var preset in Presets){
                if(String.IsNullOrWhiteSpace(preset.Name) || preset.Name.Length>100 || !names.Add(preset.Name.Trim()) || String.IsNullOrWhiteSpace(preset.Id) || !presetIds.Add(preset.Id))throw new InvalidDataException("Preset names and IDs must be unique.");
                if(preset.Members.Any(k=>!ids.Contains(k)) || preset.Members.Distinct().Count()!=preset.Members.Count)throw new InvalidDataException("Invalid preset membership.");
                preset.Ordered(this);
            }
            if(!presetIds.Contains(DefaultId))throw new InvalidDataException("A default preset is required.");
            if(!presetIds.Contains(ActiveId))ActiveId=DefaultId;
        }
        internal Workflows Copy(){
            return new Workflows{Revision=Revision,ActiveId=ActiveId,DefaultId=DefaultId,Applications=Applications.Select(a=>a.Copy()).ToList(),
                ServiceTabs=ServiceTabs.Select(t=>new ServiceTab{Id=t.Id,Visible=t.Visible}).ToArray(),
                Presets=Presets.Select(p=>p.Copy()).ToList()};
        }
        internal void Save(string path){
            Validate();
            Revision=ProfileFiles.Save(path,this,Revision,true);
        }
    }
}
