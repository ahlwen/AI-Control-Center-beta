using System;
using System.IO;
using System.Threading;
class TrayFixture
{
    static void Main()
    {
        string folder=Environment.GetEnvironmentVariable("ACC_TEST_DIR");
        File.AppendAllText(Path.Combine(folder,"tray.starts"),"started\n");
        DateTime deadline=DateTime.UtcNow.AddMinutes(2);
        while(!File.Exists(Path.Combine(folder,"tray.exit")) && DateTime.UtcNow<deadline)Thread.Sleep(100);
    }
}
