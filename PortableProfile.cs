using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml.Serialization;

namespace AIControlCenter {
    // Only fixed profile components and canonical GUID theme names can cross this boundary.
    internal sealed class PortableProfile : IDisposable {
        internal readonly string Folder;
        internal AppSettings Settings;
        internal Workflows Plan;
        internal Version SourceVersion;
        const int TotalLimit=64*1024*1024, ThemeLimit=14*1024*1024, XmlLimit=262144;
        PortableProfile(){
            Folder=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"acc-profile-"+Guid.NewGuid().ToString("N"))).FullName;
        }
        public void Dispose(){if(Directory.Exists(Folder))Directory.Delete(Folder,true);}
        static bool Theme(string name){
            Guid id;
            return name.Length==41 && name.EndsWith(".acctheme",StringComparison.Ordinal) &&
                Guid.TryParseExact(name.Substring(0,32),"N",out id) && name==id.ToString("N")+".acctheme";
        }
        internal string[] Themes(){return Directory.GetFiles(Folder,"*.acctheme").Select(Path.GetFileName).OrderBy(n=>n).ToArray();}
        static void Flush(string path){using(var f=new FileStream(path,FileMode.Open,FileAccess.Write,FileShare.None))f.Flush(true);}
        static void Serialize(string path,object value){
            using(var f=File.Create(path)){new XmlSerializer(value.GetType()).Serialize(f,value);f.Flush(true);}
        }
        static void PlainFile(string path){
            if(!Safety.PlainLocal(path))throw new IOException("A profile component is inaccessible or linked.");
        }
        internal static PortableProfile Current(string profile,bool privateSnapshot){
            var p=new PortableProfile();
            try{
                string settings=Path.Combine(profile,"settings.xml"),workflows=Path.Combine(profile,"workflows.xml");
                PlainFile(settings);p.Settings=AppSettings.ReadFile(settings);
                PlainFile(workflows);p.Plan=Workflows.ReadFile(workflows);
                p.SourceVersion=typeof(MainForm).Assembly.GetName().Version;
                if(!privateSnapshot){
                    var defaults=new AppSettings();
                    string selected=p.Settings.SelectedTheme;Guid themeId;
                    foreach(var field in typeof(AppSettings).GetFields())
                        if(field.FieldType==typeof(string))field.SetValue(p.Settings,field.GetValue(defaults));
                    if(VisualTheme.Builtins.Any(t=>t.Id==selected)||Guid.TryParseExact(selected,"N",out themeId))p.Settings.SelectedTheme=selected;
                    int index=0;
                    foreach(var app in p.Plan.Applications){
                        string root=Path.Combine(Path.GetPathRoot(Environment.SystemDirectory),"Reconnect",app.Id);
                        string ext=Path.GetExtension(app.Target).ToLowerInvariant();
                        app.Name="Application "+(++index);app.Target=Path.Combine(root,"application"+ext);
                        app.Directory="";app.Arguments="";app.HealthPath="";
                        if(app.ProcessPath!="")app.ProcessPath=Path.Combine(root,"process.exe");
                    }
                    index=0;
                    foreach(var preset in p.Plan.Presets){
                        preset.Name="Preset "+(++index);
                        Guid id;
                        if(!Guid.TryParseExact(preset.Id,"N",out id)){
                            string old=preset.Id;preset.Id=Guid.NewGuid().ToString("N");
                            if(old==p.Plan.ActiveId)p.Plan.ActiveId=preset.Id;if(old==p.Plan.DefaultId)p.Plan.DefaultId=preset.Id;
                        }
                    }
                }
                string dir=Path.Combine(profile,"themes");long total=0;int count=0;
                if(Present(dir)){
                    PlainFile(dir);
                    foreach(var file in Directory.EnumerateFiles(dir,"*.acctheme")){
                        string name=Path.GetFileName(file);if(!Theme(name))continue;
                        PlainFile(file);total+=new FileInfo(file).Length;
                        if(++count>64 || total>TotalLimit)throw new IOException("Theme collection exceeds the portable backup limit.");
                        var theme=ThemeFiles.Read(file);
                        if(privateSnapshot)File.Copy(file,Path.Combine(p.Folder,name));
                        else{theme.Name="Custom theme "+count;theme.Header=null;theme.Wallpaper=null;ThemeFiles.Write(Path.Combine(p.Folder,name),theme);}
                    }
                }
                Guid selectedId;
                if(privateSnapshot && Guid.TryParseExact(p.Settings.SelectedTheme,"N",out selectedId) &&
                    !File.Exists(Path.Combine(p.Folder,selectedId.ToString("N")+".acctheme")))
                    throw new IOException("The selected custom theme is missing. Restore its file or select an available theme before creating a full backup or applying a restore.");
                return p;
            }catch{p.Dispose();throw;}
        }
        string Manifest(){
            var entries=new[]{"settings.xml","workflows.xml"}.Concat(Themes());
            return "ACC-BACKUP/1\n"+SourceVersion+"\n"+String.Join("\n",entries.Select(n=>n+" "+ProfileFiles.Revision(Path.Combine(Folder,n))));
        }
        internal void Write(string destination){
            string temp=destination+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{
                string settings=Path.Combine(Folder,"settings.xml"),plan=Path.Combine(Folder,"workflows.xml");
                Serialize(settings,Settings);Serialize(plan,Plan);AppSettings.ReadFile(settings);Workflows.ReadFile(plan);
                File.WriteAllText(Path.Combine(Folder,"format.txt"),Manifest(),Encoding.ASCII);
                using(var f=new FileStream(temp,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None)){
                    using(var zip=new ZipArchive(f,ZipArchiveMode.Create,true)){
                        foreach(string name in new[]{"format.txt","settings.xml","workflows.xml"}.Concat(Themes()))
                            using(var from=File.OpenRead(Path.Combine(Folder,name)))using(var to=zip.CreateEntry(name,CompressionLevel.NoCompression).Open())from.CopyTo(to);
                    }
                    f.Flush(true);
                }
                using(Read(temp)){}
                if(File.Exists(destination))File.Replace(temp,destination,null);else File.Move(temp,destination);
            }finally{File.Delete(temp);}
        }
        internal static PortableProfile Read(string path){
            var p=new PortableProfile();
            try{
                using(var f=File.OpenRead(path)){
                    if(f.Length<22 || f.Length>TotalLimit)throw new InvalidDataException("Invalid backup size.");
                    f.Position=f.Length-22;
                    using(var rd=new BinaryReader(f,Encoding.UTF8,true)){
                        if(rd.ReadUInt32()!=0x06054b50 || rd.ReadUInt32()!=0)throw new InvalidDataException("Invalid ZIP trailer.");
                        int count=rd.ReadUInt16();if(count<3||count>67||rd.ReadUInt16()!=count)throw new InvalidDataException("Invalid backup entry count.");
                        long size=rd.ReadUInt32(),offset=rd.ReadUInt32();
                        if(size>32768 || offset+size!=f.Length-22 || rd.ReadUInt16()!=0)throw new InvalidDataException("Unsupported backup archive.");
                    }
                    f.Position=0;
                    using(var zip=new ZipArchive(f,ZipArchiveMode.Read)){
                        long total=0;byte[] buffer=new byte[32768];
                        var names=new HashSet<string>(StringComparer.Ordinal);
                        foreach(var entry in zip.Entries){
                            string n=entry.FullName;int limit=n=="format.txt"?8192:n=="settings.xml"||n=="workflows.xml"?XmlLimit:Theme(n)?ThemeLimit:0;
                            if(n.IndexOfAny(new[]{'/',(char)92,':'})>=0 || n==".." || n==".")
                                throw new InvalidDataException("Unsafe backup path.");
                            if(limit==0)throw new InvalidDataException("Unsupported backup entry.");
                            if(!names.Add(n))throw new InvalidDataException("Duplicate backup entry.");
                            if(entry.Length>limit)throw new InvalidDataException("Backup entry exceeds size limit.");
                            if((total+=entry.Length)>TotalLimit)throw new InvalidDataException("Expanded backup exceeds size limit.");
                        }
                        foreach(string required in new[]{"format.txt","settings.xml","workflows.xml"})
                            if(!names.Contains(required))throw new InvalidDataException("Missing required backup entry: "+required);
                        foreach(var entry in zip.Entries){
                            string n=entry.FullName;
                            string target=Path.Combine(p.Folder,n);
                            using(var input=entry.Open())using(var output=new FileStream(target,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                                int got;while((got=input.Read(buffer,0,buffer.Length))>0){
                                    if(output.Length+got>entry.Length)throw new InvalidDataException("Entry exceeds declared size.");
                                    output.Write(buffer,0,got);
                                }
                                if(output.Length!=entry.Length)throw new InvalidDataException("Incomplete backup entry.");
                            }
                            if(Theme(n))ThemeFiles.Read(target);
                        }
                    }
                }
                string[] info=File.ReadAllText(Path.Combine(p.Folder,"format.txt")).Split('\n');
                if(info.Length<4||info[0]!="ACC-BACKUP/1"||!Version.TryParse(info[1],out p.SourceVersion))throw new InvalidDataException("Unsupported backup format.");
                if(String.Join("\n",info)!=p.Manifest())throw new InvalidDataException("Backup component checksum mismatch.");
                p.Settings=AppSettings.ReadFile(Path.Combine(p.Folder,"settings.xml"));p.Plan=Workflows.ReadFile(Path.Combine(p.Folder,"workflows.xml"));return p;
            }catch{p.Dispose();throw;}
        }
        internal const string Pending="restore.pending", Previous="previous-profile.accbackup";
        internal static bool Present(string path){
            try{File.GetAttributes(path);return true;}catch(FileNotFoundException){return false;}catch(DirectoryNotFoundException){return false;}
        }
        internal static bool NeedsReview(string dir){return Present(Path.Combine(dir,Pending))||Present(Path.Combine(dir,"restore.active"));}
        internal static bool ValidArchive(string path){
            if(!Present(path))return false;
            PlainFile(path);
            try{using(Read(path))return true;}
            catch(InvalidDataException){return false;}
            catch(IOException){return false;}
        }
        // A one-byte legacy marker proves only that promotion started. A completed
        // marker binds both installed documents and the exact custom theme set.
        static string Installed(string dir){
            using(var p=Current(dir,true)){
                return "complete\n"+p.Settings.Revision+"\n"+p.Plan.Revision+"\n"+
                    String.Join("\n",p.Themes().Select(n=>n+" "+ProfileFiles.Revision(Path.Combine(p.Folder,n))));
            }
        }
        internal static bool Completed(string dir){
            string path=Path.Combine(dir,"restore.active");
            PlainFile(path);
            long length=new FileInfo(path).Length;
            if(length<2 || length>8192)return false;
            try{return File.ReadAllText(path)==Installed(dir);}
            catch(InvalidDataException){return false;}
            catch(IOException){return false;}
        }
        internal static void KeepInstalled(string dir){
            using(ProfileFiles.Enter(Path.Combine(dir,"settings.xml"))){
                if(!Completed(dir))throw new IOException("The installed profile changed during review.");
                File.Delete(Path.Combine(dir,Pending));
                File.Delete(Path.Combine(dir,"restore.active"));
            }
        }
        internal static void Finish(string dir,bool undo,Action afterTheme=null,PortableProfile approved=null,Action<string> checkpoint=null){
            string active=Path.Combine(dir,"restore.active"),pending=Path.Combine(dir,Pending),previous=Path.Combine(dir,Previous);
            PlainFile(dir);
            foreach(string name in new[]{Pending,Previous,"restore.active","settings.xml","workflows.xml","profile.lock"}){string path=Path.Combine(dir,name);if(File.Exists(path))PlainFile(path);}
            using(ProfileFiles.Enter(Path.Combine(dir,"settings.xml"))){
                if(undo && !Present(active)){File.Delete(pending);return;}
                if(Present(Path.Combine(dir,"settings.xml.setup")))throw new IOException("Complete interrupted configuration setup before restoring a backup.");
                if(Present(active) && !undo){
                    try{using(Read(previous)){}}
                    catch(IOException ex){throw new IOException("Restore paused. Recover the previous-profile.accbackup for this interrupted restore from a trusted copy before retrying.",ex);}
                }
                if(approved!=null)approved.Write(pending);
                if(!Present(active)){
                    using(Read(pending)){}
                    using(var current=Current(dir,true))current.Write(previous);
                    using(var f=new FileStream(active,FileMode.CreateNew,FileAccess.Write,FileShare.None)){f.WriteByte(1);f.Flush(true);}
                }
                if(checkpoint!=null)checkpoint("active");
                using(var loaded=approved==null?Read(undo?previous:pending):null){
                    var data=approved??loaded;
                    // Invalidate an earlier completion before retry or undo changes live files.
                    using(var marker=new FileStream(active,FileMode.Truncate,FileAccess.Write,FileShare.None)){
                        marker.WriteByte(1);marker.Flush(true);
                    }
                    string themes=Directory.CreateDirectory(Path.Combine(dir,"themes")).FullName;PlainFile(themes);
                    var wanted=new HashSet<string>(data.Themes(),StringComparer.OrdinalIgnoreCase);
                    foreach(string name in wanted){
                        string target=Path.Combine(themes,name),temp=Path.Combine(themes,".restore.tmp");
                        if(File.Exists(target))PlainFile(target);
                        File.Delete(temp);File.Copy(Path.Combine(data.Folder,name),temp);Flush(temp);
                        if(File.Exists(target))File.Replace(temp,target,null);else File.Move(temp,target);
                    }
                    foreach(string file in Directory.EnumerateFiles(themes,"*.acctheme")){
                        if(Theme(Path.GetFileName(file))&&!wanted.Contains(Path.GetFileName(file))){PlainFile(file);File.Delete(file);}
                    }
                    if(afterTheme!=null)afterTheme();
                    ProfileFiles.RestoreDocument(Path.Combine(dir,"workflows.xml"),data.Plan,true);
                    if(checkpoint!=null)checkpoint("workflows");
                    ProfileFiles.RestoreDocument(Path.Combine(dir,"settings.xml"),data.Settings,false);
                }
                // Keep the gate active across both promotions, including any failed cleanup.
                if(checkpoint!=null)checkpoint("settings");
                byte[] stamp=Encoding.ASCII.GetBytes(Installed(dir));
                using(var marker=new FileStream(active,FileMode.Truncate,FileAccess.Write,FileShare.None)){
                    marker.Write(stamp,0,stamp.Length);marker.Flush(true);
                }
                if(checkpoint!=null)checkpoint("stamped");
                File.Delete(pending);
                if(checkpoint!=null)checkpoint("cleanup");
                File.Delete(active);
            }
        }
    }
}
