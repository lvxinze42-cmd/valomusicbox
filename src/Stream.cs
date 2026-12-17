using System;
using System.Net;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace Echo {
class Hit {
    public int Event;
    public string Code,Name,Artist;
    public long Id;
    public double Length,Cue,Duration,Original,ChorusEnd;
    public static string Stamp(double seconds){return ((int)(seconds/60)).ToString("00")+":"+(seconds%60).ToString("00.000",CultureInfo.InvariantCulture);}
    public string Card {get{return Name+"    /    "+Artist;}}
    public string Chart {get{return "副歌 "+Stamp(Original);}}
    public static Hit[][] Load(){
        var lists=Enumerable.Range(0,12).Select(i=>new List<Hit>()).ToArray();
        var ids=new HashSet<long>();
        foreach(var line in File.ReadAllLines(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"hot.tsv"))){
            if(String.IsNullOrWhiteSpace(line))continue;
            string[] a=line.Split('\t');
            var h=new Hit{Event=int.Parse(a[0]),Code=a[1],Id=long.Parse(a[2]),Name=a[3],Artist=a[4],Length=double.Parse(a[5],CultureInfo.InvariantCulture),
                    Cue=double.Parse(a[6],CultureInfo.InvariantCulture),Duration=double.Parse(a[7],CultureInfo.InvariantCulture)};
            h.Original=h.Cue;
            h.ChorusEnd=double.Parse(a[8],CultureInfo.InvariantCulture);
            if(Math.Abs(h.Cue+h.Duration-h.ChorusEnd)>.001)throw new InvalidDataException("副歌起止与时长不一致");
            if(h.Id<=0 || !ids.Add(h.Id) || h.Cue<0 || h.Cue+h.Duration>=h.Length || h.Duration>120 || h.Duration<=0)
                throw new InvalidDataException("曲目参数无效 "+h.Name);
            lists[h.Event].Add(h);
        }
        if(lists.Any(l=>l.Count<5))throw new InvalidDataException("请使用完整的 hot.tsv 热歌清单。");
        return lists.Select(l=>l.ToArray()).ToArray();
    }
}
class Clip {
    public float[] Samples;
    public string Name;
    public double Seconds{get{return Samples.Length/96000.0;}}
    public Clip(string name,float[] data){Name=name;Samples=data;}
}
static class PlayerSource{
    public static void Setup(){
        ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
        ServicePointManager.DefaultConnectionLimit=6;
    }
    static bool Allowed(string host){
        return host=="music.163.com" || host.EndsWith(".music.126.net",StringComparison.OrdinalIgnoreCase) || host.EndsWith(".music.163.com",StringComparison.OrdinalIgnoreCase);
    }
    static byte[] ReadPart(Hit h,double cue,double seconds,out double leading){
        // Limit the request to this excerpt, with a little MP3 reservoir preroll.
        var uri=new Uri("https://music.163.com/song/media/outer/url?id="+h.Id+".mp3");
        long start=(long)(Math.Max(0,cue-.35)*16000);
        leading=cue-start/16000.0;
        long end=start+(long)((seconds+1.10)*16000);
        for(int j=0;j<4;j++){
            if(!Allowed(uri.Host) || uri.Scheme!="https" || !uri.IsDefaultPort || uri.UserInfo.Length!=0 || uri.AbsolutePath.Contains("/404"))
                throw new IOException("当前曲目没有公开播放权限");
            var q=(HttpWebRequest)WebRequest.Create(uri);
            q.Timeout=6800;q.ReadWriteTimeout=9000;q.AllowAutoRedirect=false;q.UseDefaultCredentials=false;
            q.Method="GET";q.AddRange(start,end);
            using(var res=(HttpWebResponse)q.GetResponse()){
                if((int)res.StatusCode>=300 && (int)res.StatusCode<400){
                    var dst=new Uri(uri,res.Headers["Location"]);
                    if(dst.Scheme=="http" && dst.IsDefaultPort)dst=new UriBuilder(dst){Scheme="https",Port=-1}.Uri;
                    uri=dst;continue;
                }
                if(res.StatusCode!=HttpStatusCode.PartialContent || !res.ContentType.StartsWith("audio/",StringComparison.OrdinalIgnoreCase))
                    throw new IOException("当前链接不支持分段播放");
                var cr=res.Headers["Content-Range"];
                long bytes;
                if(!String.IsNullOrEmpty(cr) && Int64.TryParse(cr.Split('/').Last(),out bytes) && h.Length>1){
                    double rate=bytes/h.Length;
                    if(Math.Abs(rate-16000)>1600)throw new IOException("音源码率已改变");
                }
                int n=checked((int)(end-start+1));byte[] b=new byte[n];
                using(var source=res.GetResponseStream()){
                    int off=0;while(off<n){int r=source.Read(b,off,n-off);if(r==0)break;off+=r;}
                    if(off<4000)throw new IOException("片段过短");
                    if(off<n)Array.Resize(ref b,off);
                }
                return b;
            }
        }
        throw new IOException("未能连接网易云公开音源");
    }
    static Clip FromProvider(string name,ISampleProvider input,double skip,double seconds,bool level){
        if(input.WaveFormat.Channels==1)input=new MonoToStereoSampleProvider(input);
        if(input.WaveFormat.Channels!=2)throw new IOException("请选择单声道或立体声音乐");
        if(input.WaveFormat.SampleRate!=48000)input=new WdlResamplingSampleProvider(input,48000);
        float[] data=new float[2*(int)(48000*seconds)];int off=0;
        int ignore=2*(int)(skip*48000);
        while(ignore>0){int r=input.Read(data,0,Math.Min(data.Length,Math.Min(4096,ignore)));if(r<=0)break;ignore-=r;}
        while(off<data.Length){
            int n=input.Read(data,off,Math.Min(8192,data.Length-off));if(n<=0)break;off+=n;
        }
        if(off<7200)throw new IOException("没有可播放的音频，请检查起播位置");
        if(off<data.Length)Array.Resize(ref data,off);
        double energy=0;float peak=0;
        foreach(float v in data){energy+=v*v;peak=Math.Max(peak,Math.Abs(v));}
        var rms=Math.Sqrt(energy/data.Length);
        if(rms<.0008)throw new IOException("当前片段接近静音");
        double gain=level?Math.Min(1.9,Math.Min(.15/rms,.99/peak)):1.0;
        for(int i=0;i<data.Length;i++){
            double env=Math.Min(1,Math.Min(i/1360.0,(data.Length-i)/Math.Min(27600.0,data.Length*.18)));
            data[i]*=(float)(gain*env);
        }
        return new Clip(name,data);
    }
    static int FrameStart(byte[] b){
        // A byte range can begin inside frame data. Require three consecutive
        // MPEG-1 layer III boundaries before handing the stream to the decoder.
        int[] kbps={0,32,40,48,56,64,80,96,112,128,160,192,224,256,320,0};
        int[] hz={44100,48000,32000,0};
        for(int p=0;p<Math.Min(b.Length-8,12288);p++){
            if(b[p]!=255 || (b[p+1]&254)!=250)continue;
            int i=p,j=0;
            for(;j<3 && i+4<b.Length;j++){
                if(b[i]!=255 || (b[i+1]&254)!=250 || (b[p+2]&252)!=(b[i+2]&252))break;
                int rate=kbps[b[i+2]>>4],freq=hz[(b[i+2]>>2)&3];
                if(rate==0 || freq==0)break;
                i+=144000*rate/freq+((b[i+2]>>1)&1);
            }
            if(j==3)return p;
        }
        return 0;
    }
    public static Clip Online(Hit hit,double cue,double seconds){
        if(seconds<.3 || seconds>120 || cue<0 || cue+seconds>hit.Length+.05)throw new IOException("请检查起播和时长");
        double skip;byte[] b=ReadPart(hit,cue,seconds,out skip);
        int head=FrameStart(b);
        skip=Math.Max(0,skip-head/16000.0);
        using(var stream=new MemoryStream(b,head,b.Length-head,false))
        using(var src=new Mp3FileReader(stream)){
            var clip=FromProvider(hit.Name+" · "+hit.Artist,src.ToSampleProvider(),skip,seconds,true);
            if(clip.Seconds+0.03<seconds)throw new IOException("网易云片段未载入完整");
            return clip;
        }
    }
    // Play the public, user-selected NetEase radio programme through the system media player.
    // No local file and no account, cookies or session. Do not store the temporary playback URL.
    public const long RadioTrack=2122319780;
    public const string RadioTitle="生化倒计时 完整 · 清风幻愿";
    static Uri RadioStream(){
        var uri=new Uri("https://music.163.com/api/song/enhance/player/url?ids=%5B2122319780%5D&br=128000");
        var request=(HttpWebRequest)WebRequest.Create(uri);
        request.Referer="https://music.163.com/";request.AllowAutoRedirect=false;
        request.Timeout=5500;request.ReadWriteTimeout=5500;request.UseDefaultCredentials=false;
        using(var r=(HttpWebResponse)request.GetResponse())using(var s=new StreamReader(r.GetResponseStream())){
            if(r.StatusCode!=HttpStatusCode.OK || r.ContentLength>131072)throw new IOException("网易云节目不可用");
            var parser=new System.Web.Script.Serialization.JavaScriptSerializer{MaxJsonLength=131072};
            var json=parser.Deserialize<Dictionary<string,object>>(s.ReadToEnd());
            if(!json.ContainsKey("code") || Convert.ToInt32(json["code"])!=200 || !json.ContainsKey("data"))throw new IOException("网易云节目暂不可播放");
            var items=json["data"] as System.Collections.IList;
            if(items==null || items.Count!=1)throw new IOException("网易云未返回节目");
            var info=items[0] as IDictionary<string,object>;
            if(info==null || Convert.ToInt64(info["id"])!=RadioTrack || Convert.ToInt32(info["code"])!=200 ||
              Convert.ToInt32(info["fee"])!=0 || (info.ContainsKey("freeTrialInfo") && info["freeTrialInfo"]!=null) || info["url"]==null)
                throw new IOException("网易云未提供此节目公开播放");
            Uri target;
            if(!Uri.TryCreate(info["url"] as string,UriKind.Absolute,out target) || !Allowed(target.Host) || !target.IsDefaultPort ||
              target.UserInfo.Length>0 || (target.Scheme!="https" && target.Scheme!="http"))throw new IOException("节目地址无效");
            if(target.Scheme=="http")target=new UriBuilder(target){Scheme="https",Port=-1}.Uri;
            return target;
        }
    }
    public static Clip Radio(){
        Uri uri=RadioStream();
        using(var player=new MediaFoundationReader(uri.AbsoluteUri)){
            var seconds=player.TotalTime.TotalSeconds;
            if(seconds<9.54 || seconds>10.25)throw new IOException("倒计时节目时长已改变");
            var clip=FromProvider(RadioTitle,player.ToSampleProvider(),0,Math.Min(seconds,10.0),true);
            if(clip.Seconds<9.54)throw new IOException("节目缓冲不完整");
            return clip;
        }
    }
    public static Clip Local(string name,string file,double cue,double seconds){
        using(var src=new AudioFileReader(file)){
            if(cue>=src.TotalTime.TotalSeconds-.08)throw new IOException("起播位置超过歌曲长度");
            src.CurrentTime=TimeSpan.FromSeconds(cue);
            return FromProvider(name,src,0,Math.Min(Math.Min(120,src.TotalTime.TotalSeconds-cue),seconds),false);
        }
    }
}
}
