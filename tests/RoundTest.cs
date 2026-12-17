using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Reflection;
namespace Echo {
class RoundTest {
    static void Expect(bool ok,string reason){if(!ok)throw new Exception(reason);}
    static int Main(string[] args){
        try{Verify(args.Length==0?"":args[0]);Console.WriteLine("PASS");return 0;}catch(Exception x){Console.WriteLine(x);return 2;}
    }
    static Frame Shape(bool portrait,bool eventRow,bool different){
        var f=new Frame();
        Action<int,int,byte,byte,byte> px=(x,y,b,g,r)=>{int p=f.P(x,y);f.Top[p]=b;f.Top[p+1]=g;f.Top[p+2]=r;};
        for(int y=27;y<=39;y++)for(int x=0;x<4;x++){
            px((different?551:544)+x,y,233,233,233);
            px(729+x,y,233,233,233);
        }
        if(portrait)for(int x=780;x<806;x+=3)for(int y=20;y<44;y++)px(x,y,115,150,111);
        if(eventRow)for(int y=67;y<=84;y++){
            for(int x=960;x<1090;x++)px(x,y,149,180,27);
            for(int x=1120;x<1141;x++)px(x,y,244,244,244);
            for(int x=1189;x<1254;x++)px(x,y,31,40,190);
        }
        return f;
    }
    static void Verify(string headphone){
        var live=Shape(true,false,false);
        var clear=Shape(false,true,true);
        var plain=Shape(false,false,false);
        var sent=new List<int>();var s=new Sense();
        s.Emit=(id,t)=>sent.Add(id);
        for(int k=0;k<10;k++)s.Scan(plain,k*.12);
        Expect(sent.Count==0,"empty scoreboard triggered");
        s.Scan(live,2);s.Scan(live,2.12);s.Scan(plain,2.24);s.Scan(plain,2.36);s.Scan(plain,2.48);
        Expect(sent.Count==0,"transition without proof triggered");
        s.Scan(live,3);s.Scan(live,3.12);s.Scan(clear,3.24);s.Scan(live,3.36);
        Expect(sent.Count==0,"single hidden portrait");
        s.Scan(live,4);s.Scan(live,4.12);s.MutedFeed=true;s.Scan(clear,4.24);s.Scan(clear,4.36);s.MutedFeed=false;
        Expect(sent.Count==0,"window switch triggered");
        s.Scan(live,5);s.Scan(live,5.12);s.Scan(clear,5.24);s.Scan(clear,5.36);
        Expect(sent.SequenceEqual(new[]{7}),"team elimination not detected");
        var none=new List<int>();s.Step(none,7,6);s.Step(none,7,6.12);
        s.Step(none,0,15.1);s.Step(none,7,15.2);s.Step(none,7,15.32);
        Expect(sent.Count==1,"duplicate result");
        s.WordEvent(6,16);s.Step(none,0,16.1);s.Step(none,7,16.2);s.Step(none,7,16.32);
        Expect(sent.Count==2 && sent[1]==6,"late banner in buy");
        s.WordEvent(9,22);Expect(sent.Last()==9,"match end lost");
        s.Reset();s.Step(none,7,40);s.Step(none,7,40.12);Expect(sent.Last()==7,"banner fallback lost");
        Console.WriteLine("Last opponent, teammate, empty/hidden HUD, focus switch, late and duplicate banner, match priority, fallback OK");

        int faded=0;var clock=new BuyClock();clock.Fade=()=>faded++;
        clock.Phase(7,10);clock.Phase(4,10.15);
        Expect(clock.Tick(6,30.9,2)==0 && faded==0,"too early");
        Expect(clock.Tick(-1,31,2)==0 && faded==1,"no fallback fade");
        clock.Tick(10,32,2);Expect(faded==1,"duplicate fallback");
        clock.Phase(7,60);clock.Phase(6,66);clock.Tick(45,66,2);clock.Tick(44,67,2);
        clock.Tick(30,81,2);Expect(faded==1,"visible long buy cut too soon");
        clock.Tick(16,95,2);clock.Tick(15,96,2);Expect(faded==2,"long buy missed");
        clock.Phase(8,120);clock.Phase(10,122);clock.Tick(7,148,2);Expect(faded==2,"match cue faded incorrectly");
        Console.WriteLine("Blind 21s fallback, normal buy priority, match supersession OK");

        var d=new Deck{Level=1};var song=new Clip("test",Enumerable.Repeat(.25f,120000).ToArray());
        var pcm=new float[24000];d.Play(song,1,0);d.Read(pcm,0,1024);d.Play(song,1,0);d.Read(pcm,0,pcm.Length);
        Expect(pcm.All(x=>Math.Abs(.25-x)<.00001),"crossfade overshoot or dip");
        d.Clear(false);d.Read(pcm,0,pcm.Length);
        Expect(pcm.All(x=>x>=0 && x<=.25 && !float.IsNaN(x)) && pcm.Last()==0,"bad samples on soft stop");
        Console.WriteLine("120ms switch, constant-source peak and finite soft stop samples OK");
        using(var a=new Sound{Settings=new Settings{CountMode=0,Master=0,SendLevel=0},IsDry=true,Info=v=>{},Change=n=>{}}){
            foreach(int n in new[]{0,1,4,7,8,9})a.Settings.Tracks[n].Reset();
            a.Mix.LocalId=headphone;a.Mix.EnsureLocal();
            a.PrimeDemo();var timer=Stopwatch.StartNew();
            while(a.Loaded<3 && timer.ElapsedMilliseconds<3000)Thread.Sleep(10);
            Expect(a.Loaded>=3,"test preload");
            a.Cue(1,false);Expect(a.Active==1,"song not started");
            timer.Restart();a.Cue(7,false);timer.Stop();
            Expect(a.Active==7 && !a.Busy,"round did not take priority");
            Console.WriteLine("Warm cue dispatch (local silent sample) "+timer.Elapsed.TotalMilliseconds.ToString("0.0")+" ms");
            a.Cue(4,false);a.Cue(6,false);Expect(a.Active==7 && !a.Busy,"late kill or buy interruption");
            a.End(true);
            const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
            var task=new TaskCompletionSource<Clip>();
            typeof(Sound).GetField("waiting",flags).SetValue(a,task.Task);
            typeof(Sound).GetField("waitingId",flags).SetValue(a,7);
            a.Cue(6,false);task.SetResult(song);a.Tick();
            Expect(!a.Running,"unready result escaped into buy");
            a.Settings.Tracks[6].Enabled=true;a.Settings.Tracks[6].Reset();
            a.Cue(1,false);a.Cue(7,false);a.Cue(6,false);
            Expect(a.Active==7 && !a.Busy,"warmup interrupted despite switch");
            a.End(true);
            task=new TaskCompletionSource<Clip>();
            typeof(Sound).GetField("waiting",flags).SetValue(a,task.Task);
            typeof(Sound).GetField("waitingId",flags).SetValue(a,7);
            var time=(Stopwatch)typeof(Sound).GetField("time",flags).GetValue(a);
            typeof(Sound).GetField("timeout",flags).SetValue(a,time.Elapsed.TotalSeconds-.04);
            a.Tick();Expect(a.Active==7 && !a.Busy,"slow clip fallback");
            task.SetResult(song);a.Tick();Expect(a.Current!=song.Name,"late stream overwrite");
            Console.WriteLine("Silent priority, slow loading, cancellation at buy, no late music and local backup OK");
        }
    }
}
}
