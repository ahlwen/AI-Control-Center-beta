using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace AIControlCenter
{
    public partial class MainForm
    {
        Process risuOwned;
        Label risuStatus;
        TextBox risuLog;
        TabPage AddRisuTab(){
            var page=new TabPage("RisuAI"){Name="risuai",BackColor=Color.FromArgb(25,29,36),ForeColor=ArcaneTheme.Text};
            var content=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,Padding=new Padding(18)};
            risuStatus=new Label{Text="Stopped",AutoSize=true,Font=new Font("Segoe UI Semibold",13),Margin=new Padding(0,0,0,14)};
            var actions=new FlowLayoutPanel{AutoSize=true};var start=MakeButton("Start",ButtonRole.Success,82);var stop=MakeButton("Stop",ButtonRole.Danger,82);
            start.Click+=async delegate{await Run(StartRisu);};stop.Click+=async delegate{await Run(StopRisu);};
            actions.Controls.Add(start);actions.Controls.Add(stop);content.Controls.Add(risuStatus);content.Controls.Add(actions);
            content.Controls.Add(new Label{Text="RisuAI is managed as a desktop application. Configure its executable in Settings.",AutoSize=true,Margin=new Padding(0,14,0,0)});
            risuLog=new TextBox{Name="RisuDiagnostics",Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,Width=720,Height=180,BackColor=Color.FromArgb(14,17,22),ForeColor=Color.Gainsboro,Font=new Font("Consolas",9)};content.Controls.Add(risuLog);
            page.Controls.Add(content);return page;
        }
        void RisuLog(string message){if(risuLog==null)return;if(risuLog.InvokeRequired){risuLog.BeginInvoke((Action)(()=>RisuLog(message)));return;}risuLog.AppendText(DateTime.Now.ToString("HH:mm:ss")+" "+message+Environment.NewLine);}
        bool RisuConfigured {get{return Safety.PlainLocal(settings.RisuAIExecutable) && File.Exists(settings.RisuAIExecutable) && Path.GetFileName(settings.RisuAIExecutable).Equals("RisuAI.exe",StringComparison.OrdinalIgnoreCase);}}
        internal bool CanStartRisu{get{return settings.ManageRisuAI && RisuConfigured && (risuOwned==null || risuOwned.HasExited);}}
        internal void RefreshRisuState(){
            if(risuStatus==null)return;
            if(risuOwned!=null){if(risuOwned.HasExited){RisuLog("Managed RisuAI exited with code "+risuOwned.ExitCode+".");risuOwned.Dispose();risuOwned=null;risuStatus.Text="Stopped";}else risuStatus.Text="Running (managed)";return;}
            if(!RisuConfigured){risuStatus.Text="Not installed";return;}
            foreach(Process candidate in Process.GetProcessesByName("RisuAI"))using(candidate)try{if(String.Equals(Path.GetFullPath(candidate.MainModule.FileName),Path.GetFullPath(settings.RisuAIExecutable),StringComparison.OrdinalIgnoreCase)){risuStatus.Text="Running (external)";return;}}catch{}
            risuStatus.Text="Stopped";
        }
        internal async Task StartRisu(){
            if(!settings.ManageRisuAI){risuStatus.Text="Management is off";RisuLog("Start blocked: enable RisuAI management in setup.");return;}
            if(!RisuConfigured){risuStatus.Text="Not installed or executable path missing";RisuLog("Start blocked: select an existing RisuAI.exe.");return;}
            if(risuOwned!=null && !risuOwned.HasExited){risuStatus.Text="Running (managed)";RisuLog("Duplicate start ignored; managed instance is running.");return;}
            foreach(Process candidate in Process.GetProcessesByName("RisuAI"))using(candidate){try{if(String.Equals(Path.GetFullPath(candidate.MainModule.FileName),Path.GetFullPath(settings.RisuAIExecutable),StringComparison.OrdinalIgnoreCase)){risuStatus.Text="Running (external)";RisuLog("Matching external RisuAI instance detected; not launching another.");return;}}catch{}}
            var process=new Process{StartInfo=new ProcessStartInfo(settings.RisuAIExecutable){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(settings.RisuAIExecutable)}};
            if(!process.Start())throw new IOException("Windows could not start RisuAI.");risuOwned=process;risuStatus.Text="Running (managed)";RisuLog("Started managed RisuAI process PID "+process.Id+".");await Task.CompletedTask;
        }
        internal async Task<bool> StopRisu(){
            if(risuOwned==null){risuStatus.Text=RisuConfigured?"Stopped":"Not installed";return true;}
            if(risuOwned.HasExited){RisuLog("Managed RisuAI had already exited with code "+risuOwned.ExitCode+".");risuOwned.Dispose();risuOwned=null;risuStatus.Text=RisuConfigured?"Stopped":"Not installed";return true;}
            try{if(risuOwned.CloseMainWindow()){var watch=Stopwatch.StartNew();while(!risuOwned.HasExited&&watch.ElapsedMilliseconds<settings.ShutdownTimeoutSeconds*750L)await Task.Delay(150);}
                if(!risuOwned.HasExited){RisuLog("Graceful close timed out; terminating the controller-owned process tree.");int[] children;try{children=Identity.Descendants(risuOwned.Id);}catch(Exception ex){RisuLog("Could not enumerate descendants ("+ex.GetType().Name+"); falling back to the owned RisuAI process.");children=new int[0];}foreach(int id in children.Reverse())try{using(Process child=Process.GetProcessById(id)){if(child.CloseMainWindow()){var wait=Stopwatch.StartNew();while(!child.HasExited&&wait.ElapsedMilliseconds<2000)await Task.Delay(100);}if(!child.HasExited)child.Kill();}}catch(ArgumentException){}if(!risuOwned.HasExited)risuOwned.Kill();while(!risuOwned.HasExited)await Task.Delay(100);}risuOwned.Dispose();risuOwned=null;risuStatus.Text="Stopped";RisuLog("RisuAI stopped.");return true;
            }catch(Exception ex){risuStatus.Text="Stop failed: "+ex.Message;RisuLog("Stop failed: "+ex.Message);return false;}
        }
    }
}
