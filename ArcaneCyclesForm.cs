using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace AIControlCenter
{
    internal sealed class EmblemSequence
    {
        int count;
        long first;
        internal void Reset(){count=0;}
        internal bool Click(long milliseconds){
            if(count==0 || milliseconds-first>3000){count=0;first=milliseconds;}
            if(++count<5)return false;
            Reset();return true;
        }
    }

    public partial class MainForm
    {
        void WireEmblem(PictureBox emblem){
            var sequence=new EmblemSequence();
            var clock=Stopwatch.StartNew();
            bool pressed=false;
            ArcaneCyclesForm game=null;
            // Only shut down after the owner actually closes, never on a cancelled exit.
            FormClosed+=delegate{if(game!=null)game.Dispose();};
            Disposed+=delegate{if(game!=null)game.Dispose();};
            emblem.MouseLeave+=delegate{pressed=false;sequence.Reset();};
            emblem.MouseDown+=delegate(object sender,MouseEventArgs e){
                pressed=e.Button==MouseButtons.Left && emblem.ClientRectangle.Contains(e.Location);
                if(!pressed)sequence.Reset();
            };
            emblem.MouseUp+=delegate(object sender,MouseEventArgs e){
                bool valid=pressed && e.Button==MouseButtons.Left && emblem.ClientRectangle.Contains(e.Location);
                pressed=false;
                if(!valid || WindowClosed || exitRequested || allowClose || !sequence.Click(clock.ElapsedMilliseconds))return;
                if(game!=null && !game.IsDisposed){
                    if(game.WindowState==FormWindowState.Minimized)game.WindowState=FormWindowState.Normal;
                    game.Activate();return;
                }
                game=new ArcaneCyclesForm(ArcaneCyclesScore.Location);
                game.Disposed+=delegate{game=null;};
                game.Show(this);
            };
        }
    }

    internal sealed class ArcaneCyclesForm : Form
    {
        readonly Timer timer=new Timer{Interval=15};
        readonly Stopwatch clock=new Stopwatch();
        readonly string path;
        internal readonly ArcaneCyclesGame Game;
        long deadline;
        readonly SolidBrush violet=new SolidBrush(Color.FromArgb(191,134,255));
        readonly SolidBrush gold=new SolidBrush(Color.FromArgb(255,200,95));
        readonly SolidBrush border=new SolidBrush(Color.FromArgb(106,91,147));
        readonly SolidBrush dot=new SolidBrush(Color.FromArgb(57,48,80));
        readonly SolidBrush panel=new SolidBrush(Color.FromArgb(28,22,47));
        readonly StringFormat center=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center,FormatFlags=StringFormatFlags.NoWrap};
        Font glyph,caption;
        int unit;
        string hud;
        internal ArcaneCyclesForm(string scorePath){
            path=scorePath;
            Game=new ArcaneCyclesGame(Environment.TickCount,ArcaneCyclesScore.Read(path));
            Text="Arcane Cycles";StartPosition=FormStartPosition.CenterParent;
            DoubleBuffered=true;ResizeRedraw=true;BackColor=Color.FromArgb(13,10,25);
            MinimumSize=new Size(660,466);ClientSize=new Size(900,576);
            timer.Tick+=Advance;UpdateHud();
        }
        void UpdateHud(){
            hud=String.Format("STREAK {0:00}    BEST {1:00}    LEVEL {2:00}",Game.Streak,Game.Best,Game.Level);
        }
        protected override bool ProcessCmdKey(ref Message msg,Keys keyData){
            switch(keyData){
                case Keys.Escape:Close();return true;
                case Keys.Space:
                    if(Game.State!=CycleState.Playing && (msg.LParam.ToInt64() & (1L<<30))==0){
                        Game.Start();clock.Restart();deadline=Game.NextMove;timer.Start();Invalidate();
                    }
                    return true;
                case Keys.W:case Keys.Up:Game.Turn(Heading.Up);return true;
                case Keys.A:case Keys.Left:Game.Turn(Heading.Left);return true;
                case Keys.S:case Keys.Down:Game.Turn(Heading.Down);return true;
                case Keys.D:case Keys.Right:Game.Turn(Heading.Right);return true;
                default:return base.ProcessCmdKey(ref msg,keyData);
            }
        }
        void Advance(object sender,EventArgs e){
            long now=clock.ElapsedMilliseconds;
            if(now<deadline || Game.State!=CycleState.Playing)return;
            // Discard long stalls (e.g. system sleep) rather than playing a whole match on resume.
            if(now-deadline>Game.Interval*3)deadline=now;
            while(now>=deadline && Game.State==CycleState.Playing){
                int previous=Game.Best;
                Game.Step();
                deadline+=Game.NextMove;
                if(Game.State!=CycleState.Playing){
                    timer.Stop();clock.Stop();UpdateHud();
                    if(Game.Best>previous)ArcaneCyclesScore.Save(path,Game.Best);
                }
            }
            Invalidate();
        }
        protected override void OnPaint(PaintEventArgs e){
            base.OnPaint(e);
            int size=Math.Max(1,Math.Min(ClientSize.Width/52,ClientSize.Height/32));
            if(size!=unit){
                if(glyph!=null){glyph.Dispose();caption.Dispose();}
                unit=size;
                glyph=new Font(FontFamily.GenericMonospace,size,FontStyle.Bold,GraphicsUnit.Pixel);
                caption=new Font(FontFamily.GenericMonospace,size*1.15f,FontStyle.Bold,GraphicsUnit.Pixel);
            }
            var g=e.Graphics;
            int left=(ClientSize.Width-50*size)/2,top=(ClientSize.Height-26*size)/2;
            g.TranslateTransform(left,top);
            g.ScaleTransform(size,size);
            g.FillRectangle(panel,0,-2.6f,50,2);
            g.ResetTransform();
            Action<string,Brush,float,float,float> label=(text,ink,x,y,width)=>
                g.DrawString(text,caption,ink,new RectangleF(left+x*size,top+y*size,width*size,2*size),center);
            label("ARCANE // CYCLES",violet,0,-2.6f,15);
            label(hud,Brushes.White,16,-2.6f,34);
            label("@ YOU",violet,0,26.5f,7);
            label("WASD / ARROWS    SPACE PLAY    ESC EXIT",Brushes.Gainsboro,7,26.5f,36);
            label("O CPU",gold,43,26.5f,7);
            for(int y=0;y<26;y++)for(int x=0;x<50;x++){
                int cell=y*ArcaneCyclesGame.Stride+x;
                int px=left+x*size,py=top+y*size;
                char mark=Game[cell];
                if(mark=='.'){g.FillRectangle(dot,px+size/2,py+size/2,Math.Max(1,size/10),Math.Max(1,size/10));continue;}
                Brush ink=mark=='#'?border:mark=='+'?violet:gold;
                string symbol=mark=='#'?"#":mark=='+'?"+":"*";
                if(cell==Game.Player || cell==Game.Rival){
                    g.FillRectangle(ink,px,py,size,size);ink=Brushes.Black;symbol=cell==Game.Player?"@":"O";
                }
                g.DrawString(symbol,glyph,ink,new PointF(px+size*.5f,py+size*.5f),center);
            }
            if(Game.State==CycleState.Playing)return;
            bool ready=Game.State==CycleState.Ready;
            g.FillRectangle(border,left+9*size,top+9*size,32*size,8*size);
            g.FillRectangle(panel,left+9*size+1,top+9*size+1,32*size-2,8*size-2);
            label(ready?"[ READY ]":Game.State==CycleState.Victory?"[ VICTORY ]":
                Game.State==CycleState.Defeat?"[ DEFEAT ]":"[ DRAW ]",gold,9,9.8f,32);
            label(ready?"Avoid walls and both trails":"STREAK  "+Game.Streak+"    BEST  "+Game.Best,Brushes.White,9,12,32);
            label(ready?"SPACE  >  START":"SPACE  >  NEXT ROUND",violet,9,14.2f,32);
        }
        protected override void Dispose(bool disposing){
            if(disposing && Game!=null && Game.State!=CycleState.Closed){
                Game.Close();timer.Stop();timer.Tick-=Advance;timer.Dispose();clock.Stop();
                if(glyph!=null){glyph.Dispose();caption.Dispose();}
                violet.Dispose();gold.Dispose();border.Dispose();dot.Dispose();panel.Dispose();center.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
