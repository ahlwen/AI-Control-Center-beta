using System;

namespace AIControlCenter
{
    internal enum CycleState { Ready, Playing, Victory, Defeat, Draw, Closed }
    internal enum Heading { Right, Down, Left, Up }

    internal sealed class ArcaneCyclesGame
    {
        // A sentinel border keeps neighbor checks identical for both riders.
        internal const int Width=48, Height=24, Stride=Width+2;
        static readonly int[] Delta={1,Stride,-1,-Stride};
        readonly char[] board=new char[Stride*(Height+2)];
        readonly int[] queue=new int[Width*Height], visited=new int[Stride*(Height+2)];
        readonly Random random;
        int generation;
        Heading? pending;
        int playerWait,rivalWait;
        internal int NextMove {get{return Math.Min(playerWait,rivalWait);}}
        // Only side contact counts. Neither a head nor the trail behind a rider is a wall.
        bool Wall(int cell){
            return cell!=Player && cell!=Rival && board[cell]!='.';
        }
        internal int Delay(int cell,Heading heading){
            int side=Delta[((int)heading+1)%4];
            return Wall(cell-side) || Wall(cell+side) ? (Interval*10+5)/11 : Interval;
        }
        internal int Player {get;private set;}
        internal int Rival {get;private set;}
        internal Heading Facing {get;private set;}
        internal Heading Opposing {get;private set;}
        internal CycleState State {get;private set;}
        internal int Streak {get;private set;}
        internal int Best {get;private set;}
        internal int Level {get{return 1+Math.Min(Streak,10);}}
        internal int Interval {get{return 155-7*(Level-1);}}
        internal char this[int cell] {get{return board[cell];}}

        internal ArcaneCyclesGame(int seed,int best){
            random=new Random(seed);Best=best;
            ResetBoard();
        }
        void ResetBoard(){
            for(int i=0;i<board.Length;i++){
                int x=i%Stride,y=i/Stride;
                board[i]=x==0 || y==0 || x>Width || y>Height ? '#' : '.';
            }
            Player=12*Stride+9;Rival=13*Stride+40;
            board[Player]='+';board[Rival]='*';
            Facing=Heading.Right;Opposing=Heading.Left;pending=null;
            playerWait=rivalWait=Interval;
        }
        internal void Start(){
            if(State==CycleState.Closed || State==CycleState.Playing)return;
            ResetBoard();State=CycleState.Playing;
        }
        internal void Close(){State=CycleState.Closed;}
        static bool Reverse(Heading a,Heading b){return ((int)a^(int)b)==2;}
        internal void Turn(Heading next){
            if(State==CycleState.Playing && !pending.HasValue && next!=Facing && !Reverse(next,Facing))
                pending=next;
        }
        internal void Step(){
            if(State!=CycleState.Playing)return;
            int elapsed=NextMove;
            playerWait-=elapsed;rivalWait-=elapsed;
            Resolve(rivalWait==0?Choose():Opposing,playerWait==0,rivalWait==0);
            if(playerWait==0)playerWait=Delay(Player,Facing);
            if(rivalWait==0)rivalWait=Delay(Rival,Opposing);
        }
        // Equal deadlines resolve simultaneously. A rider between steps still occupies its cell.
        internal void Resolve(Heading direction,bool movePlayer=true,bool moveRival=true){
            if(State!=CycleState.Playing)return;
            if(movePlayer){Facing=pending??Facing;pending=null;}
            if(moveRival && !Reverse(Opposing,direction))Opposing=direction;
            int p=Player+Delta[(int)Facing],r=Rival+Delta[(int)Opposing];
            bool headOn=movePlayer && moveRival && p==r;
            bool lost=movePlayer && (board[p]!='.' || headOn),won=moveRival && (board[r]!='.' || headOn);
            if(movePlayer && !lost){Player=p;board[p]='+';}
            if(moveRival && !won){Rival=r;board[r]='*';}
            if(!lost && !won)return;
            if(lost && won){State=CycleState.Draw;return;}
            if(lost){State=CycleState.Defeat;Streak=0;return;}
            State=CycleState.Victory;Streak++;Best=Math.Max(Best,Streak);
        }
        int Space(int start){
            if(generation==Int32.MaxValue){Array.Clear(visited,0,visited.Length);generation=0;}
            generation++;
            int tail=1;queue[0]=start;visited[start]=generation;
            for(int head=0;head<tail;head++){
                foreach(int offset in Delta){
                    int next=queue[head]+offset;
                    if(board[next]!='.' || visited[next]==generation)continue;
                    visited[next]=generation;queue[tail++]=next;
                }
            }
            return tail;
        }
        internal Heading Choose(){
            Heading choice=Opposing;
            int best=Int32.MinValue;
            bool pursue=random.Next(5)==0;
            for(int i=0;i<4;i++){
                if(Reverse((Heading)i,Opposing))continue;
                int cell=Rival+Delta[i];
                if(board[cell]!='.')continue;
                int exits=0;
                foreach(int d in Delta)if(board[cell+d]=='.')exits++;
                int distance=Math.Abs(cell%Stride-Player%Stride)+Math.Abs(cell/Stride-Player/Stride);
                int score=Space(cell)*8+exits*5+random.Next(12);
                if((Heading)i==Opposing)score+=12;
                if(pursue)score-=distance*10;
                if(distance==1)score-=20000;
                if(exits==0)score-=40000;
                if(score>best){best=score;choice=(Heading)i;}
            }
            return choice;
        }
    }
}
