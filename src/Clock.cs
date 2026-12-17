using System;
namespace Echo{
// Numeric classifier. Counts of light pixels in 3x3 cells, normalised to the reference viewport.
static class ClockDigits {
    static readonly byte[,] profile=new byte[,]{
        {1,6,6,1,5,2,2,5,6,0,1,6,6,0,1,6,6,0,1,6,3,7,7,3},
        {0,3,3,0,3,6,4,0,0,3,4,0,0,3,4,0,0,3,4,0,0,3,4,0},
        {1,6,6,1,4,2,2,5,0,0,4,4,0,1,7,0,1,7,1,0,5,7,6,4},
        {1,6,6,1,4,1,3,5,0,1,5,3,0,1,6,3,2,0,1,6,3,7,7,3},
        {0,1,4,0,0,4,3,0,0,7,1,1,4,4,6,3,7,6,8,7,0,0,6,3},
        {2,6,6,4,3,3,0,0,3,7,6,1,2,2,1,6,1,1,0,6,2,7,7,3},
        {0,1,4,0,0,5,2,0,1,8,3,0,5,5,5,5,6,0,1,6,3,7,7,3},
        {4,6,6,4,5,1,3,4,0,0,7,1,0,1,6,0,0,4,2,0,0,7,0,0},
        {1,6,6,1,5,2,2,5,4,5,5,4,4,6,5,3,6,0,0,6,3,7,7,3},
        {1,6,6,1,6,1,1,6,6,1,1,6,1,6,8,2,0,1,7,0,0,5,2,0}
    };
    static int Count(Frame f,int x,int y,int w,int h){
        int count=0;
        for(int yy=y;yy<y+h;yy++){
            int p=f.P(x,yy);
            for(int i=0;i<w;i++,p+=4)
                if(f.Top[p]>175 && f.Top[p+1]>175 && f.Top[p+2]>175)count++;
        }
        return count;
    }
    static int Digit(Frame f,int left,int top,int[] hist){
        int best=999,id=-1,alt=999;
        for(int dx=-1;dx<=1;dx++)for(int dy=-1;dy<=1;dy++){
            int sum=0;
            for(int j=0;j<24;j++)sum+=(hist[j]=Count(f,left+dx+3*(j%4),top+dy+3*(j/4),3,3));
            if(sum<22||sum>128)continue;
            for(int d=0;d<10;d++){
                int score=6*(dx*dx+dy*dy);
                for(int i=0;i<24;i++){
                    int z=profile[d,i]-hist[i];score+=z*z;
                    if(score>165)break;
                }
                if(score<best){if(id!=d)alt=best;best=score;id=d;}
                else if(id!=d&&score<alt)alt=score;
            }
        }
        return best<=118 && alt-best>=6?id:-1;
    }
    public static int Read(Frame f){
        int dots=Count(f,630,26,6,6),low=Count(f,630,35,6,6);
        if(dots<3 || dots>22 || low<3 || low>22 || Count(f,631,32,4,3)>7)return -1;
        var hist=new int[24];
        int m=Digit(f,619,22,hist),d=Digit(f,636,22,hist),s=Digit(f,648,22,hist);
        return m<0 || m>1 || d<0 || d>5 || s<0?-1:m*60+d*10+s;
    }
}
// A low clock in combat is never sufficient. An observed purchase phase is required.
sealed class BuyClock{
    double since=-999,edge=-999,lastGood=-999,fadeDue=Double.PositiveInfinity,roundAt=-999;
    int prev=-1,steps,repeat;
    bool marked,done,faded;
    public Action Fade;
    public bool Watching(double t){return (roundAt>=0 && t-roundAt>=21) || (since>=0 && t-since<=52 && !done);}
    public void Phase(int id,double now){
        // A last kill can enter the personal feed just after the result.
        if(id<6 && roundAt>=0 && now-roundAt<2)return;
        roundAt=(id==7 || id==8)?now:-999;
        if(roundAt>=0)faded=false;
        if(id==6){
            since=now;prev=-1;steps=repeat=0;lastGood=edge=-999;done=false;faded=false;
            fadeDue=Double.PositiveInfinity;
        }else{
            if(id>=9 && id<=11)marked=false;
            since=-999;prev=-1;steps=repeat=0;fadeDue=Double.PositiveInfinity;
        }
    }
    void Quiet(){
        if(faded)return;
        faded=true;if(Fade!=null)Fade();
    }
    public int Tick(int seconds,double now,int mode){
        if(!Watching(now))return 0;
        // If the entire purchase banner was hidden, do not play a long
        // chorus into the next round. A visible buy phase always supersedes
        // this estimate. This path never starts the separate countdown.
        if(roundAt>=0){roundAt=-999;Quiet();return 0;}
        bool count=mode==2 || (mode==1 && !marked);
        bool advanced=false;
        if(seconds>=1 && seconds<=50){
            if(prev<0 || now-lastGood>2.6 || now-edge>2.6){
                prev=seconds;edge=now;steps=0;lastGood=now;repeat=1;
            }else if(seconds==prev){lastGood=now;repeat++;}
            else if(prev-seconds>=1 && prev-seconds<=2 && now-edge<2.5 && (steps==0 || now-edge>=.52)){
                steps++;prev=seconds;edge=now;lastGood=now;repeat=1;advanced=true;
            }
            // A verified step or several identical readings establishes the buy clock.
            if(advanced || (prev==seconds && repeat>=3 && now-edge>=.15 && now-edge<1.5)){
                if(prev<=15)Quiet();
                else if(advanced || Double.IsPositiveInfinity(fadeDue))fadeDue=edge+(prev-15);
            }
        }
        // Keep the last confirmed deadline through shop overlays or missing digits.
        // With no usable clock, allow up to 15 seconds after observing the buy banner.
        if(!faded && (now>=fadeDue+.12 || (Double.IsPositiveInfinity(fadeDue) && now-since>=15)))Quiet();
        if(!count)return 0;
        if(advanced && seconds<=10 && seconds>=2){
            Quiet();done=true;marked=true;return seconds;
        }
        if(prev==11 && steps>=2 && seconds<0 && now-edge>=1.0 && now-edge<1.4 && now-lastGood<.8){
            Quiet();done=true;marked=true;return 10;
        }
        return 0;
    }
}
}
