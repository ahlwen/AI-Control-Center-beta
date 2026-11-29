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
            if(mode=="Denied"){Console.Error.WriteLine("Access is denied.");return 1;}
            Console.WriteLine("{\"BackendState\":\""+mode+"\",\"TailscaleIPs\":[\"fd7a:115c::11\",\"100.64.10.11\"]}");
            return mode=="Running"?0:1;
        }
        if(cmd!="up" && cmd!="down") return 2;
        File.AppendAllText(Path.Combine(dir,"vpn.commands"),cmd+"\n");
        File.WriteAllText(state,cmd=="up"?"Running":"Stopped");
        return 0;
    }
}
