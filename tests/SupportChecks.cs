using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Windows.Forms;
using AIControlCenter;

class SupportChecks {
    const string Secret="synthetic-token-5011";
    static int count;
    static void Check(bool ok,string label){if(!ok)throw new Exception(label);count++;Console.WriteLine("PASS "+label);}
    static void Reject(Action action,string label){try{action();}catch{Check(true,label);return;}throw new Exception(label);}
    static string PathIn(string dir,string name){return Path.Combine(dir,name);}
    static string Fixture(string dir,string theme,bool incoming){
        Directory.CreateDirectory(dir);string cfg=PathIn(dir,"settings.xml");
        var s=new AppSettings{ManageVpn=true,VpnCli=PathIn(dir,"tailscale.exe"),VpnDirectory=dir,VpnWork=dir,
            AutoConnectTailscale=incoming,AutoStartTavern=incoming,SelectedTheme=theme,TavernArgs=Secret,ComfyHost=Secret,UpdateMode=UpdatePreference.Notify};
        File.Copy(Assembly.GetExecutingAssembly().Location,s.VpnCli);
        File.Copy(typeof(MainForm).Assembly.Location,PathIn(dir,"AIControlCenter.exe"));
        var w=Workflows.Default(s);var app=new RegisteredApp{Name=Secret,Target=PathIn(dir,Secret+".exe"),Arguments=Secret,HealthPath="/?token="+Secret,Mode=MonitorMode.Port,Port=51194};
        w.Applications.Add(app);w.Active.Members.Add(app.Id);w.Active.Members.Add("comfy");w.Active.Members=w.Active.Members.Distinct().ToList();w.Active.Name=Secret;
        w.Active.Dependencies.Add(new StartupDependency{Prerequisite="comfy",Dependent=app.Id});ProfileFiles.Setup(cfg,PathIn(dir,"workflows.xml"),s,w);
        return cfg;
    }
    static List<string> Contents(string path){
        using(var zip=new ZipArchive(File.OpenRead(path)))return zip.Entries.Select(e=>{using(var r=new StreamReader(e.Open()))return r.ReadToEnd();}).ToList();
    }
    static void ExpectInvalid(string path,string reason){
        try{using(PortableProfile.Read(path)){}}
        catch(InvalidDataException ex){Check(ex.Message==reason,reason+" Got: "+ex.Message);return;}
        throw new Exception("Accepted invalid archive: "+reason);
    }
    static void Entry(ZipArchive zip,string name,byte[] bytes){
        using(var output=zip.CreateEntry(name).Open())output.Write(bytes,0,bytes.Length);
    }
    static void Mutate(string original,string path,Action<ZipArchive> change){
        File.Copy(original,path,true);
        using(var zip=new ZipArchive(File.Open(path,FileMode.Open),ZipArchiveMode.Update))change(zip);
    }
    static void ReplaceXml(ZipArchive zip,string name,byte[] bytes){
        var manifest=zip.GetEntry("format.txt");string[] lines;
        using(var reader=new StreamReader(manifest.Open()))lines=reader.ReadToEnd().Split('\n');
        int index=Array.FindIndex(lines,x=>x.StartsWith(name+" ",StringComparison.Ordinal));
        using(var sha=System.Security.Cryptography.SHA256.Create())lines[index]=name+" "+Convert.ToBase64String(sha.ComputeHash(bytes));
        manifest.Delete();Entry(zip,"format.txt",Encoding.ASCII.GetBytes(String.Join("\n",lines)));
        zip.GetEntry(name).Delete();Entry(zip,name,bytes);
    }
    // Pad before the central directory, preserving entry bytes, offsets and CRCs.
    // This gives deterministic sizes even when the host ignores NoCompression.
    static void PadZip(string source,string target,int size){
        byte[] bytes=File.ReadAllBytes(source);
        int offset=BitConverter.ToInt32(bytes,bytes.Length-6);
        int destination=size-(bytes.Length-offset);
        BitConverter.GetBytes(destination).CopyTo(bytes,bytes.Length-6);
        using(var file=File.Create(target)){
            file.Write(bytes,0,offset);file.Position=destination;
            file.Write(bytes,offset,bytes.Length-offset);
        }
    }
    static void LargeArchive(string full,string path,string themed){
        string temp=path+".acctheme";
        PadZip(themed,temp,12*1024*1024);
        ThemeFiles.Read(temp);
        string hash=ProfileFiles.Revision(temp);byte[] data=File.ReadAllBytes(temp);
        using(var original=new ZipArchive(File.OpenRead(full),ZipArchiveMode.Read))
        using(var zip=new ZipArchive(File.Create(path),ZipArchiveMode.Create)){
            string[] lines;
            using(var reader=new StreamReader(original.GetEntry("format.txt").Open()))lines=reader.ReadToEnd().Split('\n');
            var themes=lines.Skip(4).ToList();
            foreach(var entry in original.Entries)if(entry.FullName!="format.txt")
                using(var input=entry.Open())using(var output=zip.CreateEntry(entry.FullName).Open())input.CopyTo(output);
            for(int i=0;i<6;i++){
                string name=Guid.NewGuid().ToString("N")+".acctheme";
                Entry(zip,name,data);themes.Add(name+" "+hash);
            }
            Entry(zip,"format.txt",Encoding.ASCII.GetBytes(String.Join("\n",lines.Take(4).Concat(themes.OrderBy(x=>x,StringComparer.Ordinal)))));
        }
    }
    static void Backups(string root,string art){
        string a=PathIn(root,"origin"),b=PathIn(root,"destination");
        var id=Guid.NewGuid().ToString("N");Fixture(a,id,true);string dest=Fixture(b,"Daylight",false);
        var theme=VisualTheme.Builtins[0].Copy();theme.Name=Secret;theme.Header=ThemeFiles.ImportImage(art);
        string themed=PathIn(Directory.CreateDirectory(PathIn(a,"themes")).FullName,id+".acctheme");ThemeFiles.Write(themed,theme);
        string versions=Directory.CreateDirectory(PathIn(root,"versions")).FullName;
        File.WriteAllText(PathIn(versions,"package.json"),"{\"version\":\"1.22.3\",\"unrelated\":\""+Secret+"\"}");
        File.WriteAllText(PathIn(versions,"pyproject.toml"),"[project]\nversion = \"0.4.17\"");
        Check(SupportReport.ServiceVersion(versions,true)=="1.22.3" && SupportReport.ServiceVersion(versions,false)=="0.4.17","read only numeric application versions from bounded metadata");
        File.WriteAllText(PathIn(versions,"package.json"),"{\"version\":\""+Secret+"\"}");
        Check(SupportReport.ServiceVersion(versions,true)=="Unavailable","private or unknown version metadata never exported");
        string clean=PathIn(root,"clean.accbackup"),full=PathIn(root,"full.accbackup");
        using(var p=PortableProfile.Current(a,false))p.Write(clean);
        using(var p=PortableProfile.Read(clean)){
            Check(!Contents(clean).Any(x=>x.Contains(Secret)) && p.Plan.Applications[0].Arguments=="" && p.Settings.ComfyHost!=""+Secret,"default export omits private fields");
            var scrubbed=ThemeFiles.Read(PathIn(p.Folder,id+".acctheme"));Check(scrubbed.Header==null && scrubbed.Name!=Secret,"default export removes private artwork and labels");
        }
        using(var p=PortableProfile.Current(a,true))p.Write(full);
        using(var p=PortableProfile.Read(full)){
            Check(p.Plan.Active.Dependencies.Count==1 && p.Settings.SelectedTheme==id && p.Settings.UpdateMode==UpdatePreference.Notify,"full backup retains stable rules, preference and selected theme");
            Check(ThemeFiles.Read(PathIn(p.Folder,id+".acctheme")).Header.SequenceEqual(theme.Header),"full backup retains artwork");
            Check(!File.Exists(p.Plan.Applications[0].Target),"missing custom target can be identified without launch");
            p.Plan.Applications[0].Target=PathIn(b,"replacement.exe");p.Settings.VpnWork=b;p.Write(PathIn(b,PortableProfile.Pending));
        }
        string old=ProfileFiles.Revision(dest);bool reviewed;
        Check(!MainForm.RestoreGate(dest,true,_=>{throw new Exception("unexpected prompt");},out reviewed) && !reviewed,"updater handshake cannot activate staged profile");
        Check(!MainForm.RestoreGate(dest,false,_=>DialogResult.Cancel,out reviewed) && old==ProfileFiles.Revision(dest),"cancel before apply performs no live write");
        Reject(()=>PortableProfile.Finish(b,false,()=>{throw new IOException("simulated interruption");}),"interrupt after theme promotion");
        Check(PortableProfile.NeedsReview(b)&&File.Exists(PathIn(b,PortableProfile.Previous)),"interrupted restore keeps gate and complete rollback copy");
        Check(MainForm.RestoreGate(dest,false,mode=>mode==MainForm.RestoreChoice.Retry?DialogResult.No:DialogResult.Cancel,out reviewed) && reviewed,"previous profile can be recovered before monitoring");
        Check(AppSettings.ReadFile(dest).SelectedTheme=="Daylight" && !File.Exists(PathIn(PathIn(b,"themes"),id+".acctheme")),"rollback removes incoming artwork and restores settings");
        File.Copy(full,PathIn(b,PortableProfile.Pending));
        Check(!MainForm.RestoreGate(dest,false,_=>DialogResult.Yes,out reviewed,p=>false) && old==ProfileFiles.Revision(dest),"declining actual staged paths leaves current profile active on disk");
        Check(MainForm.RestoreGate(dest,false,_=>DialogResult.Yes,out reviewed,p=>{p.Plan.Applications[0].Target=PathIn(b,"corrected.exe");return true;}) && reviewed &&
            Workflows.ReadFile(PathIn(b,"workflows.xml")).Applications[0].Target==PathIn(b,"corrected.exe"),"activation commits the reviewed path correction");
        Check(AppSettings.ReadFile(dest).SelectedTheme==id && Workflows.ReadFile(PathIn(b,"workflows.xml")).Active.Dependencies.Count==1,"complete restore preserves dependencies and theme identity");
        Check(!File.Exists(PathIn(a,"invoked"))&&!File.Exists(PathIn(b,"invoked")),"import, review gate and recovery never invoke configured CLI");
        string invalid=PathIn(root,"invalid.zip");
        foreach(string name in new[]{"../outside","C:/outside","Themes/a.png",@"..\outside","payload.exe","settings.xml"}){
            Mutate(full,invalid,z=>Entry(z,name,new byte[8]));
            ExpectInvalid(invalid,name=="settings.xml"?"Duplicate backup entry.":name=="payload.exe"?"Unsupported backup entry.":"Unsafe backup path.");
        }
        foreach(string name in new[]{"settings.xml","workflows.xml","format.txt"}){
            Mutate(full,invalid,z=>z.GetEntry(name).Delete());
            ExpectInvalid(invalid,"Missing required backup entry: "+name);
        }
        foreach(string name in new[]{"settings.xml","workflows.xml"}){
            foreach(int length in new[]{262143,262144,262145}){
                Mutate(full,invalid,z=>{
                    byte[] bytes;
                    using(var input=z.GetEntry(name).Open())using(var output=new MemoryStream()){input.CopyTo(output);bytes=output.ToArray();}
                    int size=bytes.Length;Array.Resize(ref bytes,length);
                    for(int i=size;i<length;i++)bytes[i]=32;
                    ReplaceXml(z,name,bytes);
                });
                if(length>262144)ExpectInvalid(invalid,"Backup entry exceeds size limit.");
                else using(PortableProfile.Read(invalid)){Check(true,"accepted "+name+" length "+length);}
            }
        }
        Mutate(full,invalid,z=>{z.GetEntry("format.txt").Delete();Entry(z,"format.txt",Encoding.ASCII.GetBytes("malformed"));});
        ExpectInvalid(invalid,"Unsupported backup format.");
        Mutate(full,invalid,z=>{z.GetEntry("workflows.xml").Delete();Entry(z,"workflows.xml",Encoding.UTF8.GetBytes("<Workflows />"));});
        ExpectInvalid(invalid,"Backup component checksum mismatch.");
        Mutate(full,invalid,z=>ReplaceXml(z,"settings.xml",Encoding.UTF8.GetBytes("<!DOCTYPE AppSettings><AppSettings/>")));
        try{using(PortableProfile.Read(invalid)){}throw new Exception("DTD accepted");}
        catch(InvalidDataException ex){Check(ex.GetBaseException() is System.Xml.XmlException &&
            ex.GetBaseException().Message.Contains("DTD"),"DTD rejected by XML reader");}
        using(var f=File.OpenRead(full)){File.WriteAllBytes(invalid,new byte[(int)(f.Length/3)]);}
        ExpectInvalid(invalid,"Invalid ZIP trailer.");
        LargeArchive(full,invalid,themed);
        ExpectInvalid(invalid,"Expanded backup exceeds size limit.");
        PadZip(full,invalid,64*1024*1024+1);
        ExpectInvalid(invalid,"Invalid backup size.");
    }
    static void PreviewCases(){
        var app=new RegisteredApp{Name="Editor",Target="editor.exe",AllowClose=true,Timeout=45,Delay=3};
        var plan=Workflows.Default(new AppSettings());plan.Applications.Add(app);plan.Active.Members.Add(app.Id);
        string preset=WorkflowEditor.PresetSummary(plan,plan.Active);
        Check(preset.Contains("(default)") && preset.Contains("(active)") && preset.Contains("Editor") &&
            preset.Contains("Tailscale") && !preset.Contains("ComfyUI"),"preview lists effective preset members");
        string text=WorkflowEditor.MonitoringSummary(app);
        Check(text.Contains("own window only") && text.Contains("45s") && text.Contains("3s"),"owned window policy and timing");
        app.Target="script.cmd";app.Detect=false;
        text=WorkflowEditor.MonitoringSummary(app);
        Check(text.Contains("Launch only") && text.Contains("guard off") && text.Contains("unsupported"),"automatic script guard and close restrictions");
        app.Mode=MonitorMode.Port;app.Port=5678;app.HealthPath="/private";app.AllowClose=false;
        text=WorkflowEditor.MonitoringSummary(app);
        Check(text.Contains("unverified") && text.Contains("5678") && text.Contains("HTTP") && !text.Contains("/private") &&
            text.Contains("No close permission") && app.HealthPath=="/private","endpoint-only preview preserves settings");
        app.Target="node.exe";app.AllowClose=true;app.Mode=MonitorMode.ProcessAndPort;
        text=WorkflowEditor.MonitoringSummary(app);
        Check(text.Contains("Process and port") && text.Contains("unsupported"),"shared runtime close restriction");
    }
    static void MigrationCases(string root){
        string dir=Directory.CreateDirectory(PathIn(root,"legacy")).FullName;
        string historical=PathIn(dir,"historical.xml");
        for(int mask=0;mask<16;mask++){
            var expected=new List<string>();
            var xml=new StringBuilder("<AppSettings><IncludeFuture>true</IncludeFuture>");
            foreach(var item in new[]{new{Key="ollama",Tag="IncludeOllama",Bit=1},new{Key="comfy",Tag="IncludeComfy",Bit=2},
                new{Key="tavern",Tag="IncludeTavern",Bit=4},new{Key="tailscale",Tag="IncludeTailscale",Bit=8}}){
                bool included=(mask&item.Bit)!=0;
                if(included)expected.Add(item.Key);
                xml.Append("<"+item.Tag+">"+(included?"true":"false")+"</"+item.Tag+">");
            }
            File.WriteAllText(historical,xml.Append("</AppSettings>").ToString());
            var legacy=AppSettings.ReadFile(historical);
            var imported=Workflows.Default(legacy);
            Array.Reverse(imported.ServiceTabs);
            var mirror=new AppSettings();
            foreach(var member in LegacyMember.Dashboard)member.Set(mirror,imported.Active.Members.Contains(member.Key));
            var expectedSet=new HashSet<string>(expected,StringComparer.Ordinal);
            var actualSet=new HashSet<string>(imported.Active.Members,StringComparer.Ordinal);
            var mirrored=Workflows.Default(mirror).Active.Members;
            var mirroredSet=new HashSet<string>(mirrored,StringComparer.Ordinal);
            Check(actualSet.Count==imported.Active.Members.Count && actualSet.SetEquals(expectedSet) &&
                mirroredSet.Count==mirrored.Count && mirroredSet.SetEquals(expectedSet),
                "legacy membership independent of tab order "+mask);
        }
        File.WriteAllText(historical,"<AppSettings><IncludeOllama>invalid</IncludeOllama></AppSettings>");
        try{AppSettings.ReadFile(historical);throw new Exception("Malformed flag accepted");}
        catch(InvalidDataException){Check(File.ReadAllText(historical).Contains("invalid"),"malformed legacy flag preserved for recovery");}
        string cfg=PathIn(dir,"settings.xml"),wf=PathIn(dir,"workflows.xml");
        File.WriteAllText(cfg,"<AppSettings><IncludeTavern>false</IncludeTavern><IncludeComfy>true</IncludeComfy>"+
            "<AutoStartOllama>true</AutoStartOllama></AppSettings>");
        string hash=ProfileFiles.Revision(cfg);
        bool reviewed,restored;
        Check(!Program.StartupGate(cfg,true,_=>{throw new Exception("Handshake prompted");},out reviewed,out restored)
            && !File.Exists(wf),"update handshake cannot authorize migration");
        Check(!Program.StartupGate(cfg,false,_=>false,out reviewed,out restored) && !File.Exists(wf)
            && ProfileFiles.Revision(cfg)==hash,"decline blocks startup and preserves legacy profile");
        Check(Program.StartupGate(cfg,false,m=>m.Contains("workflows.xml"),out reviewed,out restored)
            && reviewed && !restored && AppSettings.ReadFile(cfg).AutoStartOllama,"migration flags startup suppression without changing preferences");
        var plan=Workflows.ReadFile(wf);
        Check(plan.Active.Members.SequenceEqual(new[]{"ollama","comfy","tailscale"}) &&
            plan.ServiceTabs.Take(4).All(t=>t.Visible) && plan.ServiceTabs.Skip(4).All(t=>!t.Visible) &&
            plan.ServiceTabs.Select(t=>t.Id).SequenceEqual(new[]{"ollama","comfy","tavern","tailscale","talemate","risuai"})
            && ProfileFiles.Revision(cfg)==hash && File.Exists(wf+".bak"),"legacy membership, default layout and workflow backup");
        Check(Program.StartupGate(cfg,false,_=>false,out reviewed,out restored) && !reviewed && !restored &&
            ProfileFiles.Revision(cfg+".bak")==hash,"second launch seeds settings backup without repeated migration");
        File.WriteAllText(cfg,"<broken");
        Check(Program.StartupGate(cfg,false,_=>true,out reviewed,out restored) && reviewed &&
            ProfileFiles.Revision(cfg)==hash && File.ReadAllText(cfg+".damaged")=="<broken","malformed primary recovered and preserved");
        File.Copy(cfg,cfg+".setup");
        try{Program.StartupGate(cfg,false,_=>true,out reviewed,out restored);throw new Exception("Incomplete setup accepted");}
        catch(InvalidDataException ex){Check(ex.Message.Contains("Interrupted setup") && File.Exists(cfg+".setup"),"partial migration blocks startup");}
        File.Copy(wf,wf+".setup");
        Check(Program.StartupGate(cfg,false,_=>true,out reviewed,out restored) && reviewed && !File.Exists(cfg+".setup")
            && !File.Exists(wf+".setup"),"complete staged pair resumes with startup paused");
    }
    static void RecoveryCases(string root){
        string incoming=PathIn(root,"full.accbackup");
        foreach(string component in new[]{"settings.xml","workflows.xml"})
        foreach(bool corrupt in new[]{true,false}){
            string dir=PathIn(root,component+(corrupt?"-corrupt":"-missing"));
            string cfg=Fixture(dir,"Daylight",false),wf=PathIn(dir,"workflows.xml"),file=PathIn(dir,component);
            var original=Workflows.ReadFile(wf);string member=original.Applications.Single().Id;
            if(corrupt)File.WriteAllText(file,"<broken");else File.Delete(file);
            File.Copy(incoming,PathIn(dir,PortableProfile.Pending));
            bool reviewed;bool prompted=false;
            Check(!MainForm.RestoreGate(cfg,false,_=>DialogResult.Yes,out reviewed,_=>{throw new Exception("premature activation");},
                message=>{prompted=message.Contains(component+".bak");return false;}) && prompted && !File.Exists(PathIn(dir,PortableProfile.Previous)),"require recovery review for "+dir.Substring(root.Length+1));
            for(int cycle=0;cycle<2;cycle++){
                Check(MainForm.RestoreGate(cfg,false,_=>DialogResult.Yes,out reviewed,_=>true,_=>true) && reviewed,"activate with automatic startup paused");
                string previous=PathIn(dir,PortableProfile.Previous);
                using(var p=PortableProfile.Read(previous)){
                    Check(p.Plan.Applications.Single().Id==member && original.Active.Members.SequenceEqual(p.Plan.Active.Members) &&
                        p.Plan.Active.Dependencies.Single().Dependent==member && p.Plan.Active.Dependencies.Single().Prerequisite=="comfy" &&
                        p.Settings.SelectedTheme=="Daylight","complete rollback snapshot preserves identity, order, rules and settings");
                }
                File.Copy(previous,PathIn(dir,PortableProfile.Pending));
                Check(MainForm.RestoreGate(cfg,false,_=>DialogResult.Yes,out reviewed,_=>true,_=>true) &&
                    Workflows.ReadFile(wf).Applications.Single().Id==member && !File.Exists(PathIn(dir,"invoked")),"previous profile restored without CLI launch");
                if(cycle==0)File.Copy(incoming,PathIn(dir,PortableProfile.Pending));
            }
        }
        string bad=PathIn(root,"unrecoverable"),badCfg=Fixture(bad,"Daylight",false);
        File.Delete(PathIn(bad,"workflows.xml"));File.WriteAllText(PathIn(bad,"workflows.xml.bak"),"broken");
        File.Copy(incoming,PathIn(bad,PortableProfile.Pending));bool accepted;
        Reject(()=>MainForm.RestoreGate(badCfg,false,_=>DialogResult.Yes,out accepted,_=>true,_=>true),"unrecoverable workflow blocks restore");
        Check(!File.Exists(PathIn(bad,PortableProfile.Previous)) && File.ReadAllText(PathIn(bad,"workflows.xml.bak"))=="broken","unresolved input retained");
        string mixed=PathIn(root,"mixed");string mixCfg=Fixture(mixed,"Daylight",false);
        string mixWf=PathIn(mixed,"workflows.xml");File.Delete(mixCfg);File.WriteAllText(mixWf,"broken");
        File.Copy(incoming,PathIn(mixed,PortableProfile.Pending));
        Check(MainForm.RestoreGate(mixCfg,false,_=>DialogResult.Yes,out accepted,_=>true,
            note=>note.Contains("settings.xml.bak")&&note.Contains("workflows.xml.bak")) && accepted,"both damaged components reviewed together");
        string setup=PathIn(root,"paused-setup");string setupCfg=Fixture(setup,"Daylight",false);
        string setupWf=PathIn(setup,"workflows.xml");
        File.Copy(setupCfg,setupCfg+".setup");File.Copy(setupWf,setupWf+".setup");File.Delete(setupWf);
        File.Copy(incoming,PathIn(setup,PortableProfile.Pending));
        Check(MainForm.RestoreGate(setupCfg,false,_=>DialogResult.Yes,out accepted,_=>true,note=>note.Contains("interrupted setup")) && accepted,"finish interrupted setup before snapshot");
        foreach(int phase in new[]{1,2,3}){
            string transaction=PathIn(root,"commit-"+phase),txnCfg=Fixture(transaction,"Daylight",false),txnWf=PathIn(transaction,"workflows.xml");
            string priorId=Workflows.ReadFile(txnWf).Applications[0].Id;
            File.Copy(incoming,PathIn(transaction,PortableProfile.Pending));
            Reject(()=>PortableProfile.Finish(transaction,false,()=>{throw new IOException();}),"leave durable transaction journal");
            using(var staged=PortableProfile.Read(incoming)){
                ProfileFiles.RestoreDocument(txnWf,staged.Plan,true);
                if(phase>=2)ProfileFiles.RestoreDocument(txnCfg,staged.Settings,false);
                if(phase==3)File.Delete(PathIn(transaction,PortableProfile.Pending));
            }
            Check(MainForm.RestoreGate(txnCfg,false,mode=>{if(phase==3 && mode!=MainForm.RestoreChoice.UndoOnly)throw new Exception("Broken retry offered");return DialogResult.No;},out accepted) && accepted &&
                Workflows.ReadFile(txnWf).Applications[0].Id==priorId && AppSettings.ReadFile(txnCfg).SelectedTheme=="Daylight","rollback after simulated commit boundary "+phase);
        }
        foreach(string point in new[]{"active","workflows","settings","stamped","cleanup"}){
            string tx=PathIn(root,"interrupt-"+point),cfg=Fixture(tx,"Daylight",false);
            File.Copy(incoming,PathIn(tx,PortableProfile.Pending));
            try{PortableProfile.Finish(tx,false,null,null,step=>{if(step==point)throw new OperationCanceledException();});
                throw new Exception("Missed interruption "+point);}
            catch(OperationCanceledException){}
            string backup=ProfileFiles.Revision(PathIn(tx,PortableProfile.Previous));
            bool done=point=="cleanup" || point=="stamped";
            Check(!MainForm.RestoreGate(cfg,false,mode=>{
                Check(mode==(done?MainForm.RestoreChoice.Keep:MainForm.RestoreChoice.Retry),"valid choices "+point);
                return DialogResult.Cancel;
            },out accepted) && !accepted && PortableProfile.NeedsReview(tx),"cancel preserves transaction "+point);
            Check(MainForm.RestoreGate(cfg,false,_=>DialogResult.Yes,out accepted,p=>!done) && accepted &&
                !PortableProfile.NeedsReview(tx) && AppSettings.ReadFile(cfg).AutoConnectTailscale &&
                ProfileFiles.Revision(PathIn(tx,PortableProfile.Previous))==backup,"recover and pause startup "+point);
            Check(MainForm.RestoreGate(cfg,false,_=>{throw new Exception("unexpected repeat");},out accepted) && !accepted,"second restart "+point);
        }
        string absent=PathIn(root,"no-theme");Fixture(absent,Guid.NewGuid().ToString("N"),false);
        Reject(()=>{using(PortableProfile.Current(absent,true)){};},"missing selected artwork package blocks incomplete full snapshot");
        string fresh=Directory.CreateDirectory(PathIn(root,"fresh")).FullName;
        File.Copy(incoming,PathIn(fresh,PortableProfile.Pending));
        Check(MainForm.RestoreGate(PathIn(fresh,"settings.xml"),false,_=>DialogResult.Yes,out accepted,_=>true,_=>true) && accepted,"new profile can initialize and restore with approval");
        string interrupted=PathIn(root,"mid-restore");Fixture(interrupted,"Daylight",false);
        File.Copy(incoming,PathIn(interrupted,PortableProfile.Pending));
        Reject(()=>PortableProfile.Finish(interrupted,false,()=>{throw new IOException();}),"simulate interruption before XML replacement");
        File.WriteAllText(PathIn(interrupted,PortableProfile.Previous),"broken");
        Reject(()=>PortableProfile.Finish(interrupted,false),"damaged rollback snapshot blocks interrupted restore continuation");
        Check(PortableProfile.NeedsReview(interrupted),"interrupted profile stays gated");
    }
    static void Reports(string root){
        var ev=new SupportEvents();Check(!ev.Active && ev.Session().Length==0,"debug starts disabled");
        var clock=Stopwatch.StartNew();for(int i=0;i<100000;i++)ev.Record(Area.Controller,Decision.NoResponse,false);
        long idle=clock.ElapsedTicks;ev.Start();clock.Restart();
        for(int i=0;i<2048;i++)ev.Record(Area.Ollama,Decision.Timeout,false,0,15);
        Console.WriteLine("MEASURE idle 100000 events "+(1000.0*idle/Stopwatch.Frequency).ToString("F2")+" ms; recording 2048 events "+clock.Elapsed.TotalMilliseconds.ToString("F2")+" ms; retained UTF-16 payload "+ev.Session().Sum(x=>x.Length*2)+" bytes.");
        Check(!ev.Active && ev.Session().Length==2048 && ev.Status.Contains("2048"),"bounded session stops at capacity");
        ev.Start();typeof(SupportEvents).GetField("started",BindingFlags.NonPublic|BindingFlags.Instance).SetValue(ev,-901000L);
        Check(!ev.Active && ev.Status.Contains("15 minutes"),"session duration expires");
        ev.Start();ev.Record(Area.Profile,Decision.Restored,true);ev.Stop();Check(ev.Session().Length==1,"stop retains reviewable debug events");
        ev.Clear();Check(ev.Session().Length==0,"delete clears debug content");
        for(int i=0;i<80;i++)ev.Record(Area.Preset,Decision.Skipped,true);Check(ev.Recent().Length==64,"recent decisions bounded");
        using(var form=new MainForm(PathIn(PathIn(root,"origin"),"settings.xml"))){
            form.RecordReview(true,false);
            var log=(SupportEvents)typeof(MainForm).GetField("events",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(form);
            log.Start();foreach(var d in new[]{Decision.Ready,Decision.Timeout,Decision.PortConflict,Decision.InspectionDenied,Decision.Skipped,Decision.ExitObserved,Decision.Failed})log.Record(Area.Controller,d,true);
            var preview=form.SnapshotReport();
            Check(preview.Rows.Any(x=>x.Value.Contains("Recovered"))&&preview.Rows.Any(x=>x.Section=="Debug"),"report includes recovery and session decisions");
            preview.Rows.RemoveAll(x=>x.Value.Contains("InspectionDenied"));string package=PathIn(root,"example.zip");preview.Write(package);
            var text=String.Join("\n",Contents(package));Check(!text.Contains(Secret)&&!text.Contains(root)&&!text.Contains("InspectionDenied"),"all exported views honor preview removal and omit private names, arguments and paths");
            Check(text.Contains("Timeout")&&text.Contains("ExitObserved")&&text.Contains("PortConflict"),"troubleshooting package retains selected typed reasons");
            Reject(()=>preview.Write(PathIn(PathIn(root,"absent"),"x.zip")),"export failure reported without a partial package");
        }
        Check(SupportReport.HardwareName("fake "+Secret,true)=="Unavailable","unrecognized hardware omits arbitrary text");
    }
    [STAThread] static int Main(string[] args){
        if(args.Length>0&&args[0]=="status"){File.WriteAllText(PathIn(AppDomain.CurrentDomain.BaseDirectory,"invoked"),"yes");return 1;}
        try{Backups(args[0],args[1]);MigrationCases(args[0]);RecoveryCases(args[0]);Reports(args[0]);PreviewCases();Console.WriteLine(count+" backup and diagnostics checks passed.");return 0;}catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
    }
}
