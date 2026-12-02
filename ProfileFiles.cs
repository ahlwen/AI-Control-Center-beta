using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Xml.Serialization;

namespace AIControlCenter
{
    // Fixed sibling names bound the recovery footprint even if a process dies during cleanup.
    internal static class ProfileFiles
    {
        internal const string Missing = "missing";
        internal static string Revision(string path)
        {
            try { using (var f=File.OpenRead(path)) return Digest(f); }
            catch (FileNotFoundException) { return Missing; }
            catch (DirectoryNotFoundException) { return Missing; }
        }
        static string Digest(Stream stream)
        {
            using(var sha=SHA256.Create()) return Convert.ToBase64String(sha.ComputeHash(stream));
        }
        internal static T Read<T>(string path, out string revision)
        {
            using(var file=File.OpenRead(path))
            using(var reader=Safety.SettingsReader(file))
            {
                var value=(T)new XmlSerializer(typeof(T)).Deserialize(reader);
                if(Object.ReferenceEquals(value,null))throw new InvalidDataException("Missing configuration document.");
                while(reader.Read()) {} // Also reject trailing malformed or oversized content.
                file.Position=0;
                revision=Digest(file);
                return value;
            }
        }
        static void Validate(string path,bool workflow)
        {
            if(workflow) Workflows.ReadFile(path);
            else AppSettings.ReadFile(path);
        }
        static bool Valid(string path,bool workflow)
        {
            if(!File.Exists(path))return false;
            try { Validate(path,workflow);return true; }
            catch(InvalidDataException){return false;}
        }
        internal static FileStream Enter(string path)
        {
            string folder=Path.GetDirectoryName(path);
            Directory.CreateDirectory(folder);
            return new FileStream(Path.Combine(folder,"profile.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
        }
        static void CheckRevision(string path,string expected)
        {
            if(Revision(path)!=(expected??Missing))
                throw new IOException(Path.GetFileName(path)+" changed on disk. Reopen the application before saving again.");
        }
        static void Stage<T>(string candidate,T value,bool workflow)
        {
            File.Delete(candidate);
            using(var f=new FileStream(candidate,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                var doc=value as System.Xml.XmlDocument;
                if(doc!=null)doc.Save(f);else new XmlSerializer(typeof(T)).Serialize(f,value);
                if(workflow && f.Length>262144)throw new InvalidDataException("Workflow configuration exceeds the supported size.");
                f.Flush(true);
            }
            Validate(candidate,workflow);
        }
        static void CopyDurably(string source,string destination)
        {
            File.Delete(destination);
            File.Copy(source,destination);
            using(var file=new FileStream(destination,FileMode.Open,FileAccess.Write,FileShare.None))file.Flush(true);
        }
        static void SeedBackup(string source,string path,bool workflow)
        {
            string backup=path+".bak";
            if(Valid(backup,workflow))return;
            string seed=path+".seed";
            CopyDurably(source,seed);
            Validate(seed,workflow);
            if(File.Exists(backup))File.Replace(seed,backup,backup+".damaged");
            else File.Move(seed,backup);
        }
        static void Promote(string candidate,string path,bool workflow)
        {
            Validate(candidate,workflow);
            if(File.Exists(path) && Valid(path,workflow)){
                File.Replace(candidate,path,path+".bak");
                return;
            }
            SeedBackup(candidate,path,workflow);
            if(File.Exists(path))File.Replace(candidate,path,path+".damaged");
            else File.Move(candidate,path);
        }
        internal static void RestoreDocument<T>(string path,T value,bool workflow){
            string temp=path+".tmp";Stage(temp,value,workflow);Promote(temp,path,workflow);
        }
        static string Pending(string path){return Path.Combine(Path.GetDirectoryName(path),"settings.xml.setup");}
        static void CheckPending(string path){
            if(File.Exists(Pending(path)))throw new IOException("Setup was interrupted. Reopen the application to review it.");
        }
        internal static string Save<T>(string path,T value,string expected,bool workflow)
        {
            try{
                using(Enter(path)){
                    CheckPending(path);CheckRevision(path,expected);
                    string tmp=path+".tmp";
                    try{
                        Stage(tmp,value,workflow);
                        string next=Revision(tmp);
                        Promote(tmp,path,workflow);
                        return next;
                    }finally{File.Delete(tmp);}
                }
            }catch(Exception ex){throw new IOException("Could not save "+Path.GetFileName(path)+". "+ex.Message,ex);}
        }
        // The presence of settings.xml.setup means both staged documents have been validated.
        internal static void Setup(string settings,string workflows,AppSettings config,Workflows plan)
        {
            using(Enter(settings)){
                CheckPending(settings);CheckRevision(settings,config.Revision);CheckRevision(workflows,plan.Revision);
                plan.Validate();
                Stage(settings+".tmp",config,false);
                Stage(workflows+".setup",plan,true);
                File.Move(settings+".tmp",settings+".setup");
                FinishSetup(settings,workflows);
                config.Revision=Revision(settings);plan.Revision=Revision(workflows);
            }
        }
        static void FinishSetup(string settings,string workflows)
        {
            Validate(settings+".setup",false); Validate(workflows+".setup",true);
            foreach(string path in new[]{workflows,settings}){
                if(Revision(path)==Revision(path+".setup"))continue;
                CopyDurably(path+".setup",path+".tmp");
                Promote(path+".tmp",path,path==workflows);
            }
            File.Delete(settings+".setup");File.Delete(workflows+".setup");
        }
        // Called before constructing the form, its migration logic, timers or service controls.
        internal static bool Review(string settings,Func<string,bool> approve,out bool reviewed,bool beforeRestore=false)
        {
            reviewed=false;
            string dir=Path.GetDirectoryName(settings), workflows=Path.Combine(dir,"workflows.xml");
            if(!Directory.Exists(dir))return true;
            string[] components={settings,workflows};
            bool established=Directory.Exists(Path.Combine(dir,"themes")) || File.Exists(Path.Combine(dir,"profile.lock"))
                || File.Exists(settings+".pre-v1.7.bak") || File.Exists(settings+".pre-v1.4.bak");
            foreach(string path in components)
                established |= File.Exists(path) || File.Exists(path+".setup") || File.Exists(path+".bak") || File.Exists(path+".damaged");
            if(!established){
                if(!beforeRestore)return true;
                if(!approve("This folder has no existing profile. Initialize an empty profile before reviewing the restore? Automatic service startup will stay paused."))return false;
                var initial=new AppSettings();
                Setup(settings,workflows,initial,Workflows.Default(initial));
                reviewed=true;return true;
            }

            using(Enter(settings)){
                bool pending=File.Exists(settings+".setup");
                var repairs=new Dictionary<string,string>();
                var notes=new List<string>();
                if(pending){
                    if(!Valid(settings+".setup",false) || !Valid(workflows+".setup",true))
                        throw new InvalidDataException("Interrupted setup has an unreadable staged document. Keep a copy of this profile. Restore the two .setup files from a trusted copy, or move them aside together after reviewing the primary and backup files. "+dir);
                    notes.Add("Complete the interrupted setup using both staged files.");
                }else foreach(string path in components){
                    bool wf=path==workflows;
                    if(Valid(path,wf))continue;
                    string backup=path+".bak";
                    if(!Valid(backup,wf))backup=null;
                    if(backup==null && !wf){
                        foreach(string older in new[]{settings+".pre-v1.7.bak",settings+".pre-v1.4.bak"})
                            if(Valid(older,false)){backup=older;break;}
                    }
                    if(beforeRestore && backup==null)
                        throw new InvalidDataException("Restore paused. "+Path.GetFileName(path)+" has no valid recovery copy. Supply a trusted copy and reopen, or discard the staged restore and use normal configuration recovery.");
                    repairs.Add(path,backup);
                    notes.Add(Path.GetFileName(path)+(backup!=null?" will be restored from "+Path.GetFileName(backup)+"."
                        :" has no usable primary or valid backup. Recreate this component with defaults and preserve any damaged primary as .damaged. Cancel to restore a trusted copy yourself."));
                }
                if(notes.Count==0){
                    foreach(string path in components)SeedBackup(path,path,path==workflows);
                    return true;
                }
                if(!approve(String.Join(Environment.NewLine,notes.ToArray())+Environment.NewLine+
                    "Continue with automatic service startup paused for this session?"))return false;
                if(pending)FinishSetup(settings,workflows);
                else foreach(string path in components){
                    string backup;
                    if(!repairs.TryGetValue(path,out backup))continue;
                    bool wf=path==workflows;
                    if(backup!=null)CopyDurably(backup,path+".tmp");
                    else if(wf)Stage(path+".tmp",Workflows.Default(AppSettings.ReadFile(settings)),true);
                    else Stage(path+".tmp",new AppSettings(),false);
                    Promote(path+".tmp",path,wf);
                }
                reviewed=true;return true;
            }
        }
    }
}