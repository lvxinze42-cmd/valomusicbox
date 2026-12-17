using System;
using System.Collections.Generic;
using System.Linq;

namespace Echo {
public class Frame {
    // All coordinates in a 1280 x 720 reference client, BGRA.
    public const int X=480, W=800, H=210, MX=320, MY=268, MW=640, MH=184;
    public readonly byte[] Top=new byte[W*H*4], Mid=new byte[MW*MH*4];
    public bool HasMid;
    public int P(int x,int y){return ((x-X)+y*W)*4;}
    public bool Light(int x,int y){
        int p=P(x,y);return Top[p]>198 && Top[p+1]>205 && Top[p+2]>196;
    }
    public int Whites(int x,int y,int w,int h){
        int n=0;for(int j=y;j<y+h;j++)for(int i=x;i<x+w;i++)if(Light(i,j))n++;
        return n;
    }
    public int Banner(){
        int corners=0;
        foreach(int x in new[]{555,718})foreach(int y in new[]{91,183}){
            int sum=0, outside=0,inside=x==555?x+12:x-12;
            for(int j=y-1;j<=y+1;j++)for(int i=0;i<7;i++){
                int p=P(x+i,j), q=P(inside+i,j);
                sum+=Top[p]+Top[p+1]+Top[p+2];
                outside+=Top[q]+Top[q+1]+Top[q+2];
            }
            if(sum>=63*207 && sum-outside>63*30)corners++;
        }
        if(corners<3 || Whites(566,104,148,59)<460) return 0;
        int good=0,bad=0;
        for(int y=96;y<181;y+=3)for(int x=558;x<723;x+=3){
            int p=P(x,y), b=Top[p],g=Top[p+1],r=Top[p+2];
            if(g-r>21 && b-r>10 && g>75)good++;
            if(r-g>18 && r-b>8 && r>68)bad++;
        }
        if(good>240 && good>bad*2)return 7;
        if(bad>235 && bad>good*2)return 8;
        return 0;
    }
    // The self highlight is a tall pale yellow wedge. Both team colours are
    // required; the accent alone can also occur in scenery.
    public List<int> Feed(){
        var result=new List<int>(); var a=Top;int[] col=new int[480];
        // A team deathmatch report can cover the entire feed.
        int report=0,dark=0;
        for(int x=1010;x<1266;x+=3){
            int p=P(x,156);
            if(a[p+2]>204 && a[p+1]<83 && a[p]<127 && a[p]>40)report++;
            if(a[P(x,166)+1]<105)dark++;
        }
        if(report>65 && dark>60) result.Add(-1);
        for(int row=0;row<5;row++){
            int top=64+26*row, red=0,mint=0,light=0;
            Array.Clear(col,0,col.Length);
            for(int y=top+1;y<=top+21;y++){
                int p=P(800,y);
                for(int x=0;x<474;x++,p+=4){
                    int b=a[p],g=a[p+1],r=a[p+2];
                    if(r>=180 && g>=184 && g-b>50 && r-b>44 && r-g<42 && g-r<45)col[x]++;
                    if(r>135 && r-g>53 && r-b>36)red++;
                    if(g>113 && g-r>30 && b-r>10 && g-b<80)mint++;
                    if(b>196 && g>202 && r>200)light++;
                }
            }
            if(red<102 || mint<72 || light<25)continue;
            int high=0, loc=-1, right=0;
            for(int x=452;x<470;x++)right+=col[x];
            if(right>=61 && col[464]+col[465]+col[466]+col[463]>=21){
                // Returning from an ability can display a green circular symbol
                // instead of a regular elimination. It should not break a combo.
                bool ring=false;
                for(int cx=1160;cx<1217;cx++){
                    if(Whites(cx-4,top-3,9,3)>=8 && Whites(cx-4,top+22,9,3)>=8
                       && Whites(cx-15,top+7,5,9)>=8 && Whites(cx+10,top+7,5,9)>=8){
                        ring=true;break;
                    }
                }
                if(!ring && !result.Contains(-1))result.Add(-1);
                continue;
            }
            int rolling=0;
            for(int x=0;x<=358;x++){
                rolling+=col[x];if(x>=10)rolling-=col[x-10];
                if(rolling>high && col[x-3<0?0:x-3]>=12){high=rolling;loc=x+800-5;}
            }
            if(high<76 || loc<809)continue;
            int left=0,edge=0,white=0,rband=0;
            for(int y=top+2;y<top+21;y+=2) {
                for(int x=loc+40;x<=loc+151 && x<1225;x+=2){
                    int p=P(x,y),b=a[p],g=a[p+1],r=a[p+2];
                    if(g>106 && g-r>26 && b-r>8 && g-b<82)left++;
                    if(g>205 && b>200 && r>196)white++;
                }
                for(int x=1184;x<1233;x+=2){
                    int p=P(x,y); if(a[p+2]-a[p+1]>40 && a[p+2]>119)rband++;
                }
            }
            for(int x=loc-9;x<=loc+10;x++)if(col[x-800]>=12)edge++;
            if(left>=25 && edge>=3 && white>=8 && rband>=18)result.Add(loc);
        }
        return result;
    }
    public bool IsDark(){
        int val=0;
        for(int p=0;p<Top.Length;p+=1084)val+=Top[p]+Top[p+1]+Top[p+2];
        return val<2000;
    }
}

// Detect a transition, never a static empty HUD. Only tiny numerical features
// from the visible scoreboard survive to the next sample.
internal sealed class RoundEdge {
    readonly bool[] left=new bool[336],right=new bool[336];
    double seen=-999,live=-999,notice=-999;
    int filled,empty,personal;
    bool topRow;
    public void Clear(){
        seen=live=notice=-999;filled=empty=personal=0;topRow=false;
    }
    static int Edges(Frame f,int center){
        int n=0;var a=f.Top;
        for(int y=18;y<=45;y++){
            int p=f.P(center-15,y);
            for(int x=0;x<30;x++,p+=4){
                int contrast=a[p]+a[p+1]+a[p+2]-a[p+4]-a[p+5]-a[p+6];
                if(Math.Abs(contrast)>=86)n++;
            }
        }
        return n;
    }
    static int Score(Frame f,int center,bool[] old,bool save,out int diff){
        int n=0,i=0;diff=0;var a=f.Top;
        for(int y=26;y<42;y++)for(int x=center-10;x<=center+10;x++){
            int p=f.P(x,y);
            bool on=a[p]>170 && a[p+1]>170 && a[p+2]>170;
            if(on)n++;
            if(old[i]!=on)diff++;
            if(save)old[i]=on;
            i++;
        }
        return n;
    }
    static bool TeamRow(Frame f){
        int mint=0,red=0,reverse=0,light=0;var a=f.Top;
        for(int y=66;y<=85;y+=2)for(int x=935;x<1255;x+=2){
            int p=f.P(x,y),b=a[p],g=a[p+1],r=a[p+2];
            bool ally=g>108 && g-r>28 && b-r>7 && g-b<79;
            if(x<1130 && ally)mint++;
            if(x>=1184){
                if(ally)reverse++;
                if(r>119 && r-g>43 && r-b>25)red++;
            }
            if(x>=1050 && f.Light(x,y))light++;
        }
        return mint>=42 && red>=55 && red>reverse*1.35 && light>=18 && light<410;
    }
    public bool Detect(Frame f,List<int> feed,double t){
        if(t-seen>.40 || t<=seen)Clear();
        bool continuous=seen>=0;seen=t;
        bool row=TeamRow(f);int own=0;
        foreach(int pos in feed)if(pos>=0)own++;
        if(continuous && (own>personal || (row && !topRow)))notice=t;
        personal=own;topRow=row;

        int faces=Edges(f,792),d1,d2;
        bool occupied=faces>=78;
        int a=Score(f,549,left,occupied,out d1);
        int b=Score(f,731,right,occupied,out d2);
        if(a<18 || a>156 || b<18 || b>156){Clear();return false;}
        if(occupied){
            filled=t-live<=.34?filled+1:1;live=t;empty=0;
            return false;
        }
        if(filled<2 || t-live>.53 || faces>45){empty=0;return false;}
        for(int slot=1;slot<5;slot++){
            if(Edges(f,792+45*slot)>61){empty=0;return false;}
        }
        empty++;
        // The round score changes at the same instant as the last portrait.
        // A strong match can start in the first sample, ahead of the banner.
        bool changed=d1>=17 && d2<=15 && d1>=2*d2;
        int clock=ClockDigits.Read(f);
        bool post=clock>=5 && clock<=7;
        if(changed && post){Clear();return true;}
        // If the timer is obscured, require two empty samples and confirmation.
        // A fresh friendly elimination can also precede the score update.
        bool recent=t-notice<=.43;
        bool confirmed=changed && (recent || own>0 || row);
        // Bright backgrounds can wash out the other score. Require both a
        // personal highlight and a team-coloured row for this weaker case.
        bool obscured=own>0 && row && d1>=40 && d2<=d1 && d2<105;
        bool justCleared=recent && (own>0 || row) && (d2<=14 || (d1>=40 && d1>2*d2));
        if(empty>=2 && (confirmed || justCleared || obscured)){Clear();return true;}
        return false;
    }
}

public class Sense {
    readonly RoundEdge edge=new RoundEdge();
    public bool Early {get;private set;}
    public Action<int,double> Emit;
    public bool Fast;
    public bool MutedFeed;
    class Entry { public int pos;public double last;public int hits;public bool announced,seen; }
    readonly List<Entry> entries=new List<Entry>();
    double lastKill=-200,lastDeath=-200,lastRound=-200,lastMatch=-200,lastBuy=-200,lastEarly=-200;
    int combo,side,sideCount;
    public int Combo {get {return combo;}}
    public void Reset(){
        edge.Clear();Early=false;
        entries.Clear();lastKill=lastDeath=lastRound=lastMatch=lastBuy=lastEarly=-200;
        combo=side=sideCount=0; MutedFeed=false;
    }
    public void WordEvent(int code,double t){
        if(code==6 && (t-lastBuy>33 || lastRound>lastBuy) && t-lastRound>2.0){
            edge.Clear();
            lastBuy=t;combo=0;Emit(6,t);
        }
        else if(code>=9 && code<=11 && t-lastMatch>35){
            edge.Clear();lastMatch=t;combo=0;Emit(code,t);
        }
    }
    public void Scan(Frame frame,double t){
        var feed=frame.Feed();int banner=frame.Banner();
        Early=false;
        if(MutedFeed || t-lastRound<=8 || (lastEarly>lastBuy && t-lastEarly<14) || t-lastMatch<=10 || t-lastBuy<=8 || banner==8)edge.Clear();
        else if(edge.Detect(frame,feed,t)){
            Early=true;lastEarly=lastRound=t;Emit(7,t);
        }
        Step(feed,banner,t);
    }
    public void Step(List<int> feed,int banner,double t){
        entries.RemoveAll(e=>t-e.last>0.88);
        foreach(var entry in entries)entry.seen=false;
        foreach(int pos in feed){
            Entry match=null;int best=12;
            foreach(var e in entries){
                int d=Math.Abs(pos-e.pos);
                if(!e.seen && d<best){best=d;match=e;}
            }
            if(match==null){
                match=new Entry{pos=pos,last=t,announced=MutedFeed};
                entries.Add(match);
            }
            if(t-match.last>.42)match.hits=0;
            match.seen=true;match.hits++;match.last=t;
            if(match.announced || match.hits<2)continue;
            match.announced=true;
            if(t-lastMatch<6)continue;
            if(pos<0){
                if(t-lastDeath<3.5)continue;
                lastDeath=t;combo=0; Emit(5,t);
            }else{
                if(t-lastKill>(Fast?10:155) || (lastRound>lastKill-5 && t-lastRound>5.0) || t-lastDeath<0.22)combo=0;
                lastKill=t;
                combo=Math.Min(combo+1,5); Emit(combo-1,t);
            }
        }
        if(side!=banner){side=banner;sideCount=0;}
        bool duplicate=banner==7 && lastEarly>lastBuy && t-lastEarly<14;
        if(banner!=0 && ++sideCount==2 && t-lastRound>8 && t-lastMatch>10 && t-lastBuy>8 && !MutedFeed && !duplicate){
            lastRound=t;Emit(banner,t);
        }
    }
}
}
