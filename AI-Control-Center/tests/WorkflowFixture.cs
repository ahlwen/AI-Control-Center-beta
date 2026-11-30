using System;
using System.IO;
using System.Windows.Forms;
class WorkflowFixture
{
    [STAThread] static void Main(string[] args)
    {
        if(args.Length!=1)return;
        File.AppendAllText("workflow.count",args[0]+Environment.NewLine);
        using(var form=new Form{Text="AI Control Center test fixture",ShowInTaskbar=true})
        using(var timeout=new Timer{Interval=15000}){
            timeout.Tick+=delegate{form.Close();};timeout.Start();Application.Run(form);
        }
    }
}
