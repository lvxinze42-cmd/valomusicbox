using System;
using System.IO;
using System.Xml.Linq;
using System.Windows.Media;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
namespace Echo {
class Track {
    public int Id;
    public string FilePath="";
    public bool Enabled=true;
    double localDuration=15;
    public double Gain=.8;
    public double Duration{get{return Hot?Item.Duration:localDuration;}set{if(Hot)Item.Duration=value;else localDuration=value;}}
    static readonly Hit[][] Lists=Hit.Load();
    public Hit[] Choices;
    public bool Chart=true,Shuffle=true;
    public int Index;
    public bool Hot {get{return Chart && !Custom;}}
    public Hit Item{get{return Choices[Index];}}
    double start=0;
    public double Offset{get{return Hot?Item.Cue:start;}set{if(Hot)Item.Cue=value;else start=value;}}
    public double MaxStart{get{return Hot?Item.Length-.6:Custom?7200:Times[Id]-.35;}}
    public double MaxLength{get{return Hot?Math.Min(120,Item.Length-Offset-.12):Custom?120:Times[Id]-Offset;}}
    public void ChartMode(int n,bool shuffle){
        FilePath="";Chart=true;Index=n;Shuffle=shuffle;
    }
    public static readonly string[] Titles={"单杀","双杀","三杀","四杀","五杀","阵亡","购买阶段","回合获胜","回合失利","整局胜利","整局失败","整局平局","开局倒计时"};
    public static readonly string[] Songs={"初响","跃升","闪回","超频","登顶","掉线了","暖场电台","高光时刻","下一回合","霓虹凯旋","雨后重启","未完待续"};
    public static readonly string[] Badges={"01","02","03","04","05","×","B","W","L","W+","L−","="};
    public static readonly double[] Times={1.32,1.66,2.18,2.8,5.5,2.6,10.18,4.78,6.06,15.91,21.88,10.75};
    public string Original {get{return Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"曲库",Id.ToString("00")+".wav");}}
    public bool Custom {get{return FilePath!="";}}
    public string Song {get{return Hot?Item.Name:Custom?Path.GetFileNameWithoutExtension(FilePath):Songs[Id];}}
    public double Limit {get{return Math.Max(.35,Math.Min(Duration,MaxLength));}}
    public void Reset(){Chart=false;FilePath="";Gain=.8;Offset=0;Duration=Times[Id];Enabled=true;}
    public Track(int i){Id=i;Enabled=i!=6;Choices=Lists[i].Select(h=>new Hit{Id=h.Id,Name=h.Name,Artist=h.Artist,Code=h.Code,Event=i,Cue=h.Cue,Original=h.Cue,ChorusEnd=h.ChorusEnd,Duration=h.Duration,Length=h.Length}).ToArray();ChartMode(0,true);}
}
class Settings {
    public double Master=.18,CountLevel=.72;
    public int CountMode=1,CountIndex=5;
    public bool Finish=true,AutoMix=true,AutoPlay=true;
    public bool Radio{get{return CountIndex==5 && CountFile=="";}}
    public string CountFile="";
    public string CountSource{get{return Radio?"netease:2537131572":CountFile.Length>0?CountFile:Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"倒计时",CountIndex.ToString("00")+".wav");}}
    public static readonly string[] Alarms={"生化警报  ·  英文男声","防区警戒  ·  中文女声","紧急广播  ·  英文女声","低频警报  ·  英文男声","电子脉冲  ·  中文女声"};
    public string CountName{get{return Radio?PlayerSource.RadioTitle:CountFile.Length>0?Path.GetFileName(CountFile):Alarms[CountIndex];}}
    public bool Fast=false;
    public double SendLevel=.28,Delay=.65;public string Microphone="",OutputId="",OutputName="";
    public Track[] Tracks=Enumerable.Range(0,12).Select(i=>new Track(i)).ToArray();
    public static readonly string PathName=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"偏好.xml");
    public static double Clamp(double x,double max){return !Double.IsNaN(x)?Math.Min(max,Math.Max(0,x)):0;}
    public void Load(string path=null){
        path=path??PathName;
        if(!File.Exists(path))return;
        var root=XElement.Load(path);Master=Clamp((double)root.Attribute("master"),1);
        Fast=(bool)root.Attribute("fast");
        CountMode=(int)Clamp((int?)root.Attribute("countMode")??1,2);
        CountLevel=Clamp((double?)root.Attribute("countLevel")??.72,1);
        CountIndex=(int)Clamp((int?)root.Attribute("countIndex")??5,5);
        Finish=(bool?)root.Attribute("finish")??true;
        AutoMix=(bool?)root.Attribute("autoMix")??true;
        AutoPlay=(bool?)root.Attribute("autoPlay")??true;
        string alarm=(string)root.Attribute("countFile")??"";
        if(LocalAudio(alarm)&&File.Exists(alarm))CountFile=alarm;
        SendLevel=Clamp((double?)root.Attribute("send")??.28,.85);
        Delay=Clamp((double?)root.Attribute("delay")??.65,1.8);
        Microphone=(string)root.Attribute("mic")??"";
        OutputId=(string)root.Attribute("outputId")??"";
        OutputName=(string)root.Attribute("outputName")??"";
        foreach(var x in root.Elements("song")){
            int id=(int)x.Attribute("id");if(id<0 || id>=Tracks.Length)continue;
            Track s=Tracks[id];s.Enabled=(bool)x.Attribute("enabled");
            string file=(string)x.Attribute("path")??"";
            if(LocalAudio(file))s.FilePath=file;
            s.Gain=Clamp((double)x.Attribute("gain"),1);
            s.Chart=(bool?)x.Attribute("hot")??true;s.Shuffle=(bool?)x.Attribute("shuffle")??true;
            s.Index=(int)Clamp((int?)x.Attribute("index")??0,4);
            foreach(var h in s.Choices){
                var y=x.Elements("cue").FirstOrDefault(z=>(long?)z.Attribute("id")==h.Id);
                if(y!=null){
                    h.Cue=Clamp((double?)y.Attribute("time")??h.Original,h.Length-.6);
                    h.Duration=Math.Max(.35,Clamp((double?)y.Attribute("length")??h.Duration,Math.Min(120,h.Length-h.Cue-.12)));
                }
            }
            if(!s.Hot){
                s.Offset=Clamp((double)x.Attribute("start"),s.MaxStart);
                s.Duration=Math.Max(.35,Clamp((double)x.Attribute("length"),s.MaxLength));
            }
        }
    }
    public static bool LocalAudio(string name){
        if(string.IsNullOrWhiteSpace(name) || name.Length<4 || name[1]!=':' || !Path.IsPathRooted(name))return false;
        return new[]{".mp3",".wav",".m4a",".wma",".aac"}.Contains(Path.GetExtension(name).ToLowerInvariant());
    }
    public void Save(string path=null){
        path=path??PathName;
        var doc=new XElement("echo",new XAttribute("master",Master),new XAttribute("finish",Finish),new XAttribute("autoMix",AutoMix),new XAttribute("autoPlay",AutoPlay),new XAttribute("countMode",CountMode),new XAttribute("countIndex",CountIndex),new XAttribute("countLevel",CountLevel),new XAttribute("countFile",CountFile),new XAttribute("fast",Fast),new XAttribute("send",SendLevel),new XAttribute("delay",Delay),new XAttribute("mic",Microphone),new XAttribute("outputId",OutputId),new XAttribute("outputName",OutputName),
          Tracks.Select(s=>new XElement("song",new XAttribute("id",s.Id),new XAttribute("enabled",s.Enabled),
             new XAttribute("path",s.FilePath),new XAttribute("gain",s.Gain),new XAttribute("start",s.Offset),new XAttribute("length",s.Duration),
             new XAttribute("hot",s.Chart),new XAttribute("index",s.Index),new XAttribute("shuffle",s.Shuffle),
             s.Choices.Select(h=>new XElement("cue",new XAttribute("id",h.Id),new XAttribute("time",h.Cue),new XAttribute("length",h.Duration))))));
        string temp=path+".new";doc.Save(temp);
        if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
    }
}
class Rotation{
    Random random=new Random(Guid.NewGuid().GetHashCode());
    List<int> order=new List<int>();int previous=-1;
    public int Peek(Track t,bool manual){
        if(!t.Hot || !t.Shuffle || manual)return t.Index;
        if(order.Count==0){
            order=Enumerable.Range(0,t.Choices.Length).OrderBy(i=>random.Next()).ToList();
            if(order[0]==previous)order.Reverse();
        }
        return order[0];
    }
    public void Pop(Track t){if(t.Hot && t.Shuffle && order.Count>0){previous=order[0];order.RemoveAt(0);}}
}
class Sound:IDisposable {
    public Settings Settings;
    public Action<string> Info;
    public Action<int> Change;
    public Mixer Mix=new Mixer();
    public string Current="";
    public bool Armed=false;
    public bool IsDemo;
    public bool IsDry;
    readonly Rotation[] rot=Enumerable.Range(0,12).Select(i=>new Rotation()).ToArray();
    readonly SemaphoreSlim slots=new SemaphoreSlim(3);
    readonly Dictionary<string,Task<Clip>> pool=new Dictionary<string,Task<Clip>>();
    readonly List<string> recent=new List<string>();
    int playing=-1,waitingId=-1;
    double born,cap,timeout,buyQuietUntil,roundUntil;
    Task<Clip> waiting;bool audition;
    Stopwatch time=Stopwatch.StartNew();
    double Now{get{return time.Elapsed.TotalSeconds;}}
    public double CountDuration{get{return cap;}}
    public int Active{get{return playing;}}
    public double Progress{get{return Active<0?0:Math.Max(0,Math.Min(1,(Now-born)/cap));}}
    public bool Busy{get{return waiting!=null;}}
    public bool Running{get{return Active>=0||waiting!=null;}}
    public Sound(){PlayerSource.Setup();}
    static string Key(Track t,int n){
        var h=t.Choices[n];
        return (t.Hot?h.Id.ToString():t.Custom?t.FilePath:t.Original)+"#"+(t.Hot?h.Cue:t.Offset)+"#"+(t.Hot?h.Duration:t.Duration);
    }
    Task<Clip> Fetch(int id,bool preview){
        var track=Settings.Tracks[id];int n=rot[id].Peek(track,preview);
        var hit=track.Choices[n];var key=Key(track,n);
        Task<Clip> item;
        if(pool.TryGetValue(key,out item) && !item.IsFaulted){recent.Remove(key);recent.Add(key);return item;}
        bool net=track.Hot;
        var offset=net?hit.Cue:track.Offset;
        var len=net?Math.Min(hit.Duration,hit.Length-offset-.1):track.Limit;
        var name=track.Song;var file=track.Custom?track.FilePath:track.Original;
        item=Task.Run(async ()=>{
            await slots.WaitAsync().ConfigureAwait(false);
            try{return net?PlayerSource.Online(hit,offset,len):PlayerSource.Local(name,file,offset,len);}
            finally{slots.Release();}
        });
        item.ContinueWith(x=>{var ignored=x.Exception;},TaskContinuationOptions.OnlyOnFaulted);
        pool[key]=item;recent.Remove(key);recent.Add(key);
        while(recent.Count>16){var oldest=recent[0];recent.RemoveAt(0);pool.Remove(oldest);}
        return item;
    }
    public int Loaded{
        get{
            int n=0;foreach(var t in Settings.Tracks){
                Task<Clip> task;
                if(t.Enabled && pool.TryGetValue(Key(t,rot[t.Id].Peek(t,false)),out task)&&task.Status==TaskStatus.RanToCompletion)n++;
            }
            return n;
        }
    }
    public void Warm(){
        if(IsDry)return;
        if(Settings.CountMode>0){
            if(Settings.Radio)WarmRadio();
            else try{LoadCount();}catch(Exception ex){Info("请检查倒计时音源  ·  "+ex.Message);}
        }
        foreach(int i in new[]{7,8,4,0,5,6,1,2,3,9,10,11})WarmOne(i);
    }
    public void WarmOne(int i){if(Settings.Tracks[i].Enabled && !IsDry)Fetch(i,false);}
    Clip countdown;string countdownSource;
    Task<Clip> radio;
    public Task<Clip> WarmRadio(){
        if(radio==null || radio.IsFaulted || radio.IsCanceled){
            radio=Task.Run(()=>PlayerSource.Radio());
            radio.ContinueWith(t=>{var ignored=t.Exception;},TaskContinuationOptions.OnlyOnFaulted);
        }
        return radio;
    }
    public bool RadioReady{get{return radio!=null && radio.Status==TaskStatus.RanToCompletion;}}
    public bool RadioFailed{get{return radio!=null && radio.IsFaulted;}}
    public Clip LoadCount(){
        if(Settings.Radio){
            var task=WarmRadio();
            if(task.Status!=TaskStatus.RanToCompletion)throw new IOException("网易云纯倒数尚未就绪，请检查网络或重新试听");
            return task.Result;
        }
        string name=Settings.CountSource;
        if(countdown==null || countdownSource!=name){
            var clip=PlayerSource.Local(Settings.CountName,name,0,10);
            if(clip.Seconds<9.5)throw new IOException("请导入至少 9.5 秒的音频，从第 1 秒开始倒数");
            countdown=clip;countdownSource=name;
        }
        return countdown;
    }
    public void Countdown(int remaining,bool preview){
        if(remaining<1||remaining>10||(!preview && Settings.CountMode==0))return;
        try{
            Clip c=LoadCount();
            if(remaining<10)c=new Clip(c.Name,c.Samples.Skip((10-remaining)*96000).ToArray());
            End(true);UpdateLevels();audition=preview;
            Mix.Play(c,(float)Settings.CountLevel,!preview,0);
            playing=12;born=Now;cap=c.Seconds;Current=c.Name;Change(playing);
        }catch(Exception ex){Info("倒计时未播放  ·  "+ex.Message);}
    }
    public void PrimeDemo(){foreach(var i in (IsDry?new[]{0,1,7}:new[]{0,1,2,3,4,7}))Fetch(i,true);}
    public void Cue(int id,bool preview){
        Track t=Settings.Tracks[id];
        double now=Now;
        bool result=id==7 || id==8;
        if(!preview && id==6){
            if(Settings.CountMode>0 && Settings.Radio && !IsDry)WarmRadio();
            // A buy phase is also a deadline for any outstanding automatic load.
            // Cancel it even when the separate warm-up song is disabled.
            if(!audition && waiting!=null && waitingId!=6 && waitingId<9){
                waiting=null;waitingId=-1;
            }
            if(now<buyQuietUntil || now<roundUntil)return;
            if(Settings.Finish && waiting!=null && waitingId!=6)return;
        }
        if(!preview && !t.Enabled)return;
        if(!preview && id<6 && now<roundUntil)return;
        if(!preview && id!=6)buyQuietUntil=0;
        if(!preview && playing>=0 && !audition){
            if(playing>=9 && playing<=11 && id<9 && (now-born<6 || (Settings.Finish && id==6)))return;
            if((playing==12 || Settings.Finish) && id==6)return;
        }
        // Last-elimination and result cues take priority immediately. A delayed
        // personal feed entry must not restart the music a frame later.
        if(!preview && result)roundUntil=now+2.0;
        waitingId=id;audition=preview;waiting=Fetch(id,preview);
        timeout=now+(preview?12.0:result ? .40 : 4.0);
        if(!preview){rot[id].Pop(t);WarmOne(id);}
        if(!waiting.IsCompleted && preview)Info("正在载入   ·   "+t.Song);
        Pump();
    }
    void Pump(){
        if(waiting==null || (!waiting.IsCompleted && Now<timeout))return;
        var p=waiting;waiting=null;
        var t=Settings.Tracks[waitingId];
        if(!audition && !t.Enabled)return;
        if(!audition && (waitingId==7 || waitingId==8) && Now>timeout+.8)return;
        Clip clip;
        if(p.Status==TaskStatus.RanToCompletion)clip=p.Result;
        else{
            string why=p.IsFaulted?p.Exception.GetBaseException().Message:"网络较慢";
            if(audition){Info("试听失败 · "+why);return;}
            try{clip=PlayerSource.Local(Track.Songs[t.Id]+"（内置）",t.Original,0,Track.Times[t.Id]);Info(why+"，本次使用内置配乐");}
            catch{Info("曲目与内置配乐均不可用");return;}
        }
        try{
            UpdateLevels();
            Mix.Play(clip,(float)t.Gain,!audition,Settings.Delay);
            Current=clip.Name;born=Now;cap=clip.Seconds;playing=t.Id;Change(playing);
        }catch(Exception e){Info("音乐输出失败 · "+e.Message);}
    }
    public bool FadeForBuy(){
        if(audition || playing==12)return false;
        bool audible=Running;
        buyQuietUntil=Now+16;
        waiting=null;waitingId=-1;playing=-1;roundUntil=0;
        // Stop only music, including delayed team music and pending round results.
        Mix.FadeMusic();
        if(audible)Change(-1);
        return audible;
    }
    public void End(bool immediately){
        waiting=null;waitingId=-1;playing=-1;roundUntil=0;
        Mix.Stop(immediately);Change(-1);
    }
    public void UpdateLevels(){
        Mix.Local.Level=(float)Settings.Master;
        Mix.Team.Level=(float)Settings.SendLevel;
    }
    public void Tick(){
        UpdateLevels();
        if(playing>=0 && Now>=born+cap){playing=-1;Change(-1);}
        Pump();
    }
    public void Dispose(){Mix.Dispose();pool.Clear();}
}
}
