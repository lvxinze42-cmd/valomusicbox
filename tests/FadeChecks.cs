using System;
using System.IO;
using System.Linq;
using System.Threading;
namespace Echo {
class FadeChecks{
    static void Expect(bool ok,string message){if(!ok)throw new Exception(message);}
    static int Main(){
        try{Verify();return 0;}catch(Exception e){Console.WriteLine(e.Message);return 2;}
    }
    static void Verify(){
        var timer=new BuyClock();int current=-1,fades=0,counts=0;
        timer.Fade=()=>{Expect(current==15,"wrong second "+current);fades++;};
        for(int mode=0;mode<3;mode++){
            timer.Phase(9,mode*1000);
            int before=fades;counts=0;
            for(int round=0;round<4;round++){
                int start=new[]{45,30,25,17}[round];
                double time=mode*1000+round*140+3;
                timer.Phase(6,time);
                for(int sample=0;sample<(start-1)*8;sample++){
                    current=start-sample/8;
                    int count=timer.Tick(current,time+sample/8.0,mode);
                    if(count>0){Expect(count==10,"countdown timing");counts++;}
                }
                timer.Phase(0,time+start+1);
                for(int n=23;n>0;n--){current=n;timer.Tick(n,time+start+30-n,mode);}
            }
            Expect(fades-before==4,"expected one fade per round");
            Expect(counts==(mode==0?0:mode==1?1:4),"wrong number of countdowns");
            Console.WriteLine("4 x buy fades at 0:15, countdown setting "+mode+" = "+counts+" countdowns OK");
        }
        timer=new BuyClock();fades=0;timer.Fade=()=>fades++;
        timer.Phase(6,2);
        timer.Tick(18,2,0);timer.Tick(17,3,0);timer.Tick(16,4,0);
        timer.Tick(-1,5.3,0);Expect(fades==1,"covered timer");
        timer.Phase(6,70);timer.Tick(34,70,1);timer.Tick(15,70.1,1);timer.Tick(33,71,1);
        Expect(fades==1,"bad sample");timer.Phase(5,73);timer.Tick(15,89,1);Expect(fades==1,"stale buy in combat");
        timer.Phase(6,150);timer.Tick(13,150,1);timer.Tick(13,150.12,1);timer.Tick(13,150.24,1);Expect(fades==2,"late buy");
        timer.Phase(6,250);timer.Tick(-1,264.95,0);Expect(fades==2,"early no-clock fallback");timer.Tick(-1,265.1,0);Expect(fades==3,"missing clock");
        Console.WriteLine("Occlusion, bad digit, combat, late buy and missing timer fallback OK");
        using(var s=new Sound{Settings=new Settings(),IsDry=true,Info=Console.WriteLine,Change=id=>{}}){
            var team=s.Mix.Team;var local=s.Mix.Local;team.VoiceAllowed=true;
            s.Settings.Master=1;s.Settings.SendLevel=1;
            local.Level=1;team.Level=1;
            var clip=new Clip("silent deck test",Enumerable.Repeat(.2f,240000).ToArray());
            local.Play(clip,1,0);team.Play(clip,1,0);
            s.FadeForBuy();var a=new float[9600];var b=new float[9600];float speech=.9f*1024/32768;
            for(int j=0;j<9;j++){
                var mic=new byte[9600];for(int n=1;n<9600;n+=2)mic[n]=4;
                team.Mic.AddSamples(mic,0,mic.Length);
                local.Read(a,0,a.Length);team.Read(b,0,b.Length);
                for(int i=0;i<a.Length;i+=2){
                    float expected=.2f*Math.Max(0,1-(j*9600+i+1)/57600f);
                    Expect(Math.Abs(a[i]-expected)<.00002 && Math.Abs(b[i]-expected-speech)<.00002,"unexpected music fade or interrupted speech");
                }
            }
            Expect(team.VoiceAllowed,"voice flag changed");team.VoiceAllowed=false;
            team.Play(clip,1,.65);s.FadeForBuy();
            for(int i=0;i<12;i++){team.Read(b,0,b.Length);Expect(b.All(v=>v==0),"delayed music replay");}
            Console.WriteLine("600ms headphone and cable fade; synthetic mic preserved; no delayed restart OK");
            s.Settings.Master=s.Settings.SendLevel=0;s.Settings.Tracks[7].Reset();s.Cue(7,false);s.FadeForBuy();
            Thread.Sleep(70);s.Tick();
            Expect(!s.Running,"pending clip replay");
            s.Cue(6,false);Expect(!s.Running,"buy music rearmed too soon");
            Console.WriteLine("Pending load and repeat buy blocked OK");
        }
    }
}
}
