using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Markup;
using System.Windows.Interop;
using Path=System.IO.Path;
using SPath=System.Windows.Shapes.Path;
using Microsoft.Win32;
[assembly: AssemblyProduct("瓦音盒")]
[assembly: AssemblyTitle("瓦音盒 · 对局配乐")]
[assembly: AssemblyVersion("3.5.0.0")]

namespace Echo{
partial class App {
    [DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int value,int size);
    static bool dry=false;
    Window ui;
    T Get<T>(string name)where T:class{return (T)ui.FindName(name);}
    TextBlock Label(string name){return Get<TextBlock>(name);}
    Button Btn(string name){return Get<Button>(name);}
    TextBox Box(string name){return Get<TextBox>(name);}
    CheckBox Toggle(string name){return Get<CheckBox>(name);}
    Slider SliderOf(string name){return Get<Slider>(name);}
    static Brush ColorOf(string s){var b=(Brush)new BrushConverter().ConvertFromString(s);b.Freeze();return b;}
    static string Accent(int i){return i<=4?"#FF8187":i==5||i==8||i==10?"#B9A4FF":i==6||i==11?"#F0C180":"#88E4C8";}
    Settings cfg=new Settings();
    Sound sound=new Sound();
    Watch watch;
    int selected=0;
    Button[] pads=new Button[12];
    TextBlock[] padSongs=new TextBlock[12];Ellipse[] lights=new Ellipse[12];
    bool sync=false,dirty=false,closing=false,active=false;
    string lastGame="";
    DateTime saveAt,noticeUntil,demoAt;
    int demo=-1;
    readonly Queue<string> log=new Queue<string>();
    DispatcherTimer timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(33)};
    [STAThread]static void Main(string[] args){
        dry=args.Contains("--selftest");
        try{
            var a=new Application();
            var window=new App();
            window.Build();
            if(dry){window.Test(args[1]);return;}
            using(var mutex=new System.Threading.Mutex(false,@"Local\EchoBox_Audio_v35")){
                if(!mutex.WaitOne(0)){MessageBox.Show("瓦音盒已经在运行，请从任务栏打开。","瓦音盒");return;}
                if(args.Contains("--minimized")){
                    window.ui.ShowActivated=false;window.ui.WindowState=WindowState.Minimized;
                }
                window.ui.Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(()=>{
                    if(window.closing)return;
                    window.StartTeam();
                    if(window.cfg.AutoPlay && window.watch==null)window.Switch();
                }));
                a.Run(window.ui);
                mutex.ReleaseMutex();
            }
        }catch(Exception ex){
            if(dry){File.WriteAllText(Path.Combine(args[1],"failure.txt"),ex.ToString());Environment.ExitCode=2;}
            else MessageBox.Show("启动失败\n"+ex.Message+"\n"+(ex.InnerException==null?"":ex.InnerException.Message),"瓦音盒");
        }
    }
    void Build(){
        using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream("Main.xaml"))ui=(Window)XamlReader.Load(s);
        ui.SourceInitialized+=(s,e)=>{try{int dark=1;DwmSetWindowAttribute(new WindowInteropHelper(ui).Handle,20,ref dark,sizeof(int));}catch{}};
        if(!dry){
            var area=SystemParameters.WorkArea;
            double scale=Math.Min(1,Math.Min((area.Width-24)/1044,(area.Height-32)/722));
            ui.Width=1044*scale;ui.Height=722*scale;
            try{cfg.Load();}catch{cfg.AutoMix=cfg.AutoPlay=false;Note("配置未能完整加载，请检查偏好设置");}
        }
        sound.Settings=cfg;sound.Info=Note;sound.Change=Changed;sound.IsDry=dry;
        sound.Mix.Fault=msg=>{if(!closing)ui.Dispatcher.BeginInvoke(new Action(()=>{Note(msg);RadioStatus();}));};
        sound.Mix.LocalId=cfg.OutputId;
        Btn("Output").Click+=(s,e)=>ShowOutput();
        OutputBadge();
        Btn("TeamBtn").Click+=(s,e)=>ShowTeam();
        Btn("Count").Click+=(s,e)=>ShowCountdown();
        SetCountBadge();
        Btn("Songs").Click+=(s,e)=>ShowSongs();
        Toggle("Shuffle").Click+=(s,e)=>{
            var t=cfg.Tracks[selected];t.Shuffle=Toggle("Shuffle").IsChecked==true;
            if(!t.Hot)t.ChartMode(0,true);
            Select(selected);SaveSoon();if(watch!=null)sound.WarmOne(selected);
        };
        for(int i=0;i<12;i++)Pad(i);
        SliderOf("Volume").Value=cfg.Master*100;
        Toggle("Fast").IsChecked=cfg.Fast;
        Toggle("Finish").IsChecked=cfg.Finish;
        Toggle("Finish").Click+=(s,e)=>{cfg.Finish=Toggle("Finish").IsChecked==true;SaveSoon();};
        SetMode();SetLabels();Select(0);
        SliderOf("Volume").ValueChanged+=(s,e)=>{cfg.Master=e.NewValue/100;SetLabels();SaveSoon();};
        SliderOf("Gain").ValueChanged+=(s,e)=>{if(sync)return;cfg.Tracks[selected].Gain=e.NewValue/100;SetLabels();SaveSoon();};
        Toggle("Fast").Click+=(s,e)=>{cfg.Fast=Toggle("Fast").IsChecked==true;if(watch!=null)watch.Fast=cfg.Fast;SetMode();SaveSoon();};
        Toggle("Enabled").Click+=(s,e)=>{
            cfg.Tracks[selected].Enabled=Toggle("Enabled").IsChecked==true;
            if(!cfg.Tracks[selected].Enabled && sound.Active==selected)sound.End(false);
            Refresh();SaveSoon();
        };
        foreach(string x in new[]{"Offset","Duration"}){
            Box(x).LostKeyboardFocus+=(s,e)=>Commit();
            Box(x).KeyDown+=(s,e)=>{if(e.Key==Key.Enter){Commit();Keyboard.ClearFocus();}};
        }
        Btn("Start").Click+=(s,e)=>Switch();
        Btn("Stop").Click+=(s,e)=>{StopDemo();sound.End(true);};
        Btn("Demo").Click+=(s,e)=>{if(demo>=0){StopDemo();sound.End(false);}else{Commit();sound.End(true);sound.IsDemo=true;sound.PrimeDemo();demo=0;demoAt=DateTime.UtcNow.AddMilliseconds(360);Btn("Demo").Content="■　结束试听";}};
        Btn("Preview").Click+=(s,e)=>{Commit();StopDemo();if(sound.Active==selected || sound.Busy)sound.End(true);else sound.Cue(selected,true);};
        Btn("Default").Click+=(s,e)=>{StopDemo();sound.End(true);cfg.Tracks[selected].Reset();Select(selected);SaveSoon();};
        Btn("Browse").Click+=(s,e)=>{
            var d=new OpenFileDialog{Title="选择本地配乐",Filter="本地音乐|*.mp3;*.wav;*.m4a;*.wma;*.aac",CheckFileExists=true,Multiselect=false};
            if(d.ShowDialog(ui)==true)Import(d.FileName);
        };
        ui.AllowDrop=true;
        ui.Drop+=(s,e)=>{var f=e.Data.GetData(DataFormats.FileDrop) as string[];if(f!=null && f.Length>0)Import(f[0]);};
        ui.Closing+=(s,e)=>{closing=true;timer.Stop();if(watch!=null)watch.Stop();sound.End(true);sound.Dispose();Commit();if(dirty)Save();};
        timer.Tick+=(s,e)=>Tick();if(!dry)timer.Start();
    }
    void Import(string file){
        if(!Settings.LocalAudio(file)){Note("请选择本地 MP3、WAV 或 M4A 音频");return;}
        StopDemo();sound.End(true);var t=cfg.Tracks[selected];
        t.FilePath=file;t.Offset=0;t.Duration=30;t.Enabled=true;
        Select(selected);SaveSoon();Note("已选择 "+t.Song+"，可调整起播位置");
    }
    void SetLabels(){
        Label("VolLabel").Text=Math.Round(cfg.Master*100)+"%";
        Label("GainLabel").Text=Math.Round(cfg.Tracks[selected].Gain*100)+"%";
    }
    void SetMode(){Label("Mode").Text=cfg.Fast?"两次击杀间隔超过 10 秒重新计数":"同回合累计，阵亡后重新计数";}
    void Note(string text){noticeUntil=DateTime.UtcNow.AddSeconds(5);Label("History").Text=text;Label("History").ToolTip=text;}
    void SaveSoon(){dirty=true;saveAt=DateTime.UtcNow.AddMilliseconds(540);}
    void Save(){dirty=false;if(dry)return;try{cfg.Save();}catch{Note("设置未保存，请确认程序目录可写");}}
    void Commit(){
        if(sync)return;
        var t=cfg.Tracks[selected];
        double offset,dur;
        if(!Double.TryParse(Box("Offset").Text.Trim().Replace('。','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out offset)
        ||!Double.TryParse(Box("Duration").Text.Trim().Replace('。','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out dur) || dur<=0 || offset<0){
            Note("起播位置和时长应为秒数，已恢复上次设置");Fields();return;
        }
        offset=Settings.Clamp(offset,t.MaxStart);t.Offset=offset;
        dur=Math.Max(.35,Settings.Clamp(dur,t.MaxLength));
        t.Duration=dur;SaveSoon();
        Fields();
    }
    void Fields(){
        var t=cfg.Tracks[selected];
        Box("Offset").Text=t.Offset.ToString("0.###",CultureInfo.InvariantCulture);
        Box("Duration").Text=t.Duration.ToString("0.###",CultureInfo.InvariantCulture);
        Label("Origin").Text=t.Hot?t.Item.Chart+"   ·   "+t.Item.Artist:(t.Custom?"本地音乐":"内置配乐")+"   /   "+t.Limit.ToString("0.##")+" s";
        Label("Origin").ToolTip=Label("Origin").Text;
    }
    void Pad(int i){
        Button b=new Button{Margin=new Thickness(5),Padding=new Thickness(14,12,13,12),BorderThickness=new Thickness(1),HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch};
        var g=new Grid();
        var code=new TextBlock{Text=Track.Badges[i],FontFamily=new FontFamily("Segoe UI"),FontWeight=FontWeights.Bold,FontStyle=FontStyles.Italic,FontSize=16,Foreground=ColorOf(Accent(i)),VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(0,-1,0,0)};
        var name=new TextBlock{Text=Track.Titles[i],FontWeight=FontWeights.SemiBold,FontSize=16,Margin=new Thickness(35,0,0,0),VerticalAlignment=VerticalAlignment.Top};
        lights[i]=new Ellipse{Height=6,Width=6,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(0,9,1,0),HorizontalAlignment=HorizontalAlignment.Right};
        padSongs[i]=new TextBlock{FontSize=13,VerticalAlignment=VerticalAlignment.Bottom,Foreground=ColorOf("#A9B1BD"),TextTrimming=TextTrimming.CharacterEllipsis,Margin=new Thickness(0,0,0,2),MaxWidth=145,HorizontalAlignment=HorizontalAlignment.Left};
        g.Children.Add(name);g.Children.Add(code);g.Children.Add(lights[i]);g.Children.Add(padSongs[i]);
        b.Content=g;b.Click+=(s,e)=>{Commit();Select(i);};
        pads[i]=b;Get<UniformGrid>("Pads").Children.Add(b);
    }
    void Refresh(){
        for(int i=0;i<12;i++){
            var t=cfg.Tracks[i];bool sel=i==selected;
            padSongs[i].Text=t.Enabled?(t.Hot && t.Shuffle?"5 首   ·   "+t.Song:t.Song):"已关闭";
            pads[i].ToolTip=Track.Titles[i]+"  ·  "+t.Song;
            lights[i].Fill=ColorOf(sound.Active==i?Accent(i):t.Enabled?"#78948E":"#4C5262");
            pads[i].Background=ColorOf(sel?"#32"+Accent(i).Substring(1):"#1C1F26");
            pads[i].BorderBrush=ColorOf(sel||sound.Active==i?Accent(i):"#292D35");
            pads[i].Opacity=t.Enabled||sel?1:.57;
        }
        Toggle("Enabled").Content=cfg.Tracks[selected].Enabled?"启用":"已关";
        Get<SPath>("Triangle").Data=Geometry.Parse(sound.Active==selected?"M 0,1 H 14 V 15 H 0 Z":"M 1,1 L 1,17 L 14,9 Z");
    }
    void Select(int i){
        selected=i;sync=true;
        var t=cfg.Tracks[i];Label("Sel").Text=Track.Titles[i];Label("Song").Text=t.Song;
        Label("Song").ToolTip=t.Hot?t.Item.Card:t.Custom?t.FilePath:"内置曲目 · "+t.Song;
        Toggle("Shuffle").IsChecked=t.Hot && t.Shuffle;
        Label("Rotation").Text=t.Hot?(t.Shuffle?"每轮 5 首不重复":"固定当前歌曲"):"开启可恢复热歌";
        Toggle("Enabled").IsChecked=t.Enabled;SliderOf("Gain").Value=t.Gain*100;SetLabels();Fields();
        Label("Help").Text=i<=4?"同一回合连续击杀会逐级换曲。后一次击杀响起时，前一段会快速淡出。":
            i==5?"仅在识别到本人阵亡时播放，同时清空连杀计数。":
            i==6?"单独的暖场曲，默认关闭。关闭后，剩 15 秒淡出和开局倒计时仍然有效。":
            i==7?"识别到对方最后一人出局时切歌，胜利横幅兜底。购买阶段剩 15 秒时淡出。":
            i==8?"确认失利横幅后切换配乐。购买阶段剩 15 秒时淡出。":
            "在画面中央识别整局结算大字。结算配乐优先于回合配乐，同一画面只播放一次。";
        if(t.Hot && (i<6 || i>8))Label("Help").Text=t.Shuffle?"购买阶段剩 15 秒时，耳机和队伍配乐一起淡出。起点和时长只改当前曲目。":"购买阶段剩 15 秒时配乐淡出。开启随机轮播可恢复本组 5 首音乐。";
        Get<Border>("Art").Background=new LinearGradientBrush((Color)ColorConverter.ConvertFromString(i<=4?"#653642":i==5||i==8||i==10?"#4A3A68":i==6||i==11?"#604932":"#204D4A"),Color.FromRgb(34,37,47),25);
        Wave(t);Refresh();sync=false;
    }
    void Wave(Track t){
        var area=Get<Canvas>("Wave");area.Children.Clear();
        int n=68;double[] a=new double[n];
        // Read the RMS envelope only for our known PCM format. For other audio show a decorative pattern.
        if(!t.Hot && !t.Custom && File.Exists(t.Original)){
            try{
                using(var f=File.OpenRead(t.Original))using(var b=new BinaryReader(f)){
                    int step=(int)((f.Length-44)/n);
                    for(int i=0;i<n;i++)for(int k=0;k<120;k++){
                        f.Position=44+((i*step+k*step/120)/4)*4;
                        double sample=b.ReadInt16()/32768.0;a[i]+=sample*sample;
                    }
                }
            }catch{}
        }
        var r=new Random(100+t.Id);double peak=a.Max();
        for(int i=0;i<n;i++){
            double h=peak>0?3+41*Math.Pow(a[i]/peak,.40):4+r.Next(8,39)*(.7+.3*Math.Sin(.46*i));
            var bar=new System.Windows.Shapes.Rectangle{RadiusX=1.4,RadiusY=1.4,Width=2.5,Height=h,Fill=ColorOf(Accent(t.Id))};
            Canvas.SetLeft(bar,i*4);Canvas.SetTop(bar,(48-h)/2);area.Children.Add(bar);
        }
    }
    void Notify(Watch sender,Action act){
        if(closing)return;
        ui.Dispatcher.BeginInvoke(new Action(()=>{if(!closing && watch==sender)act();}));
    }
    void Switch(){
        StopDemo();sound.End(true);
        if(watch!=null){
            watch.Stop();watch=null;active=false;sound.Mix.Live(false);sound.Armed=false;
            SetStatus("自动配乐未开启",false);
            Btn("Start").Content="开始自动配乐";
            Btn("Start").Background=ColorOf("#FF7179");
            Label("Now").Text="准备就绪";noticeUntil=DateTime.MinValue;return;
        }
        Commit();
        lastGame="";log.Clear();noticeUntil=DateTime.MinValue;
        Watch x=new Watch{Fast=cfg.Fast,CountMode=cfg.CountMode};
        watch=x;sound.Armed=true;CheckOutput();sound.Warm();
        x.Cue=id=>Notify(x,()=>{
            if(!active)return;StopDemo();
            if(log.Count>=4)log.Dequeue();log.Enqueue(Track.Titles[id]);
            Label("History").Text=DateTime.Now.ToString("HH:mm:ss")+"    "+string.Join("  ›  ",log);
            noticeUntil=DateTime.UtcNow.AddHours(1);
            sound.Cue(id,false);
        });
        x.Fade=()=>Notify(x,()=>{
            if(!active || demo>=0)return;
            if(sound.FadeForBuy())Note("购买阶段剩约 15 秒  ·  配乐淡出，麦克风保持原状态");
        });
        x.Count=seconds=>Notify(x,()=>{
            if(!active || cfg.CountMode==0)return;
            StopDemo();
            if(log.Count>=4)log.Dequeue();log.Enqueue("开局倒计时");
            sound.Countdown(seconds,false);
        });
        x.State=(msg,on)=>Notify(x,()=>{
            if(on || !msg.StartsWith("等待"))lastGame=msg;
            if(active && !on && demo<0)sound.End(true);
            if(active!=on)sound.Mix.Live(on);active=on;SetStatus(msg,on);noticeUntil=DateTime.MinValue;
            if(sound.Active<0)Label("Now").Text=on?"等待对局事件":"等待游戏画面";
        });
        Btn("Start").Content="关闭自动配乐";
        Btn("Start").Background=ColorOf("#8DE4CB");
        SetStatus("正在启动",false);x.Start();
    }
    void SetStatus(string text,bool on){
        Label("Status").Text=text;Label("Status").ToolTip=text;
        Get<Ellipse>("Lamp").Fill=ColorOf(on?"#87E7C7":watch==null?"#818996":"#F3C385");
    }
    void StopDemo(){demo=-1;sound.IsDemo=false;Btn("Demo").Content="▷　试听连杀";}
    void Changed(int id){
        Get<SPath>("Bars").Stroke=ColorOf(id<0?"#ADB4BF":Accent(id));
        Label("Now").Text=id<0?(watch==null?"准备就绪":active?"等待对局事件":"等待游戏画面"):
          (demo>=0?"试听   /   ":"")+Track.Titles[id]+"   ·   "+sound.Current;
        Refresh();
    }
    void Tick(){
        var now=DateTime.UtcNow;
        if(dirty && now>=saveAt)Save();
        if(!dry && now>=audioPoll){audioPoll=now.AddMilliseconds(1250);sound.Mix.MonitorLocal();OutputBadge();MaintainTeam(false);}
        if(sound.Active==12)Label("Now").Text="开局倒计时   /   "+Math.Max(1,(int)Math.Ceiling((1-sound.Progress)*sound.CountDuration))+" 秒   ·   "+sound.Current;
        else if(sound.Active>=0){
            string title=(demo>=0?"试听   /   ":"")+Track.Titles[sound.Active]+"   ·   "+sound.Current;
            Label("Now").Text=title+"     "+(int)(sound.Progress*sound.CountDuration)+" / "+sound.CountDuration.ToString("0.#")+" 秒";
            Label("Now").ToolTip=Label("Now").Text;
        }
        if(demo>=0 && now>=demoAt && !sound.Running){
            if(demo>5)StopDemo();
            else{
                int id=demo==5?7:demo;
                sound.Cue(id,true);
                demoAt=now.AddMilliseconds(120);demo++;
            }
        }
        if(watch!=null && !watch.Run){string last=Label("Status").Text;Switch();Note(last);}
        if(now>noticeUntil){
            string info=lastGame==""?"请最小化此窗口，切回无畏契约":"上次画面   /   "+lastGame.Replace("正在识别游戏画面","成功读取");
            if(log.Count>0)info=String.Join("  ›  ",log)+"    ·    "+lastGame.Replace("正在识别游戏画面","读取成功");
            Label("History").Text=watch==null?"开启自动配乐后，切回游戏即可":active?(sound.Mix.Ready?(sound.Mix.SourceMissing(cfg.Microphone)?"麦克风未连接，队伍暂时只传音乐":"队伍混音已开  ·  按住全队语音键分享"):teamWanted?"正在重连队伍混音":"正在匹配本人事件   ·   只在本机播放"):info;
            Label("History").ToolTip=Label("History").Text;
            noticeUntil=now.AddSeconds(1);
        }
        sound.Tick();
        if(watch!=null){
            Label("Loaded").Text="已预载 "+sound.Loaded+" / "+cfg.Tracks.Count(t=>t.Enabled)+" 组   ·   "+(sound.Mix.Ready?"队伍混音":"耳机播放");
            if(cfg.Radio && cfg.CountMode>0)Label("Loaded").Text+=sound.RadioReady?"   ·   倒数就绪":sound.RadioFailed?"   ·   倒数加载失败":"   ·   倒数加载中";
        }
        else Label("Loaded").Text="网易云副歌  ·  每组 5 首";
        Get<Border>("Progress").Width=1024*sound.Progress;
    }
    void Test(string target){
        var result=new StringBuilder();
        var view=(FrameworkElement)ui.Content;
        view.Measure(new Size(1024,676));view.Arrange(new Rect(0,0,1024,676));view.UpdateLayout();
        var render=new RenderTargetBitmap(1024,676,96,96,PixelFormats.Pbgra32);render.Render(view);
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(render));
        using(var f=File.Create(Path.Combine(target,"preview.png")))png.Save(f);
        targetDir=target;ShowSongs();ShowTeam();ShowCountdown();ShowOutput();
        if(!cfg.AutoMix || !cfg.AutoPlay || cfg.Tracks[6].Enabled || Math.Abs(cfg.Master-.18)>.001 || Math.Abs(cfg.SendLevel-.28)>.001)throw new Exception("startup settings");
        result.AppendLine("Headphones 18%, team 28%, buy warmup off OK");
        if(sound.Mix.Ready || cfg.CountMode!=1 || !cfg.Radio || !cfg.Finish)throw new Exception("default voice/timer unsafe");
        for(int index=0;index<5;index++){
            cfg.CountIndex=index;var c=sound.LoadCount();
            if(c.Seconds<9.97||c.Seconds>10.01||c.Samples.Max(f=>Math.Abs(f))>.99)throw new Exception("count duration");
            for(int j=0;j<10;j++)if(c.Samples.Skip(j*96000).Take(90000).Max(f=>Math.Abs(f))<.05)throw new Exception("silent digit");
        }
        cfg.CountIndex=0;
        result.AppendLine("Default radio source and finish setting OK");
        result.AppendLine("Four panels, 5 countdown tracks x 10s and audio peaks OK");
        for(int i=0;i<12;i++){
            pads[i].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(selected!=i||!File.Exists(cfg.Tracks[i].Original))throw new Exception("pad "+i);
        }
        result.AppendLine("UI 12 pads, assets OK");
        var ids=new HashSet<long>();
        foreach(var t in cfg.Tracks){
            int originalIndex=t.Index;
            for(int n=0;n<t.Choices.Length;n++){
                t.Index=n;Select(t.Id);Commit();
                if(Math.Abs(t.Duration+t.Offset-t.Item.ChorusEnd)>.0001 || t.Duration<10 || Math.Abs(t.Limit-t.Duration)>.0001)
                    throw new Exception("per-song UI duration "+t.Item.Name);
            }
            t.Index=originalIndex;Select(t.Id);
            var rotate=new Rotation();int last=-1;
            for(int round=0;round<8;round++){
                var group=new HashSet<int>();
                for(int j=0;j<5;j++){int k=rotate.Peek(t,false);
                    if(k==last || !group.Add(k))throw new Exception("rotation");
                    last=k;ids.Add(t.Choices[k].Id);rotate.Pop(t);
                }
            }
        }
        if(ids.Count!=60)throw new Exception("catalog");
        result.AppendLine("60 distinct tracks and exact durations, 12 x 8 shuffle cycles OK");
        var temp=cfg.Tracks[11];Box("Duration").Text="3.2"; Box("Offset").Text="2"; Commit();
        if(temp.Duration!=3.2 || temp.Offset!=2)throw new Exception("edit");
        Btn("Default").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));if(temp.Duration!=Track.Times[11])throw new Exception("reset");
        result.AppendLine("Edit + restore OK");
        string file=Path.Combine(target,"settings-check.xml");
        var testPrefs=new Settings();testPrefs.Tracks[3].FilePath=cfg.Tracks[1].Original;
        testPrefs.Tracks[3].Offset=.56;testPrefs.Tracks[1].Enabled=false;testPrefs.Fast=true;
        testPrefs.CountIndex=3;testPrefs.CountMode=2;testPrefs.Finish=false;testPrefs.AutoMix=testPrefs.AutoPlay=false;
        double old=testPrefs.Tracks[2].Duration;
        testPrefs.Tracks[2].ChartMode(2,false);testPrefs.Tracks[2].Duration=27.123;
        testPrefs.Tracks[2].ChartMode(0,true);testPrefs.Save(file);
        var readback=new Settings();readback.Load(file);
        if(readback.Tracks[3].FilePath!=cfg.Tracks[1].Original || Math.Abs(readback.Tracks[3].Offset-.56)>.0001 ||readback.Tracks[1].Enabled||!readback.Fast||readback.CountIndex!=3||readback.CountMode!=2)throw new Exception("preferences");
        if(readback.AutoMix || readback.AutoPlay || readback.Finish || readback.Tracks[2].Choices[2].Duration!=27.123 || readback.Tracks[2].Duration!=old)
            throw new Exception("per-song duration persistence");
        var legacy=System.Xml.Linq.XElement.Load(file);
        foreach(var song in legacy.Elements("song")){
            song.SetAttributeValue("length",6);
            foreach(var h in song.Elements("cue"))h.Attribute("length").Remove();
        }
        legacy.Attribute("autoMix").Remove();legacy.Attribute("autoPlay").Remove();legacy.Save(file);
        var migrated=new Settings();migrated.Load(file);
        if(!migrated.AutoMix || !migrated.AutoPlay)throw new Exception("legacy startup migration");
        result.AppendLine("Boot switches, opt-out round trip and legacy defaults OK");
        if(migrated.Tracks[2].Duration!=old || migrated.Tracks[2].Choices[2].Duration<10)throw new Exception("legacy group duration");
        result.AppendLine("Per-song persistence, local settings and removal of legacy 6s limit OK");
        foreach(int id in new[]{0,1,7}){cfg.Tracks[id].Shuffle=false;cfg.Tracks[id].Reset();}
        cfg.Master=0;Select(0);
        sound.Countdown(7,true);
        if(sound.Active!=12||sound.Mix.Team.Meter>0||sound.FadeForBuy()||sound.Active!=12)throw new Exception("countdown monitor");
        sound.Cue(0,true);sound.End(true);
        result.AppendLine("Late countdown and monitor isolation OK");
        sound.PrimeDemo();
        int phase=0;var start=DateTime.UtcNow;var comboAt=start;
        var loop=new DispatcherFrame();
        var testTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(24)};
        testTimer.Tick+=(s,e)=>{
            Tick();
            if((DateTime.UtcNow-start).TotalSeconds>12){result.AppendLine("Timed out at "+phase+" "+Label("History").Text);loop.Continue=false;return;}
            if(phase==0){sound.Cue(0,true);phase++;}
            if(phase==1 && sound.Progress>.08){result.AppendLine("Playback began");sound.Cue(1,false);phase++;}
            if(phase==2 && sound.Active==1 && sound.Progress>.05){result.AppendLine("Combo change OK");comboAt=DateTime.UtcNow;sound.Cue(7,false);sound.Cue(6,false);phase++;}
            if(phase==3 && sound.Active==7 && sound.Progress>.025){if((DateTime.UtcNow-comboAt).TotalSeconds>.85){result.AppendLine("late round cue");loop.Continue=false;return;}
                sound.Cue(1,false);
                if(sound.Active!=7 || sound.Busy)throw new Exception("delayed kill interrupted round");
                result.AppendLine("Round took priority immediately, no late kill or warmup replay OK");sound.End(true);phase++;}
            if(phase==4 && sound.Active<0){result.AppendLine("Selftest skips live game screen");phase=6;loop.Continue=false;}

        };
        testTimer.Start();Dispatcher.PushFrame(loop);testTimer.Stop();
        if(watch!=null)watch.Stop();
        sound.End(true);File.WriteAllText(Path.Combine(target,"smoke.txt"),result.ToString());
        sound.Dispose();if(phase!=6)Environment.ExitCode=4;
    }
}
}
