using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using AIControlCenter;

internal static class CyclesChecks
{
    const BindingFlags Hidden=BindingFlags.NonPublic|BindingFlags.Instance;
    static void Check(bool ok,string name){
        if(!ok)throw new Exception(name);
        Console.WriteLine("PASS "+name);
    }
    static char[] Board(ArcaneCyclesGame g){
        return (char[])typeof(ArcaneCyclesGame).GetField("board",Hidden).GetValue(g);
    }
    static void Rules(){
        var clicks=new EmblemSequence();
        for(int i=0;i<4;i++)Check(!clicks.Click(i*500),"no early activation "+(i+1));
        Check(clicks.Click(3000) && !clicks.Click(3001),"inclusive deadline and reset");
        clicks.Click(3002);clicks.Click(3003);clicks.Click(3004);
        Check(!clicks.Click(6002),"expired sequence");
        var g=new ArcaneCyclesGame(3,0);
        g.Start();int start=g.Player;
        g.Turn(Heading.Left);g.Resolve(Heading.Left);
        Check(g.Player==start+1 && g[start]=='+',"no reversal, permanent trail");
        g.Turn(Heading.Up);g.Turn(Heading.Left);g.Resolve(Heading.Left);
        Check(g.Facing==Heading.Up && g.Player==start+1-50,"one queued turn per tick");
        g.Turn(Heading.Left);g.Resolve(Heading.Left);g.Turn(Heading.Down);g.Resolve(Heading.Left);
        Check(g.State==CycleState.Defeat,"own trail collision");
        g.Start();g.Turn(Heading.Up);
        for(int i=0;i<12;i++)g.Resolve(Heading.Left);
        Check(g.State==CycleState.Defeat,"arena edge");
        g.Start();Board(g)[g.Player+1]='*';g.Resolve(Heading.Left);
        Check(g.State==CycleState.Defeat,"opponent trail collision");
        g.Start();
        for(int i=0;i<15;i++)g.Resolve(Heading.Left);
        g.Resolve(Heading.Up);
        Check(g.State==CycleState.Draw,"same destination head-on draw");
        g.Start();
        for(int i=0;i<15;i++)g.Resolve(Heading.Left);
        g.Turn(Heading.Down);g.Resolve(Heading.Up);
        g.Turn(Heading.Right);g.Resolve(Heading.Left);
        Check(g.State==CycleState.Draw,"both cross occupied trails");
        int initial=g.Interval;
        for(int i=1;i<=15;i++){
            g.Start();Board(g)[g.Rival-1]='+';g.Resolve(Heading.Left);
            if(g.State!=CycleState.Victory || g.Streak!=i || g.Level!=Math.Min(11,i+1))throw new Exception("progression");
        }
        Check(g.Level==11 && g.Interval<initial && g.Best==15,"wins and capped shared speed");
        g.Start();Board(g)[g.Player+1]='*';Board(g)[g.Rival-1]='+';g.Resolve(Heading.Left);
        Check(g.State==CycleState.Draw && g.Streak==15 && g.Level==11,"simultaneous crashes preserve streak");
        g.Start();Board(g)[g.Player+1]='*';g.Resolve(Heading.Left);
        Check(g.Streak==0 && g.Best==15 && g.Interval==initial,"loss resets difficulty only");
        g.Start();Board(g)[g.Rival-1]='+';Board(g)[g.Rival-50]='*';
        Check(g.Choose()==Heading.Down,"avoid immediate hazards and reversal");
        g.Start();
        int normal=g.Interval,fast=(normal*10+5)/11;
        Check(g.Delay(51,Heading.Right)==fast && g.Delay(51,Heading.Down)==fast,"horizontal and vertical arena walls");
        Board(g)[g.Player+1-50]='+';
        g.Step();
        Check(g.NextMove==fast && fast<normal,"riding own trail accelerates");
        int rival=g.Rival;
        g.Step();
        Check(g.Rival==rival && g.NextMove==normal-fast && g.Delay(g.Player,g.Facing)==normal,"solo boosted step and return to normal");
        g.Turn(Heading.Up);int player=g.Player;
        g.Step();
        Check(g.Player==player && g.Rival!=rival,"rival moves independently");
        g.Step();
        Check(g.Player==player-50,"queued turn survives rival-only step");
        var pair=new ArcaneCyclesGame(10,0);pair.Start();
        Board(pair)[pair.Player+1+50]='*';
        Board(pair)[pair.Player+1-50]='+';
        Board(pair)[pair.Rival-1-50]='+';
        Board(pair)[pair.Rival-1+50]='*';
        pair.Step();
        Check(pair.NextMove==fast && pair.Delay(pair.Player,pair.Facing)==fast &&
            pair.Delay(pair.Rival,pair.Opposing)==fast,"both trail types, same bonus without stacking");
        Board(pair)[pair.Player-50]='.';
        Check(pair.Delay(pair.Player,pair.Facing)==fast,"opponent trail alone boosts");
        Board(pair)[pair.Player+1]='*';
        pair.Resolve(Heading.Left,true,false);
        Check(pair.State==CycleState.Defeat,"boost cannot pass through a trail");
        var watch=Stopwatch.StartNew();
        for(int seed=0;seed<40;seed++){
            var a=new ArcaneCyclesGame(seed,0);var b=new ArcaneCyclesGame(seed,0);
            a.Start();b.Start();
            int playerWait=a.Interval,rivalWait=a.Interval;
            for(int tick=0;tick<45 && a.State==CycleState.Playing;tick++){
                int p=a.Player,r=a.Rival;var old=a.Opposing;
                bool playerDue=a.NextMove==playerWait,rivalDue=a.NextMove==rivalWait;
                int elapsed=a.NextMove;
                a.Step();b.Step();
                playerWait=playerDue?a.Delay(a.Player,a.Facing):playerWait-elapsed;
                rivalWait=rivalDue?a.Delay(a.Rival,a.Opposing):rivalWait-elapsed;
                if(a.Player!=b.Player || a.Rival!=b.Rival || a.State!=b.State || ((int)old^(int)a.Opposing)==2)
                    throw new Exception("seed or reversal");
                if(a.State==CycleState.Playing && (a.Player!=p+(playerDue?1:0) || (rivalDue?(Math.Abs(a.Rival-r)!=1 && Math.Abs(a.Rival-r)!=50):a.Rival!=r)))
                    throw new Exception("unequal step");
            }
        }
        Check(watch.ElapsedMilliseconds<10000,"seeded AI, equal speed and bounded decisions");
    }
    static void Click(Control c){
        var args=new MouseEventArgs(MouseButtons.Left,1,10,10,0);
        foreach(string method in new[]{"OnMouseDown","OnMouseUp"})
            typeof(Control).GetMethod(method,Hidden).Invoke(c,new object[]{args});
    }
    static void Key(Form f,Keys key){
        typeof(ArcaneCyclesForm).GetMethod("ProcessCmdKey",Hidden).Invoke(f,new object[]{new Message(),key});
    }
    [STAThread] static void Main(string[] args){
        Rules();
        string dir=args[0],score=Path.Combine(dir,"best.txt");
        Check(ArcaneCyclesScore.Read(score)==0,"missing record");
        File.WriteAllText(score,"-bad");
        Check(ArcaneCyclesScore.Read(score)==0,"corrupt record");
        ArcaneCyclesScore.Save(score,8);ArcaneCyclesScore.Save(score,2);
        ArcaneCyclesScore.Save(Path.Combine(score,"impossible"),9);
        Check(ArcaneCyclesScore.Read(score)==8,"best retained and unwritable path tolerated");
        Application.EnableVisualStyles();
        using(var window=new ArcaneCyclesForm(score)){
            window.Show();Application.DoEvents();
            Check(window.Game.Best==8 && window.Game.Streak==0,"persisted record in fresh session");
            window.Size=window.MinimumSize;window.Refresh();
            Key(window,Keys.Space);Key(window,Keys.W);
            Check(window.Game.State==CycleState.Playing,"space starts game");
            Key(window,Keys.Escape);
            Check(window.IsDisposed && window.Game.State==CycleState.Closed,"escape disposes running window");
        }
        var cfg=new AppSettings{ManageOllama=false,ManageTavern=false,ManageComfy=false,ManageVpn=false};
        string path=Path.Combine(dir,"settings.xml");
        ProfileFiles.Setup(path,Path.Combine(dir,"workflows.xml"),cfg,Workflows.Default(cfg));
        using(var form=new MainForm(path)){
            form.UpdateRestart=true;form.Show();
            var timer=(Timer)typeof(MainForm).GetField("refreshTimer",Hidden).GetValue(form);
            var wait=Stopwatch.StartNew();
            while(!timer.Enabled && wait.ElapsedMilliseconds<10000){Application.DoEvents();System.Threading.Thread.Sleep(10);}
            Check(timer.Enabled,"launcher starts with disposable profile");
            var hero=(Control)typeof(MainForm).GetField("hero",Hidden).GetValue(form);
            var emblem=hero.Controls.OfType<PictureBox>().Single();
            var title=hero.Controls.OfType<Label>().Single(l=>l.Text=="AI Control Center");
            for(int i=0;i<5;i++){Click(title);Click(hero);}
            for(int i=0;i<4;i++)Click(emblem);
            Check(!form.OwnedForms.OfType<ArcaneCyclesForm>().Any(),"title and banner excluded");
            Click(emblem);
            var first=form.OwnedForms.OfType<ArcaneCyclesForm>().Single();
            Check(first.Owner==form && !first.Modal && form.Enabled && first.Visible,"owned nonmodal activation");
            for(int i=0;i<5;i++)Click(emblem);
            Check(form.OwnedForms.OfType<ArcaneCyclesForm>().Single()==first,"single window");
            Key(first,Keys.Escape);
            for(int i=0;i<5;i++)Click(emblem);
            var second=form.OwnedForms.OfType<ArcaneCyclesForm>().Single();
            Check(first.IsDisposed && second!=first && second.Game.State==CycleState.Ready,"clean reopen");
            typeof(MainForm).GetField("allowClose",Hidden).SetValue(form,true);
            form.Close();Application.DoEvents();
            Check(second.IsDisposed && second.Game.State==CycleState.Closed,"owner shutdown disposes game");
        }
    }
}
