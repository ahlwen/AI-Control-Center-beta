using System;
using System.Drawing;
using System.Windows.Forms;

namespace AIControlCenter
{
    public partial class MainForm
    {
        readonly ArcaneProgressBar cpuMeter=new ArcaneProgressBar(), ramMeter=new ArcaneProgressBar();
        readonly Label ramLabel=new Label {AutoSize=true};
        readonly ArcanePanel hero=new ArcanePanel();
        readonly ToolTip tips=new ToolTip { BackColor=ArcaneTheme.Panel,ForeColor=ArcaneTheme.Text,OwnerDraw=true };
        internal const string ReleaseTitle="AI Control Center v1.13.3 \u2014 Windows Git Line Ending Compatibility";

        void BuildWorkshopHeader(TableLayoutPanel root)
        {
            hero.Dock=DockStyle.Fill;
            hero.Margin=Padding.Empty;
            root.Controls.Add(hero,0,0);
            hero.SetAppearance(settings.ShowArtwork,settings.ArtworkIntensity);
            var emblem=new PictureBox { Size=new Size(48,48),Location=new Point(18,41),
                SizeMode=PictureBoxSizeMode.Zoom,BackColor=Color.Transparent,
                Image=null };
            using(var largeIcon=new Icon(Branding.ApplicationIcon,64,64))emblem.Image=largeIcon.ToBitmap();
            emblem.Disposed+=delegate {emblem.Image.Dispose();}; hero.Controls.Add(emblem);
            WireEmblem(emblem);
            var title=new Label {Tag="ThemeTitle",Text="AI Control Center",AutoSize=true,Location=new Point(80,37),
                Font=new Font("Segoe UI Semibold",20),ForeColor=ArcaneTheme.Text,BackColor=Color.Transparent};
            var version=new Label {Name="ThemeCaption",Tag="ThemeHeading",Text="PERSONALIZATION",AutoSize=true,
                Location=new Point(83,79),ForeColor=ArcaneTheme.Gold,BackColor=Color.Transparent};
            hero.Controls.Add(title);hero.Controls.Add(version);
            systemMetrics.Location=new Point(22,123);systemMetrics.BackColor=Color.Transparent;hero.Controls.Add(systemMetrics);
            ramLabel.Location=new Point(119,123);ramLabel.BackColor=Color.Transparent;
            cpuMeter.SetBounds(24,149,77,4);ramMeter.SetBounds(121,149,156,4);
            hero.Controls.AddRange(new Control[]{ramLabel,cpuMeter,ramMeter});
            var gpuPanel=new Panel {Dock=DockStyle.Right,Width=248,BackColor=Color.Transparent};
            hero.Controls.Add(gpuPanel);
            gpuLabel.Location=new Point(8,48);gpuLabel.AutoSize=true;gpuLabel.Text="Checking graphics hardware…";
            vramLabel.Location=new Point(8,87);vramLabel.AutoSize=true;vramLabel.Text="VRAM unavailable";
            vramBar.SetBounds(8,113,210,6);
            gpuPanel.Controls.AddRange(new Control[]{gpuLabel,vramLabel,vramBar});
            tips.Draw+=delegate(object sender,DrawToolTipEventArgs e) {
                e.DrawBackground();e.DrawBorder();e.DrawText();
            };
            tips.SetToolTip(vramBar,"Dedicated graphics memory in use");
            Disposed+=delegate {tips.Dispose();};
            RefreshSystem();
        }

        void AddAppearance(TableLayoutPanel grid)
        {
            Section(grid,"Appearance");AddThemeOptions(grid);
            var enabled=new CheckBox {Name="ShowArtwork",Text="Show artwork",AutoSize=true,Checked=settings.ShowArtwork};
            var level=new NumericUpDown {Name="ArtworkIntensity",Minimum=0,Maximum=100,Increment=5,Width=65,
                AccessibleName="Background intensity percent",Value=settings.ArtworkIntensity};
            var reset=new ArcaneButton {Name="RestoreAppearance",Text="Restore defaults",AutoSize=true};reset.SetRole(ButtonRole.Neutral);
            var options=new FlowLayoutPanel {Dock=DockStyle.Fill,WrapContents=false};
            options.Controls.AddRange(new Control[]{enabled,new Label{Text="Intensity (%)",AutoSize=true,Margin=new Padding(18,4,4,0)},level,reset});
            int row=grid.RowCount++;grid.RowStyles.Add(new RowStyle(SizeType.Absolute,46));
            grid.Controls.Add(options,0,row);grid.SetColumnSpan(options,2);
            EventHandler refresh=delegate {
                settings.ShowArtwork=enabled.Checked;settings.ArtworkIntensity=(int)level.Value;
                level.Enabled=enabled.Checked;RefreshWallpaper();hero.SetAppearance(settings.ShowArtwork,settings.ArtworkIntensity);
            };
            enabled.CheckedChanged+=refresh;level.ValueChanged+=refresh;level.Enabled=enabled.Checked;
            reset.Click+=delegate {ActivateTheme(VisualTheme.Builtins[0],true);enabled.Checked=true;level.Value=ArcaneTheme.DefaultIntensity;};
        }
    }
}
