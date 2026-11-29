using System;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using System.Xml;
using AIControlCenter;

partial class Integration
{
    static async Task SecurityChecks()
    {
        foreach(string input in new[]{@"relative\python.exe",@"Q:relative",@"\\example.invalid\share\file.exe","x.exe:stream"})
            Check(!Safety.LocalPath(input),"non-local or ambiguous path rejected");
        var cfg=(AppSettings)Field("settings");
        var copy=cfg.Copy();
        copy.ComfyPort=0;
        Check(copy.Problem("comfy")!=null,"invalid saved port rejected before probing or launching");
        copy.ComfyPort=cfg.ComfyPort;
        copy.PythonPath=Path.Combine(dir,"different.exe");
        File.WriteAllText(copy.PythonPath,"inert text fixture");
        Check(copy.Problem("comfy")!=null,"unrelated interpreter filename rejected without execution");
        foreach(string url in new[]{"file:///","https://user:password@example.invalid","http://local/test","https://local/?port=1"})
        {
            bool refused=false;
            try{Frontend.Address(url,8000);}catch(ArgumentException){refused=true;}
            Check(refused,"invalid frontend scheme, credentials, path or query rejected");
        }
        copy.TavernStartup=@"..\outside.cmd";
        Check(copy.ProgramPath("tavern")=="","relative startup path stays inside selected installation");
        string bad=Path.Combine(dir,"invalid-settings.xml");
        File.WriteAllText(bad,"<AppSettings>");
        bool rejected=false;
        try{using(var formCheck=new MainForm(bad)){}}
        catch(InvalidDataException){rejected=true;}
        Check(rejected && File.ReadAllText(bad)=="<AppSettings>","malformed settings refused and preserved");
        File.WriteAllText(bad,"<!DOCTYPE AppSettings><AppSettings/>");
        rejected=false;
        try{using(var reader=Safety.SettingsReader(bad))while(reader.Read()){}}
        catch(XmlException){rejected=true;}
        Check(rejected,"DTD rejected without resolving external data");
        File.WriteAllText(bad,"<a>"+new string(' ',270000)+"</a>");
        rejected=false;
        try{using(var reader=Safety.SettingsReader(bad))while(reader.Read()){}}
        catch(XmlException){rejected=true;}
        Check(rejected,"oversize settings rejected");
        string repo=Directory.CreateDirectory(Path.Combine(dir,"restricted git")).FullName;
        var updates=new Updates(delegate{});
        await updates.Command("git","init",repo);
        await updates.Command("git","config audit.fixture true",repo);
        rejected=false;
        try{await updates.CheckRepository(repo);}catch(InvalidOperationException){rejected=true;}
        Check(rejected,"unexpected repository option refused before update transport");
        var method=typeof(MainForm).GetMethod("BatchArguments",BindingFlags.NonPublic|BindingFlags.Static);
        rejected=false;
        try{method.Invoke(null,new object[]{new System.Diagnostics.ProcessStartInfo(),"Start.bat","--label A&B"});}
        catch(TargetInvocationException ex){rejected=ex.InnerException is ArgumentException;}
        Check(rejected,"batch argument with shell metacharacter refused before process creation");
        Check(Path.IsPathRooted(Safety.Tool("git.exe")) && !Safety.Tool("git.exe").StartsWith(dir,StringComparison.OrdinalIgnoreCase),"maintenance helper resolved outside fixture directory");
    }
}
