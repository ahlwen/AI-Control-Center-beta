using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace AIControlCenter
{
    internal enum ButtonRole { Primary, Secondary, Success, Danger, Neutral }

    internal static class ArcaneTheme
    {
        internal static VisualTheme Current=VisualTheme.Builtins[0];
            internal static Color Background {get{return Current.ColorOf("Background");}}
        internal static Color Panel {get{return Current.ColorOf("Panel");}}
        internal static Color Input {get{return Current.ColorOf("Input");}}
        internal static Color Border {get{return Current.ColorOf("Border");}}
        internal static Color Gold {get{return Current.ColorOf("Accent");}}
        internal static Color Cyan {get{return Current.ColorOf("Meter");}}
        internal static Color Selection {get{return Current.ColorOf("Selection");}}
        internal static Color Text {get{return Current.ColorOf("Text");}}
        internal static Color Muted {get{return Current.ColorOf("Muted");}}
        internal static Color Inactive {get{return Current.ColorOf("Disabled");}}
        internal static bool Light {get{return VisualTheme.Luminance(Panel)>.45;}}
        internal static Color Success{get{return Light?Color.FromArgb(31,107,73):Color.FromArgb(67,185,148);}}
        internal static Color Warning{get{return Light?Color.FromArgb(126,77,5):Color.FromArgb(226,178,81);}}
        internal static Color Error{get{return Light?Color.Firebrick:Color.LightCoral;}}
        internal const int DefaultIntensity = 35;
        internal static Color Mix(Color a, Color b, float amount)
        {
            return Color.FromArgb((int)(a.R+(b.R-a.R)*amount), (int)(a.G+(b.G-a.G)*amount),
                                  (int)(a.B+(b.B-a.B)*amount));
        }
        internal static Color Status(string state)
        {
            switch (state) {
                case "Ready": case "Connected": case "Online": case "Running": return Cyan;
                case "Disconnected": case "Not Configured": case "Offline": return Inactive;
                case "Port Conflict": case "Error": return Error;
                default: return Warning;
            }
        }
        internal static Label Heading(string text)
        {
            return new Label { Text=text, Tag="ThemeHeading", AutoSize=true, ForeColor=Gold, Font=new Font("Segoe UI Semibold",11) };
        }
        internal static ContextMenuStrip CreateMenu()
        {
            return new ContextMenuStrip {
                Font = SystemFonts.MenuFont, ForeColor = Text, BackColor = Panel,
                Renderer = new ArcaneMenuRenderer(), ShowImageMargin = false
            };
        }
        internal static void Apply(Control control)
        {
            if (control is Form) { control.BackColor=Background; control.ForeColor=Text; }
            else if(control is ArcaneButton){var button=(ArcaneButton)control;button.SetRole(button.Role);}
            else if(control is GroupBox){control.ForeColor=Text;control.BackColor=Panel;}
            else if(control is ArcanePanel){control.BackColor=Background;}
            else if(control is Panel && !(control is TabPage) && control.BackColor!=Color.Transparent){control.BackColor=control.Parent is Form?Background:Panel;}
            else if (control is TabPage) { ((TabPage)control).UseVisualStyleBackColor=false; control.BackColor=Panel; control.ForeColor=Text; }
            else if (control is TextBoxBase || control is ComboBox || control is NumericUpDown || control is ListBox)
            { control.BackColor=Input; control.ForeColor=Text; }
            else if (control is CheckBox || control is RadioButton)
            { var b=(ButtonBase)control; b.FlatStyle=FlatStyle.Flat; b.ForeColor=Text; b.BackColor=Panel; }
            else if(control is ArcaneStatusIndicator){control.ForeColor=Status(control.Text);}
            else if (control is Label)
            { control.ForeColor=Equals(control.Tag,"ThemeHeading")?Gold:Equals(control.Tag,"ThemeTitle")?Text:Muted; }
            foreach(Control child in control.Controls) Apply(child);
        }
    }

    internal sealed class ArcaneButton : Button
    {
        internal ButtonRole Role;
        internal void SetRole(ButtonRole role)
        {
            Role=role;Color accent;
            switch(role) {
                case ButtonRole.Primary: accent=ArcaneTheme.Gold; break;
                case ButtonRole.Secondary: accent=ArcaneTheme.Selection; break;
                case ButtonRole.Success: accent=ArcaneTheme.Success; break;
                case ButtonRole.Danger: accent=ArcaneTheme.Error; break;
                default: accent=ArcaneTheme.Muted; break;
            }
            FlatStyle=FlatStyle.Flat; UseVisualStyleBackColor=false;
            BackColor=role==ButtonRole.Primary ? accent : (role==ButtonRole.Neutral || role==ButtonRole.Secondary?ArcaneTheme.Current.ColorOf("Button"):ArcaneTheme.Mix(ArcaneTheme.Panel,accent,.16f));
            ForeColor=role==ButtonRole.Primary ? (VisualTheme.Contrast(Color.Black,accent)>VisualTheme.Contrast(Color.White,accent)?Color.Black:Color.White) : ArcaneTheme.Text;
            FlatAppearance.BorderColor=ArcaneTheme.Mix(ArcaneTheme.Panel,accent,.55f);
            FlatAppearance.MouseOverBackColor=role==ButtonRole.Primary?ArcaneTheme.Mix(accent,ForeColor,.12f):ArcaneTheme.Current.ColorOf("Hover");
            FlatAppearance.MouseDownBackColor=ArcaneTheme.Mix(BackColor,Color.Black,.18f);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (!Enabled) {
                e.Graphics.Clear(ArcaneTheme.Panel);
                ControlPaint.DrawBorder(e.Graphics,ClientRectangle,ArcaneTheme.Border,ButtonBorderStyle.Solid);
                TextRenderer.DrawText(e.Graphics,Text,Font,ClientRectangle,ArcaneTheme.Inactive,
                    TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
            }
        }
    }

    internal sealed class ArcaneToggle : CheckBox
    {
        // A native checked glyph remains visible alongside the service name.
        internal ArcaneToggle() { FlatStyle=FlatStyle.Flat; AutoSize=true; Padding=new Padding(7,3,7,3); }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            ControlPaint.DrawBorder(e.Graphics,ClientRectangle,Checked?ArcaneTheme.Selection:ArcaneTheme.Border,ButtonBorderStyle.Solid);
        }
    }
    internal sealed class ArcaneStatusIndicator : Label { }
    internal class ArcaneTextBox : TextBox { internal ArcaneTextBox(){BorderStyle=BorderStyle.FixedSingle;} }
    internal sealed class ArcaneLogView : ArcaneTextBox
    {
        internal ArcaneLogView(){Multiline=true;ReadOnly=true;ScrollBars=ScrollBars.Vertical;Font=new Font("Consolas",9);}
    }
    internal sealed class ArcaneComboBox : ComboBox
    {
        internal ArcaneComboBox(){FlatStyle=FlatStyle.Flat;DrawMode=DrawMode.OwnerDrawFixed;}
        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            bool selected=(e.State & DrawItemState.Selected)!=0;
            Color background=selected?ArcaneTheme.Mix(ArcaneTheme.Panel,ArcaneTheme.Selection,.38f):ArcaneTheme.Input;
            using(var brush=new SolidBrush(background))e.Graphics.FillRectangle(brush,e.Bounds);
            string value=e.Index>=0?GetItemText(Items[e.Index]):Text;
            TextRenderer.DrawText(e.Graphics,value,e.Font,e.Bounds,Enabled?ArcaneTheme.Text:ArcaneTheme.Muted,
                TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
            e.DrawFocusRectangle();
        }
    }
    internal sealed class ArcaneTabControl : TabControl
    {
        internal ArcaneTabControl()
        {
            SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
            SizeMode=TabSizeMode.Fixed; ItemSize=new Size(118,36);
        }
        protected override void OnSelectedIndexChanged(EventArgs e){base.OnSelectedIndexChanged(e);Invalidate();}
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(ArcaneTheme.Background);
            for(int i=0;i<TabCount;i++) {
                Rectangle r=GetTabRect(i); bool active=i==SelectedIndex;
                using(var b=new SolidBrush(active?ArcaneTheme.Panel:ArcaneTheme.Background))e.Graphics.FillRectangle(b,r);
                if(active)using(var b=new SolidBrush(ArcaneTheme.Gold))e.Graphics.FillRectangle(b,r.X,r.Bottom-3,r.Width,3);
                TextRenderer.DrawText(e.Graphics,TabPages[i].Text,Font,r,active?ArcaneTheme.Text:ArcaneTheme.Muted,
                    TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine);
                if(active && Focused && ShowFocusCues)ControlPaint.DrawFocusRectangle(e.Graphics,Rectangle.Inflate(r,-4,-4));
            }
        }
    }

    internal sealed class ArcaneProgressBar : ProgressBar
    {
        internal ArcaneProgressBar() { SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer,true); }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(ArcaneTheme.Input);
            int width=Width*(Value-Minimum)/Math.Max(1,Maximum-Minimum);
            using(var brush=new SolidBrush(ArcaneTheme.Cyan))e.Graphics.FillRectangle(brush,0,0,width,Height);
        }
    }

    internal sealed class ArcanePanel : Panel
    {
        Bitmap source;
        internal void Reload(VisualTheme selected){
            if(source!=null)source.Dispose();source=ThemePainting.ImageFor(selected,true);ClearCache();Invalidate(true);
        }
        Bitmap cache;
        int intensity=-1;
        internal ArcanePanel(){DoubleBuffered=true;ResizeRedraw=true;BackColor=ArcaneTheme.Background;}
        internal void SetAppearance(bool enabled,int percent)
        {
            int level=enabled?Math.Min(100,Math.Max(0,percent)):0;
            if(level==intensity)return;
            intensity=level;ClearCache();Invalidate(true);
        }
        void ClearCache(){if(cache!=null){cache.Dispose();cache=null;}}
        protected override void OnSizeChanged(EventArgs e){ClearCache();base.OnSizeChanged(e);}
        protected override void Dispose(bool disposing){if(disposing){ClearCache();if(source!=null)source.Dispose();}base.Dispose(disposing);}
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            if(intensity<=0 || Width<1 || Height<1){e.Graphics.Clear(ArcaneTheme.Background);return;}
            if(cache==null) {
                cache=new Bitmap(Width,Height);
                using(var g=Graphics.FromImage(cache)){
                    ThemePainting.Draw(g,ClientRectangle,source,ArcaneTheme.Current,intensity);
                }
            }
            e.Graphics.DrawImageUnscaled(cache,0,0);
        }
    }
    internal sealed class ArcaneMenuRenderer : ToolStripProfessionalRenderer
    {
        internal ArcaneMenuRenderer() : base(new ArcaneMenuPalette()) {}
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected || !e.Item.Enabled) { base.OnRenderMenuItemBackground(e); return; }
            var bounds = new Rectangle(0, 0, e.Item.Width - 1, e.Item.Height - 1);
            using (var fill = new SolidBrush(ArcaneTheme.Mix(ArcaneTheme.Panel, ArcaneTheme.Selection, .28f)))
                e.Graphics.FillRectangle(fill, bounds);
            using (var border = new Pen(ArcaneTheme.Selection))
                e.Graphics.DrawRectangle(border, bounds);
        }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? ArcaneTheme.Text : ArcaneTheme.Muted;
            base.OnRenderItemText(e);
        }
    }

    internal sealed class ArcaneMenuPalette : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground {get{return ArcaneTheme.Panel;}}
        public override Color MenuBorder {get{return ArcaneTheme.Border;}}
        public override Color MenuItemSelected {get{return ArcaneTheme.Mix(ArcaneTheme.Panel,ArcaneTheme.Selection,.28f);}}
        public override Color MenuItemBorder {get{return ArcaneTheme.Selection;}}
        public override Color ImageMarginGradientBegin {get{return ArcaneTheme.Panel;}}
        public override Color ImageMarginGradientMiddle {get{return ArcaneTheme.Panel;}}
        public override Color ImageMarginGradientEnd {get{return ArcaneTheme.Panel;}}
    }
}
