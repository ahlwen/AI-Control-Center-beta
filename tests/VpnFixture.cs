using System;
using System.IO;
using System.Linq;
class VpnFixture
{
    static int Main(string[] args)
    {
        string dir=Environment.GetEnvironmentVariable("ACC_TEST_DIR");
        string state=Path.Combine(dir,"vpn.state");
        string mode=File.Exists(state)?File.ReadAllText(state):"Stopped";
        string cmd=String.Join(" ",args);
        if(cmd=="status --json --peers=false")
        {
            if(mode=="DelayedStopped"){System.Threading.Thread.Sleep(600);mode="Stopped";}
            if(mode=="Slow"){System.Threading.Thread.Sleep(4500);mode="Stopped";}
            if(mode=="FailDown" || mode=="NoVerify")mode="Running";
            if(mode=="Settle"){File.WriteAllText(state,"Stopped");mode="NoState";}
            if(mode=="FinishStarting"){File.WriteAllText(state,"Running");mode="Starting";}
            if(mode=="Denied"){Console.Error.WriteLine("Access is denied.");return 1;}
            Console.WriteLine("{\"BackendState\":\""+mode+"\",\"TailscaleIPs\":[\"2001:db8::11\",\"192.0.2.11\"]}");
            return mode=="Running"?0:1;
        }
        if(cmd!="up" && cmd!="down") return 2;
        File.AppendAllText(Path.Combine(dir,"vpn.commands"),cmd+"\n");
        if(cmd=="down" && mode=="FailDown")return 2;
        File.WriteAllText(state,cmd=="up"?"Running":mode=="NoVerify"?"Denied":"Stopped");
        return 0;
    }
}
