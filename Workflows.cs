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

    public class StartupPreset
    {
        public string Id=Guid.NewGuid().ToString("N"), Name="Default";
        public List<string> Members=new List<string>();
        public override string ToString() { return Name; }
    }

    public class Workflows
    {
        internal static readonly string[] BuiltIns={"ollama","comfy","tavern","tailscale"};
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
            bool[] flags={legacy.IncludeOllama,legacy.IncludeComfy,legacy.IncludeTavern,legacy.IncludeTailscale};
            first.Members.AddRange(BuiltIns.Where((key,i)=>flags[i]));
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
            var presetIds=new HashSet<string>();var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var preset in Presets){
                if(String.IsNullOrWhiteSpace(preset.Name) || preset.Name.Length>100 || !names.Add(preset.Name.Trim()) || String.IsNullOrWhiteSpace(preset.Id) || !presetIds.Add(preset.Id))throw new InvalidDataException("Preset names and IDs must be unique.");
                if(preset.Members.Any(k=>!ids.Contains(k)) || preset.Members.Distinct().Count()!=preset.Members.Count)throw new InvalidDataException("Invalid preset membership.");
            }
            if(!presetIds.Contains(DefaultId))throw new InvalidDataException("A default preset is required.");
            if(!presetIds.Contains(ActiveId))ActiveId=DefaultId;
        }
        internal Workflows Copy(){
            return new Workflows{Revision=Revision,ActiveId=ActiveId,DefaultId=DefaultId,Applications=Applications.Select(a=>a.Copy()).ToList(),
                Presets=Presets.Select(p=>new StartupPreset{Id=p.Id,Name=p.Name,Members=p.Members.ToList()}).ToList()};
        }
        internal void Save(string path){
            Validate();
            Revision=ProfileFiles.Save(path,this,Revision,true);
        }
    }
}
