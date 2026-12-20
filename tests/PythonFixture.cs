using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
class PythonFixture
{
    static void Main(string[] args){
        string folder=Environment.CurrentDirectory;
        if(args.Length>0&&args[0]=="background.py"){File.WriteAllText(Path.Combine(folder,"background.python"),"1");Thread.Sleep(120000);return;}
        if(args.Length<4||args[0]!="-B"||args[1]!="main.py"||args[2]!="--port")return;
        File.WriteAllText(Path.Combine(folder,"entered"),"1");
        string hold=Path.Combine(folder,"hold-bind"),release=Path.Combine(folder,"release-bind");
        while(File.Exists(hold)&&!File.Exists(release))Thread.Sleep(20);
        int port=Int32.Parse(args[3]);var listener=new TcpListener(IPAddress.Loopback,port);listener.Start();
        File.WriteAllText(Path.Combine(folder,"python.ready"),"1");File.WriteAllText(Path.Combine(folder,port+".bound"),"1");
        while(!File.Exists(Path.Combine(folder,"move"))){try{if(listener.Pending()){using(var client=listener.AcceptTcpClient())client.Close();}}catch{}Thread.Sleep(10);}
        Directory.SetCurrentDirectory(Path.Combine(folder,"other"));File.WriteAllText("python.moved","1");Thread.Sleep(120000);
    }
}
