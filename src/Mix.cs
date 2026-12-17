using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using NAudio.Wave;
using NAudio.CoreAudioApi;
using NAudio.Wave.SampleProviders;
namespace Echo {
class Deck:ISampleProvider{
    readonly WaveFormat format=WaveFormat.CreateIeeeFloatWaveFormat(48000,2);
    public WaveFormat WaveFormat{get{return format;}}
    public volatile float Level=.42f,MicLevel=.9f;
    public volatile bool VoiceAllowed;
    public volatile float Meter;
    readonly object gate=new object();
    class Voice { public float[] Data;public int Pos,Fade,Span,Attack;public float Gain; }
    Voice now,tail;
    const int Ramp=11520;
    public readonly BufferedWaveProvider Mic=new BufferedWaveProvider(new WaveFormat(48000,16,1)){BufferDuration=TimeSpan.FromMilliseconds(180),DiscardOnBufferOverflow=true,ReadFully=true};
    byte[] microphone=new byte[65536];
    public void Play(Clip c,float gain,double delay){
        lock(gate){
            tail=now!=null && now.Pos>=0?now:null;
            if(tail!=null)tail.Fade=tail.Span=Ramp;
            now=new Voice{Data=c.Samples,Gain=gain,Attack=tail!=null && delay<.12?Ramp:0,Pos=-2*(int)(48000*delay)};
        }
    }
    public void FadeMusic(){
        lock(gate){
            if(now==null)return;
            if(now.Pos>=0){
                tail=now;
                tail.Fade=tail.Span=57600; // 600 ms at 48 kHz stereo
            }
            now=null;
        }
    }
    public void Clear(bool instant){
        lock(gate){
            if(instant)tail=null;else if(now!=null && now.Pos>=0){tail=now;tail.Fade=tail.Span=Ramp;}
            now=null;
        }
    }
    static float Next(Voice v,bool ending){
        if(v==null || v.Pos>=v.Data.Length)return 0;
        int i=v.Pos++;
        if(i<0)return 0;
        float a=v.Data[i]*v.Gain;
        if(i<v.Attack)a*=(i+1)/(float)v.Attack;
        if(ending)a*=Math.Max(0,--v.Fade)/(float)v.Span;
        return a;
    }
    float duck=1;
    public int Read(float[] buffer,int offset,int count){
        bool useMic=VoiceAllowed;
        if(useMic){
            if(microphone.Length<count)microphone=new byte[count];
            Mic.Read(microphone,0,count);
        }
        float level=Level,micScale=MicLevel,peak=0;
        lock(gate){
            for(int i=0;i<count;i+=2){
                float m=useMic?(short)(microphone[i]|(microphone[i+1]<<8))*micScale/32768f:0f;
                if(Math.Abs(m)>.042f)duck=Math.Max(.35f,duck-.003f);else duck=Math.Min(1,duck+.000035f);
                float l=(Next(now,false)+Next(tail,true))*level*duck+m;
                float r=(Next(now,false)+Next(tail,true))*level*duck+m;
                buffer[offset+i]=Math.Max(-.965f,Math.Min(.965f,l));
                if(i+1<count)buffer[offset+i+1]=Math.Max(-.965f,Math.Min(.965f,r));
                peak=Math.Max(peak,Math.Abs(l));
            }
            if(now!=null && now.Pos>=now.Data.Length)now=null;
            if(tail!=null && (tail.Pos>=tail.Data.Length || tail.Fade<=0))tail=null;
        }
        Meter=Math.Max(peak,Meter*.85f);
        return count;
    }
}
class Mixer:IDisposable{
    public readonly Deck Local=new Deck(),Team=new Deck();
    public volatile bool Ready;
    bool live;
    int input=-1;
    string selectedName="";
    WasapiOut localOut,cableOut;
    WaveInEvent microphone;
    MMDevice phones,wire;
    public Action<string> Fault;
    public static bool IsCable(string s){string v=s.ToUpperInvariant();return v.Contains("CABLE") && v.Contains("VB-AUDIO");}
    public static bool IsInput(string s){return IsCable(s)&&s.ToUpperInvariant().Contains("CABLE INPUT");}
    public static bool IsOutput(string s){return IsCable(s)&&s.ToUpperInvariant().Contains("CABLE OUTPUT");}
    public static string DefaultName(DataFlow flow){
        using(var ee=new MMDeviceEnumerator())using(var d=ee.GetDefaultAudioEndpoint(flow,Role.Multimedia))return d.FriendlyName;
    }
    public static MMDevice Cable(DataFlow flow){
        using(var ee=new MMDeviceEnumerator()){
            foreach(var d in ee.EnumerateAudioEndPoints(flow,DeviceState.Active)){
                if(flow==DataFlow.Render?IsInput(d.FriendlyName):IsOutput(d.FriendlyName))return d;
                d.Dispose();
            }
        }
        return null;
    }
    public static Dictionary<int,string> Inputs(){
        var m=new Dictionary<int,string>();
        for(int i=0;i<WaveIn.DeviceCount;i++){
            string n=WaveIn.GetCapabilities(i).ProductName;
            if(System.Text.RegularExpressions.Regex.IsMatch(n,@"cable|立体声混音|stereo mix|loopback|what u hear|VB-Audio|虚拟|BYOM-Media|映射器",System.Text.RegularExpressions.RegexOptions.IgnoreCase))continue;
            m[i]=n;
        }
        return m;
    }
    static WasapiOut Run(MMDevice d,Deck deck){
        var output=new WasapiOut(d,AudioClientShareMode.Shared,true,45);
        try{output.Init(deck.ToWaveProvider());output.Play();return output;}
        catch{output.Dispose();throw;}
    }
    public string LocalId="";
    string openedId="";
    public bool Requested,Disconnected;
    public string CurrentId{get{return phones==null?"":phones.ID;}}
    public string CurrentName{get{return phones==null?"":phones.FriendlyName;}}
    static bool LocalAllowed(string name){
        return !IsCable(name) && !System.Text.RegularExpressions.Regex.IsMatch(name,@"BYOM-Media|虚拟|virtual cable|Nahimic (mirroring|Easy Surround)|VoiceMeeter|立体声混音|Loopback",System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    }
    public static Dictionary<string,string> LocalDevices(){
        var devices=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        using(var enumerator=new MMDeviceEnumerator()){
            foreach(var device in enumerator.EnumerateAudioEndPoints(DataFlow.Render,DeviceState.Active)){
                using(device){
                    string label=device.FriendlyName;
                    if(LocalAllowed(label))devices[device.ID]=label;
                }
            }
        }
        return devices;
    }
    public static string ResolveLocal(string id,out string label){
        using(var target=FindLocal(id)){label=target.FriendlyName;return target.ID;}
    }
    static MMDevice FindLocal(string id){
        using(var ee=new MMDeviceEnumerator()){
            MMDevice dev=null;
            try{
                dev=string.IsNullOrEmpty(id)?ee.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia):ee.GetDevice(id);
                if(dev==null || dev.State!=DeviceState.Active || dev.DataFlow!=DataFlow.Render)throw new IOException("设备未连接");
                if(!LocalAllowed(dev.FriendlyName))throw new IOException("请在「耳机输出」选择真实耳机或扬声器");
                return dev;
            }catch(IOException){
                if(dev!=null)dev.Dispose();throw;
            }catch{
                if(dev!=null)dev.Dispose();
                throw new IOException("耳机未连接，请重新插入或选择其他播放设备");
            }
        }
    }
    public void EnsureLocal(){
        Requested=true;
        MMDevice target=null;
        try{
            target=FindLocal(LocalId);
            openedId=target.ID;
            if(localOut!=null && phones!=null && phones.ID==target.ID && localOut.PlaybackState==PlaybackState.Playing){
                Disconnected=false;return;
            }
            CloseDevice(ref localOut,ref phones);
            phones=target;target=null;
            localOut=Run(phones,Local);
            Disconnected=false;
        }catch{
            Disconnected=true;
            Local.Clear(true);
            CloseDevice(ref localOut,ref phones);
            throw;
        }finally{if(target!=null)target.Dispose();}
    }
    public void MonitorLocal(){
        if(!Requested)return;
        bool lost=Disconnected;
        try{
            if(!lost && !String.IsNullOrEmpty(LocalId) && localOut!=null && phones!=null &&
                localOut.PlaybackState==PlaybackState.Playing && phones.State==DeviceState.Active && phones.ID==LocalId)return;
            EnsureLocal();
            if(lost && Fault!=null)Fault("耳机已连接  ·  "+CurrentName);
        }catch{
            if(!Disconnected){
                Disconnected=true;
                Local.Clear(true);
                CloseDevice(ref localOut,ref phones);
            }
            if(!lost && Fault!=null)Fault("本机输出已暂停，等待耳机重新连接");
        }
    }
    public bool CableReady{
        get{try{return Ready && wire!=null && wire.State==DeviceState.Active && cableOut!=null && cableOut.PlaybackState==PlaybackState.Playing;}catch{return false;}}
    }
    public bool WantsSource(string name){return !String.IsNullOrWhiteSpace(name) && name!="-";}
    public bool SourceMissing(string name){return WantsSource(name) && (input<0 || selectedName!=name || (live && !Team.VoiceAllowed));}
    public static int MicIndex(string name){
        if(String.IsNullOrWhiteSpace(name) || name=="-")return -1;
        var hits=Inputs().Where(x=>x.Value==name).ToArray();
        return hits.Length==1?hits[0].Key:-1;
    }
    public void Restore(string name){
        int idx=MicIndex(name);
        if(!CableReady)Enable(idx,idx>=0?name:"");
        else if(idx!=input || (idx>=0 && (selectedName!=name || (live && !Team.VoiceAllowed)))){
            StopMic();input=idx;selectedName=idx>=0?name:"";
            if(live && idx>=0)TryMic();
        }
    }
    public void Enable(int microphoneIndex,string expectedName=""){
        Disable();
        try{
            if(IsCable(DefaultName(DataFlow.Render)))throw new IOException("请将系统默认播放设备切回耳机");
            using(var sink=Cable(DataFlow.Capture))if(sink==null)throw new IOException("未找到 CABLE Output，请先完成驱动安装并重启");
            wire=Cable(DataFlow.Render);
            if(wire==null)throw new IOException("未找到 CABLE Input，请检查虚拟声卡");
            Team.Clear(true);Team.Mic.ClearBuffer();
            cableOut=Run(wire,Team);
            input=microphoneIndex;selectedName=expectedName;
            if(input>=0)CheckMic();
            Ready=true;
            if(live)TryMic();
        }catch{Disable();throw;}
    }
    void CheckMic(){
        string present;
        if(String.IsNullOrEmpty(selectedName) || !Inputs().TryGetValue(input,out present) || present!=selectedName)
            throw new IOException("麦克风设备已改变，请关闭并重新打开队伍混音窗口，再选一次麦克风");
    }
    void TryMic(){
        try{StartMic();}
        catch{StopMic();if(Fault!=null)Fault("耳机麦克风暂不可用，暂时只传音乐，正在重试");}
    }
    void StartMic(){
        if(input<0 || microphone!=null || !Ready || !live)return;
        CheckMic();
        var m=new WaveInEvent{DeviceNumber=input,NumberOfBuffers=3,BufferMilliseconds=20,WaveFormat=new WaveFormat(48000,16,1)};
        microphone=m;
        m.DataAvailable+=(s,e)=>{if(Team.VoiceAllowed && microphone==m)Team.Mic.AddSamples(e.Buffer,0,e.BytesRecorded);};
        m.RecordingStopped+=(s,e)=>{if(microphone==m){Team.VoiceAllowed=false;if(Fault!=null)Fault("麦克风已断开，等待原设备重新连接");}};
        try{Team.Mic.ClearBuffer();m.StartRecording();Team.VoiceAllowed=true;}
        catch{StopMic();throw new IOException("无法打开麦克风，请检查设备或选择只送音乐");}
    }
    void StopMic(){
        Team.VoiceAllowed=false;
        var m=microphone;microphone=null;
        if(m!=null){try{m.StopRecording();}catch{}m.Dispose();}
        Team.Mic.ClearBuffer();
    }
    public void Live(bool on){
        live=on;
        if(!on){StopMic();Team.Clear(true);}
        else if(Ready)TryMic();
    }
    public void Play(Clip c,float gain,bool toTeam,double delay){
        Exception issue=null;
        // The monitor checks pinned-device health and reconnects on loss.
        // Do not enumerate Windows endpoints on every preloaded cue.
        try{
            if(Disconnected || String.IsNullOrEmpty(LocalId) || LocalId!=openedId ||
               localOut==null || localOut.PlaybackState!=PlaybackState.Playing)EnsureLocal();
        }catch(Exception ex){issue=ex;}
        if(toTeam && Ready && live){
            if(!CableReady){Disable();if(Fault!=null)Fault("虚拟音频设备已断开");}
            else Team.Play(c,gain,delay);
        }else if(!toTeam)Team.Clear(true);
        if(issue==null)Local.Play(c,gain,0);
        else if(toTeam && Ready && live){if(Fault!=null)Fault("本机耳机未连接，队伍音乐通道仍已开启");}
        else throw new IOException("请检查耳机输出 · "+issue.Message);
    }
    public void FadeMusic(){Local.FadeMusic();Team.FadeMusic();}
    public void Stop(bool hard){Local.Clear(hard);Team.Clear(hard);}
    static void CloseDevice(ref WasapiOut player,ref MMDevice endpoint){
        if(player!=null){try{player.Stop();}catch{}try{player.Dispose();}catch{}player=null;}
        if(endpoint!=null){endpoint.Dispose();endpoint=null;}
    }
    public void Disable(){Ready=false;StopMic();input=-1;selectedName="";Team.Clear(true);CloseDevice(ref cableOut,ref wire);}
    public void Dispose(){Disable();Local.Clear(true);CloseDevice(ref localOut,ref phones);}
}
}
