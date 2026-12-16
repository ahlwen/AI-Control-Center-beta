using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

class Fixture
{
    static void Main(string[] args)
    {
        if(args[0]=="maintenance"){
            if(args[1]=="output"){
                for(int i=0;i<256;i++){Console.Out.Write(new string('a',1024));Console.Error.Write(new string('b',1024));}
                return;
            }
            if(args[1]=="failure"){Console.Error.Write("fixture failure");Environment.ExitCode=17;return;}
            using(var current=System.Diagnostics.Process.GetCurrentProcess())
                File.WriteAllText(args[1]+".pid",current.Id.ToString());
            Thread.Sleep(30000);
            return;
        }
        string key=args[0]=="serve"?"ollama":"comfy";
        int port=key=="ollama"?new Uri("http://"+Environment.GetEnvironmentVariable("OLLAMA_HOST")).Port:int.Parse(args[2]);
        string folder=Environment.GetEnvironmentVariable("ACC_TEST_DIR");
        File.AppendAllText(Path.Combine(folder,key+".count"),"1\n");
        TcpListener listener=new TcpListener(IPAddress.Loopback,port);
        if(File.Exists(Path.Combine(folder,"delay-bind"))) Thread.Sleep(1500);
        listener.Start();
        File.WriteAllText(Path.Combine(folder,port+".pid"),System.Diagnostics.Process.GetCurrentProcess().Id.ToString());
        if(key=="ollama")
        {
            var watcher=new Thread(delegate() {
                while(!File.Exists(Path.Combine(folder,"release"))) Thread.Sleep(5);
                Environment.Exit(0);
            });
            watcher.IsBackground=true; watcher.Start();
        }
        for(;;)
        {
            using(var client=listener.AcceptTcpClient())
            using(var stream=client.GetStream())
            {
                try
                {
                    var reader=new StreamReader(stream);
                    string line=reader.ReadLine();
                    while(!String.IsNullOrEmpty(reader.ReadLine())) {}
                    bool correct=line!=null && line.Contains(key=="ollama"?"/api/tags":"/system_stats");
                    byte[] reply=Encoding.ASCII.GetBytes("HTTP/1.1 "+(correct?"200 OK":"404 Not Found")+"\r\nConnection: close\r\nContent-Length: 2\r\n\r\n{}");
                    stream.Write(reply,0,reply.Length);
                    if(File.Exists(Path.Combine(folder,key+".exit"))) { Thread.Sleep(20); return; }
                }
                catch(IOException) {}
            }
        }
    }
}
