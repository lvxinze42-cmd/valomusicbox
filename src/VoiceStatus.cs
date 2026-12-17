using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows.Threading;
using NAudio.CoreAudioApi;

namespace Echo {
class VoiceStatus {
    static HashSet<int> Find(params string[] names){
        var result=new HashSet<int>();
        foreach(var n in names)foreach(var proc in Process.GetProcessesByName(n))using(proc)result.Add(proc.Id);
        return result;
    }
    public bool Output,Cable,Mic,InGame,MixOpen,GameOpen;
    public string GameInput="",Phones="",MicName="";
    public static VoiceStatus Snapshot(){
        var r=new VoiceStatus();
        var game=Find("VALORANT-Win64-Shipping","VALORANT");
        var app=Find("瓦音盒");
        r.MixOpen=app.Count>0;r.GameOpen=game.Count>0;
        using(var mm=new MMDeviceEnumerator()){
            foreach(var flow in new[]{DataFlow.Render,DataFlow.Capture}){
                foreach(var d in mm.EnumerateAudioEndPoints(flow,DeviceState.Active)){
                    using(d)try{
                        var sessions=d.AudioSessionManager.Sessions;
                        for(int i=0;i<sessions.Count;++i){
                            using(var s=sessions[i]){
                                int p=(int)s.GetProcessID;
                                if((!game.Contains(p) && !app.Contains(p)) || s.State.ToString()!="AudioSessionStateActive")continue;
                                var label=d.FriendlyName;
                                bool ok=!s.SimpleAudioVolume.Mute && s.SimpleAudioVolume.Volume>.001 && !d.AudioEndpointVolume.Mute && d.AudioEndpointVolume.MasterVolumeLevelScalar>.001;
                                if(game.Contains(p)){
                                    if(flow==DataFlow.Capture){
                                        bool link=ok && Mixer.IsOutput(label);
                                        if(!r.InGame)r.GameInput=label+(ok?"":"（静音）");
                                        r.InGame|=link;
                                    }
                                }else if(flow==DataFlow.Render){
                                    if(Mixer.IsInput(label))r.Cable|=ok;
                                    else if(!Mixer.IsCable(label)){r.Output|=ok;r.Phones=label;}
                                }else if(!Mixer.IsCable(label)){
                                    r.Mic|=ok;r.MicName=label;
                                }
                            }
                        }
                    }catch{}
                }
            }
        }
        return r;
    }
    static SolidColorBrush Ink(string s){return (SolidColorBrush)new BrushConverter().ConvertFromString(s);}
    static TextBlock Row(StackPanel p,int size,string color,string txt,int top){
        var t=new TextBlock{FontSize=size,Foreground=Ink(color),Text=txt,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,top,0,0),LineHeight=size*1.58};
        p.Children.Add(t);return t;
    }
    [STAThread]static int Main(string[] args){
        bool check=args.Contains("--check");
        var root=new StackPanel{Margin=new Thickness(26,22,26,23)};
        var win=new Window{Title="瓦音盒  ·  语音通道检查",Background=Ink("#13171D"),Width=565,SizeToContent=SizeToContent.Height,ResizeMode=ResizeMode.CanMinimize,WindowStartupLocation=WindowStartupLocation.CenterScreen,Content=root,FontFamily=new FontFamily("Microsoft YaHei UI")};
        Row(root,14,"#A5B2BD","瓦音盒   /   队伍语音",0);
        var heading=Row(root,23,"#F3F5F8","正在检查",6);heading.FontWeight=FontWeights.SemiBold;
        var box=new StackPanel();
        root.Children.Add(new Border{Background=Ink("#1E252D"),Padding=new Thickness(14,8,14,14),CornerRadius=new CornerRadius(9),Margin=new Thickness(0,15,0,0),Child=box});
        var rows=new[]{Row(box,14,"#C1C7CE","",7),Row(box,14,"#C1C7CE","",7),Row(box,14,"#C1C7CE","",7),Row(box,14,"#C1C7CE","",7)};
        var tip=Row(root,14,"#D3DAE1","",14);
        Row(root,12,"#99A6B6","每 2 秒查看一次 Windows 音频通道。只查设备状态，不录音、不按键。\n切出游戏时麦克风会暂停。通道接通后，仍需按住队伍发言键。",12);
        int status=0;
        Action refresh=()=>{
            try{
                var r=Snapshot();
                var ok=new[]{r.Output,r.Cable,r.Mic,r.InGame};
                string[] label={"耳机播放","队伍混音","本机话筒","游戏输入"};
                string[] val={r.Phones==""?"等待本机播放设备":r.Phones,r.Cable?"CABLE Input 已接通":"检查瓦音盒右上角的队伍混音",r.MicName==""?"等待前台游戏或已选仅传音乐":r.MicName,r.GameInput==""?"尚未检测到游戏使用的话筒":r.GameInput};
                for(int i=0;i<4;i++){
                    rows[i].Foreground=Ink(ok[i]?"#94E5CD":"#F9C587");
                    rows[i].Text=(ok[i]?"●   ":"○   ")+label[i]+"      "+val[i];
                }
                bool ready=r.Cable&&r.InGame;
                heading.Text=!r.MixOpen?"请先打开瓦音盒":!r.GameOpen?"等待无畏契约启动":!r.Cable?"队伍混音尚未连接":!r.InGame?"游戏还未接入混音":"游戏已接入混音";
                tip.Text=ready?"音乐已接至游戏语音输入。是否传给队友取决于游戏语音设置和发言键，检查器无法确认对方听感。":"在「设置 → 音频 → 语音聊天」里选 CABLE Output。若已为游戏配置了独立输入，可切换为默认系统设备或默认通信设备。输出保留耳机。";
            }catch{heading.Text="无法读取设备状态";tip.Text="请检查 Windows 音频设备，稍后再试。";status=2;}
        };
        refresh();
        if(check){
            string path=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"route-status.txt");
            System.IO.File.WriteAllLines(path,new[]{heading.Text}.Concat(rows.Select(x=>x.Text)));
            return status;
        }
        var tick=new DispatcherTimer{Interval=TimeSpan.FromSeconds(2)};
        tick.Tick+=(s,e)=>refresh();tick.Start();win.ShowDialog();tick.Stop();
        return 0;
    }
}
}
