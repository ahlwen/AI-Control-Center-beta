using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace AIControlCenter
{
    public enum UpdatePreference { Manual, Notify, Download, InstallOnExit }
    public partial class AppSettings { public UpdatePreference UpdateMode=UpdatePreference.Manual; }

    public partial class MainForm
    {
        readonly CancellationTokenSource updateCancel=new CancellationTokenSource();
        readonly UpdateInstall updater=new UpdateInstall(AppDomain.CurrentDomain.BaseDirectory);
        readonly Label appUpdateStatus=new Label{AutoSize=true,MaximumSize=new Size(650,0)};
        readonly TextBox releaseNotes=new ArcaneTextBox{Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,Dock=DockStyle.Fill};
        readonly ProgressBar downloadProgress=new ArcaneProgressBar{Width=130,Height=18};
        Button checkUpdate,getUpdate,applyUpdate;
        PublicRelease offered;
        bool updating,staged,installRequested;
        internal bool UpdateRestart;
        internal Action ConfirmStartup;
        internal void FinishUpdateProbe(){allowClose=true;BeginInvoke(new Action(Close));}
        void AddUpdates(TableLayoutPanel grid){
            int row=grid.RowCount++;
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var block=new TableLayoutPanel{ColumnCount=1,AutoSize=true,Dock=DockStyle.Top,Padding=new Padding(0,8,0,10)};
            grid.Controls.Add(block,0,row);grid.SetColumnSpan(block,2);
            block.Controls.Add(ArcaneTheme.Heading("AI Control Center Updates"));
            var mode=new ArcaneComboBox{Width=300,DropDownStyle=ComboBoxStyle.DropDownList,AccessibleName="Update preference"};
            mode.Items.AddRange(new object[]{"Manual checks only","Automatically check and notify","Download and ask before installing","Download and install on exit"});
            mode.SelectedIndex=(int)settings.UpdateMode;block.Controls.Add(mode);
            mode.SelectedIndexChanged+=delegate{
                var previous=settings.UpdateMode;var next=(UpdatePreference)mode.SelectedIndex;
                if(next==previous)return;
                if(next==UpdatePreference.InstallOnExit && MessageBox.Show(this,"Install verified application updates when you exit? Managed services will keep running.",Text,MessageBoxButtons.YesNo)!=DialogResult.Yes){mode.SelectedIndex=(int)previous;return;}
                settings.UpdateMode=next;
                try{var saved=LoadSettings();saved.UpdateMode=next;WriteSettings(saved);}catch(Exception ex){settings.UpdateMode=previous;mode.SelectedIndex=(int)previous;MessageBox.Show(this,ex.Message,Text);}
            };
            var actions=new FlowLayoutPanel{AutoSize=true,Dock=DockStyle.Fill};
            checkUpdate=MakeButton("Check for updates",ButtonRole.Primary,150);getUpdate=MakeButton("Download",ButtonRole.Secondary,100);applyUpdate=MakeButton("Install and restart",ButtonRole.Secondary,150);
            actions.Controls.AddRange(new Control[]{checkUpdate,getUpdate,applyUpdate,downloadProgress});downloadProgress.Margin=new Padding(4,10,0,0);block.Controls.Add(actions);
            block.Controls.Add(appUpdateStatus);releaseNotes.Height=68;releaseNotes.AccessibleName="Available release notes";block.Controls.Add(releaseNotes);
            checkUpdate.Click+=async delegate{await UpdateAction(false,false);};
            getUpdate.Click+=async delegate{await UpdateAction(true,false);};
            applyUpdate.Click+=delegate{if(staged && !updating && !busy && MessageBox.Show(this,"Install the verified update and restart AI Control Center?",Text,MessageBoxButtons.YesNo)==DialogResult.Yes){
                installRequested=true;explicitExit=true;Close();}};
            appUpdateStatus.Text="Installed v"+ReleaseFeed.Installed.ToString(3);UpdateButtons();
#if RELIABILITY_DEV
            appUpdateStatus.Text="Application updates are disabled in the isolated development build.";
            checkUpdate.Enabled=false;
#endif
            var daily=new System.Windows.Forms.Timer{Interval=24*60*60*1000};
            daily.Tick+=async delegate{if(!staged && settings.UpdateMode!=UpdatePreference.Manual)await UpdateAction(false,true);};
            Shown+=delegate{daily.Start();};
            Disposed+=delegate{daily.Dispose();updateCancel.Cancel();};
        }
        void UpdateButtons(){
            checkUpdate.Enabled=!updating;getUpdate.Enabled=!updating && offered!=null && !staged;applyUpdate.Enabled=!updating && staged;
        }
#if RELIABILITY_DEV
        static readonly bool DevelopmentBuild=true;
#endif
        async Task UpdateAction(bool download,bool automatic){
#if RELIABILITY_DEV
            if(DevelopmentBuild)return;
#endif
            if(updating || exitRequested || IsDisposed)return;
            updating=true;UpdateButtons();
            try{
                if(!download){
                    offered=null;staged=false;releaseNotes.Clear();downloadProgress.Value=0;
                    appUpdateStatus.Text="Installed v"+ReleaseFeed.Installed.ToString(3)+" · Checking GitHub…";
                    offered=await ReleaseFeed.Latest(ReleaseFeed.Installed,updateCancel.Token);
                    if(IsDisposed)return;
                    if(offered==null){appUpdateStatus.Text="Installed v"+ReleaseFeed.Installed.ToString(3)+" · No newer stable release.";return;}
                    releaseNotes.Text=offered.body??"";
                    appUpdateStatus.Text="Installed v"+ReleaseFeed.Installed.ToString(3)+" · Available "+offered.tag_name;
                    if(automatic && settings.UpdateMode!=UpdatePreference.Manual)tray.ShowBalloonTip(4000,"AI Control Center",offered.tag_name+" is available. See Updates for details.",ToolTipIcon.Info);
                    download=automatic && (settings.UpdateMode==UpdatePreference.Download || settings.UpdateMode==UpdatePreference.InstallOnExit);
                }
                if(!download || offered==null)return;
                updater.Prepare();updater.Space();
                if(File.Exists(updater.Journal))throw new IOException("An incomplete update requires recovery.");
                string temp=Path.Combine(updater.Stage,Guid.NewGuid().ToString("N")+".tmp");
                string binary=Path.Combine(updater.Stage,Guid.NewGuid().ToString("N")+".exe");
                try{
                    var progress=new Progress<int>(p=>{if(!IsDisposed){downloadProgress.Value=p;downloadProgress.Invalidate();}});
                    await ReleaseFeed.Download(offered,temp,((IProgress<int>)progress).Report,updateCancel.Token);
                    await Task.Run(()=>updater.Unpack(temp,offered,binary));updateCancel.Token.ThrowIfCancellationRequested();
                    if(File.Exists(updater.Package))File.Replace(temp,updater.Package,null);else File.Move(temp,updater.Package);
                    staged=true;appUpdateStatus.Text="Installed v"+ReleaseFeed.Installed.ToString(3)+" · "+offered.tag_name+" verified and ready.";
                    if(automatic && settings.UpdateMode==UpdatePreference.Download)tray.ShowBalloonTip(6000,"Update ready","Open Updates and choose Install and restart to approve installation.",ToolTipIcon.Info);
                }finally{if(File.Exists(temp))File.Delete(temp);if(File.Exists(binary))File.Delete(binary);}
            }catch(Exception ex){if(!IsDisposed)appUpdateStatus.Text="Installed v"+ReleaseFeed.Installed.ToString(3)+" · "+(ex is OperationCanceledException?"Check or download timed out. Try again.":ex.GetBaseException().Message);}
            finally{updating=false;if(!IsDisposed)UpdateButtons();}
        }
        internal static bool InstallAtExit(UpdatePreference mode,bool ready){return ready && mode==UpdatePreference.InstallOnExit;}
        bool TryUpdateExit(){
            if(!installRequested && !InstallAtExit(settings.UpdateMode,staged))return false;
            try{
                updater.Prepare();updater.Begin(Environment.GetCommandLineArgs().Length>1 && Array.IndexOf(Environment.GetCommandLineArgs(),"--preview")>=0,false,!installRequested);
                allowClose=true;refreshTimer.Stop();tray.Visible=false;BeginInvoke(new Action(Close));
            }catch(Exception ex){MessageBox.Show(this,ex.Message,"Update could not start");staged=false;UpdateButtons();}
            installRequested=false;return true;
        }
    }
}
