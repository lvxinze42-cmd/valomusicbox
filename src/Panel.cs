using System;
using System.Linq;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using System.Collections.Generic;
using NAudio.CoreAudioApi;

namespace Echo{
partial class App{
    Window panel;
    Window Dialog(string title,int height,out StackPanel body){
        var win=new Window{Owner=dry?null:ui,Title=title,Width=568,Height=height,MinWidth=470,MinHeight=410,MaxHeight=Math.Max(420,SystemParameters.WorkArea.Height-20),
            WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=ColorOf("#171A20"),Foreground=ColorOf("#F1F3F6"),
            FontFamily=ui.FontFamily,FontSize=14};
        win.Resources.MergedDictionaries.Add(ui.Resources);
        body=new StackPanel{Margin=new Thickness(22,19,22,18)};
        win.Content=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Content=body,Background=win.Background};
        panel=win;
        win.Closed+=(s,e)=>panel=null;
        win.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape)win.Close();};
        return win;
    }
    TextBlock Text(string s,int size,string color){
        return new TextBlock{Text=s,Foreground=ColorOf(color),FontSize=size,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center,LineHeight=size+7};
    }
    Button Small(string text,int w){
        return new Button{Width=w,Height=35,Content=text,Padding=new Thickness(4),VerticalAlignment=VerticalAlignment.Center};
    }
    Grid Line(Panel panel,string text,FrameworkElement right){
        var g=new Grid{Margin=new Thickness(0,8,0,8)};
        g.Children.Add(Text(text,15,"#DEE2EB"));
        right.HorizontalAlignment=HorizontalAlignment.Right;g.Children.Add(right);panel.Children.Add(g);return g;
    }
    string targetDir;
    void Display(Window win,string name){
        if(!dry){win.ShowDialog();return;}
        var root=(FrameworkElement)win.Content;
        var size=new Size(550,win.Height-40);root.Measure(size);root.Arrange(new Rect(size));root.UpdateLayout();
        var bitmap=new System.Windows.Media.Imaging.RenderTargetBitmap(550,(int)size.Height,96,96,PixelFormats.Pbgra32);
        bitmap.Render(root);
        var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using(var dst=File.Create(Path.Combine(targetDir,name+".png")))encoder.Save(dst);
        win.Close();
    }
    void ShowSongs(){
        Commit();StopDemo();sound.End(true);
        int i=selected;Track t=cfg.Tracks[i];StackPanel body;
        var win=Dialog(Track.Titles[i]+"  ·  网易云副歌",612,out body);
        var shuffle=Small("随机播放这 5 首",153);shuffle.Foreground=ColorOf("#8FE1C7");
        Line(body,Track.Titles[i]+"   /   5 首副歌",shuffle);
        var desc=Text("每首独立计时。点「固定」可改起点和时长，试听只在本机播放。",13,"#B7BECE");
        desc.Margin=new Thickness(0,0,0,12);body.Children.Add(desc);
        Action<int,bool> choose=(index,rotate)=>{
            sound.End(true);t.ChartMode(index,rotate);t.Enabled=true;
            Select(i);SaveSoon();if(watch!=null)sound.WarmOne(i);win.Close();
        };
        shuffle.Click+=(s,e)=>choose(0,true);
        foreach(var pos in Enumerable.Range(0,t.Choices.Length)){
            int idx=pos;Hit h=t.Choices[idx];
            var card=new Border{Background=ColorOf(t.Hot && t.Index==idx?"#393037":"#22262E"),CornerRadius=new CornerRadius(9),Margin=new Thickness(0,3,0,4),Padding=new Thickness(14,9,10,10)};
            var grid=new Grid{Height=51};
            var lines=new StackPanel{Margin=new Thickness(0,0,145,0),VerticalAlignment=VerticalAlignment.Center};
            var name=Text(h.Name,15,"#F5F6F9");name.TextWrapping=TextWrapping.NoWrap;name.TextTrimming=TextTrimming.CharacterEllipsis;name.FontWeight=FontWeights.SemiBold;name.ToolTip=h.Card+"  ·  "+h.Chart;
            var detail=Text(Hit.Stamp(h.Cue)+"   ·   "+h.Duration.ToString("0.###")+" 秒   ·   "+h.Artist,12,"#ACB5C4");detail.TextWrapping=TextWrapping.NoWrap;detail.TextTrimming=TextTrimming.CharacterEllipsis;detail.ToolTip=h.Card+"\n网易云标记  "+Hit.Stamp(h.Original)+" – "+Hit.Stamp(h.ChorusEnd)+"\n当前播放  "+Hit.Stamp(h.Cue)+" – "+Hit.Stamp(h.Cue+h.Duration);
            lines.Children.Add(name);lines.Children.Add(detail);grid.Children.Add(lines);
            var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
            var listen=Small("试听",59);var fixedBtn=Small(t.Hot && !t.Shuffle && t.Index==idx?"已固定":"固定",63);
            fixedBtn.Background=ColorOf("#403137");fixedBtn.Foreground=ColorOf("#FF959A");fixedBtn.Margin=new Thickness(7,0,0,0);
            listen.Click+=(s,e)=>{
                sound.End(true);int old=t.Index;string local=t.FilePath;bool chart=t.Chart;
                try{t.Index=idx;t.FilePath="";t.Chart=true;
                    sound.Cue(i,true);desc.Text="本机试听   ·   "+h.Name+"   /   "+h.Duration.ToString("0.###")+" 秒";
                }finally{t.Index=old;t.FilePath=local;t.Chart=chart;}
            };
            fixedBtn.Click+=(s,e)=>choose(idx,false);
            buttons.Children.Add(listen);buttons.Children.Add(fixedBtn);grid.Children.Add(buttons);
            card.Child=grid;body.Children.Add(card);
        }
        var stop=Small("停止试听",100);stop.Click+=(s,e)=>{sound.End(true);desc.Text="已停止试听";};
        var bottom=Line(body,"本机试听",stop);
        var restore=Small("还原本组副歌时间",152);restore.HorizontalAlignment=HorizontalAlignment.Right;restore.Margin=new Thickness(0,0,113,0);
        restore.Click+=(s,e)=>{
            sound.End(true);
            foreach(var entry in t.Choices){entry.Cue=entry.Original;entry.Duration=Math.Round(entry.ChorusEnd-entry.Original,3);}
            Select(i);SaveSoon();if(watch!=null)sound.WarmOne(i);win.Close();
        };
        bottom.Children.Add(restore);
        win.Closed+=(s,e)=>{sound.End(true);Refresh();};
        Display(win,"songs");
    }
    void SetCountBadge(){
        Btn("Count").Content=cfg.CountMode==0?"开局倒计时　关":cfg.CountMode==1?"开局倒计时　10s":"每回合倒数　10s";
        Btn("Count").Foreground=ColorOf(cfg.CountMode==0?"#A8ABB3":"#99F1D4");
        Btn("Count").ToolTip=cfg.CountName;
        if(watch!=null)watch.CountMode=cfg.CountMode;
    }
    void ShowCountdown(){
        Commit();StopDemo();sound.End(true);
        StackPanel body;var win=Dialog("开局倒计时",600,out body);
        var head=Text("开局倒计时",21,"#F1F5F8");head.FontWeight=FontWeights.Bold;body.Children.Add(head);
        var sub=Text("每回合购买阶段剩 15 秒时配乐淡出，剩 10 秒时按下方设置倒数。",14,"#AEBBCC");
        sub.Margin=new Thickness(0,6,0,14);body.Children.Add(sub);
        var band=new System.Windows.Controls.Primitives.UniformGrid{Columns=10};
        for(int i=0;i<10;i++){
            var digit=Text((10-i).ToString(),19,i<7?"#90E8D1":"#FF888C");digit.FontWeight=FontWeights.Bold;digit.HorizontalAlignment=HorizontalAlignment.Center;
            band.Children.Add(new Border{Background=ColorOf(i<7?"#213731":"#3E292F"),Margin=new Thickness(2,0,2,0),CornerRadius=new CornerRadius(7),Height=48,Child=digit});
        }
        body.Children.Add(band);
        var mode=new ComboBox{Width=295,Height=34,VerticalContentAlignment=VerticalAlignment.Center,FontSize=14};
        foreach(string name in new[]{"关闭倒计时","每局首次识别到的购买阶段","每回合购买阶段"})mode.Items.Add(name);
        mode.SelectedIndex=cfg.CountMode;
        Line(body,"播放时机",mode).Margin=new Thickness(0,18,0,6);
        var type=new ComboBox{Width=295,Height=34,VerticalContentAlignment=VerticalAlignment.Center,FontSize=14};
        type.Items.Add("网易云  ·  生化倒计时 完整（纯倒数）");
        foreach(string name in Settings.Alarms)type.Items.Add(name);
        if(cfg.CountFile!="")type.Items.Add("本地  ·  "+System.IO.Path.GetFileName(cfg.CountFile));
        type.SelectedIndex=cfg.CountFile!=""?6:cfg.Radio?0:cfg.CountIndex+1;
        Line(body,"倒计时音源",type);
        var volume=new Slider{Width=282,Minimum=0,Maximum=100,Value=cfg.CountLevel*100};
        var label=(TextBlock)Line(body,"",volume).Children[0];
        var info=Text("",13,"#9CE9D6");info.Margin=new Thickness(0,4,0,11);body.Children.Add(info);
        var tip=Text("网易云纯倒数由清风幻愿上传，需联网。节目未标明官方来源。关闭纯倒数不影响 15 秒淡出。也可以选择内置音效，或导入有权使用的本地音频。",13,"#C3CCDC");tip.LineHeight=22;
        body.Children.Add(new Border{Background=ColorOf("#232830"),Padding=new Thickness(13,10,13,10),CornerRadius=new CornerRadius(10),Child=tip});
        var bar=new Grid{Margin=new Thickness(0,20,0,0)};
        var choose=Small("导入本地音频",122);choose.HorizontalAlignment=HorizontalAlignment.Left;
        var stop=Small("停止试听",96);stop.HorizontalAlignment=HorizontalAlignment.Right;stop.Margin=new Thickness(0,0,148,0);
        var play=Small("▶　试听倒数",138);play.Background=ColorOf("#FF777D");play.Foreground=ColorOf("#17191D");play.FontWeight=FontWeights.Bold;play.HorizontalAlignment=HorizontalAlignment.Right;
        bar.Children.Add(choose);bar.Children.Add(stop);bar.Children.Add(play);body.Children.Add(bar);
        var foot=Text("设置自动保存。试听仅在本机播放，不会开启队伍发言。",12,"#A4ADBD");foot.Margin=new Thickness(0,13,0,0);body.Children.Add(foot);
        int request=0;
        Action labels=()=>{label.Text="倒计时音量   "+Math.Round(cfg.CountLevel*100)+"%";info.Text=cfg.CountMode==0?"已关闭自动倒数，仍可试听":cfg.Radio?"清风幻愿   /   第 13 期   ·   9.9 秒   ·   网易云在线播放":cfg.CountName+(cfg.CountFile==""?"   ·   10 秒":"   ·   最多 10 秒");info.Foreground=ColorOf("#9CE9D6");};
        Action save=()=>{SetCountBadge();SaveSoon();labels();};
        mode.SelectionChanged+=(s,e)=>{request++;cfg.CountMode=mode.SelectedIndex;sound.End(true);save();
            if(watch!=null && cfg.Radio && cfg.CountMode>0)sound.WarmRadio();};
        string custom=cfg.CountFile;
        type.SelectionChanged+=(s,e)=>{
            if(type.SelectedIndex<0)return;
            request++;sound.End(true);
            if(type.SelectedIndex==6)cfg.CountFile=custom;
            else{cfg.CountFile="";cfg.CountIndex=type.SelectedIndex==0?5:type.SelectedIndex-1;}
            if(watch!=null && cfg.Radio && cfg.CountMode>0)sound.WarmRadio();
            save();
        };
        volume.ValueChanged+=(s,e)=>{cfg.CountLevel=e.NewValue/100;save();};
        choose.Click+=(s,e)=>{
            var dlg=new Microsoft.Win32.OpenFileDialog{Title="选择从 10 倒数到 1 的本地音频",Filter="音频|*.mp3;*.wav;*.m4a;*.wma;*.aac",Multiselect=false,CheckFileExists=true};
            if(dlg.ShowDialog(win)!=true)return;
            try{
                if(!Settings.LocalAudio(dlg.FileName))throw new IOException("请选择可播放的本地文件");
                var check=PlayerSource.Local("",dlg.FileName,0,10);
                if(check.Seconds<9.5)throw new IOException("请选择至少 9.5 秒的本地倒数音频");
                custom=dlg.FileName;
                if(type.Items.Count>6)type.Items.RemoveAt(6);
                type.Items.Add("本地  ·  "+System.IO.Path.GetFileName(custom));
                type.SelectedIndex=6;
            }catch(Exception ex){info.Text=ex.Message;info.Foreground=ColorOf("#FF999C");}
        };
        play.Click+=async(s,e)=>{
            int ticket=++request;
            try{
                if(cfg.Radio){
                    info.Text="正在预载网易云纯倒数…";
                    await sound.WarmRadio();
                    if(ticket!=request || !win.IsVisible || !cfg.Radio)return;
                }
                sound.LoadCount();sound.Countdown(10,true);
                if(sound.Active==12){info.Text="正在本机试听   ·   "+cfg.CountName;info.Foreground=ColorOf("#9CE9D6");}
                else info.Text="请检查音频输出设备";
            }
            catch(Exception ex){if(ticket==request){info.Text=cfg.Radio?"纯倒数暂时无法播放，请检查网络后重试":ex.Message;info.Foreground=ColorOf("#FF999C");}}
        };
        stop.Click+=(s,e)=>{request++;sound.End(true);labels();};
        win.Closed+=(s,e)=>{request++;sound.End(true);};
        labels();Display(win,"countdown");
    }
    bool teamWanted=false;
    DateTime nextTeamProbe=DateTime.MinValue;
    string teamIssue="";
    void StartTeam(){
        teamWanted=cfg.AutoMix;
        if(teamWanted)MaintainTeam(true);else RadioStatus();
    }
    void MaintainTeam(bool force){
        if(dry || closing || !teamWanted)return;
        if(!force && DateTime.UtcNow<nextTeamProbe)return;
        nextTeamProbe=DateTime.UtcNow.AddSeconds(4);
        var m=sound.Mix;
        try{
            bool needsReconnect=!m.CableReady;
            if(needsReconnect || m.SourceMissing(cfg.Microphone) || force){
                sound.UpdateLevels();
                m.Restore(cfg.Microphone);
                if(needsReconnect && m.Ready)Note("队伍混音已开启，可用「语音通道检查」核对游戏输入");
            }
            teamIssue=m.SourceMissing(cfg.Microphone)?"找不到选定的耳机麦克风，暂时只传音乐":"";
        }catch(Exception ex){
            if(!m.CableReady)m.Disable();
            string message="混音等待重连  ·  "+ex.Message;
            if(teamIssue!=message)Note(message);
            teamIssue=message;
        }
        RadioStatus();
    }
    void RadioStatus(){
        Btn("TeamBtn").Content=sound.Mix.Ready?"队伍混音　开":teamWanted?"混音重连中":"队伍混音　关";
        Btn("TeamBtn").Foreground=ColorOf(sound.Mix.Ready?"#91EBD4":teamWanted?"#FFD491":"#EBEDF4");
        Btn("TeamBtn").ToolTip=teamIssue!=""?teamIssue:"设置启动偏好、麦克风及队伍音量";
    }
    DateTime audioPoll=DateTime.MinValue;
    string routeState="";
    void OutputBadge(){
        string caption,tip=cfg.OutputName;
        var m=sound.Mix;
        if(m.Disconnected){caption="耳机未连接";tip="等待重新连接  ·  "+cfg.OutputName;}
        else if(cfg.OutputId==""){
            caption="跟随系统";
            try{tip="跟随 Windows  ·  "+Mixer.DefaultName(DataFlow.Render);}catch{tip="未找到默认音频设备";}
        }else{
            string label=cfg.OutputName;
            int p=label.IndexOf('(');
            if(p>=0 && label.EndsWith(")"))label=label.Substring(p+1,label.Length-p-2);
            label=System.Text.RegularExpressions.Regex.Replace(label,@"^\d+-\s*","");
            caption=label.Length>12?label.Substring(0,11)+"…":label;
        }
        if(routeState==caption+tip)return;
        routeState=caption+tip;
        Btn("Output").Content=caption+"  ▾";
        Btn("Output").ToolTip="本机输出  /  "+tip+"\n点击选择播放设备，右侧调节本机音量";
        Btn("Output").Foreground=ColorOf(m.Disconnected?"#FFAD90":"#9CE9D6");
    }
    void CheckOutput(){
        sound.UpdateLevels();
        try{sound.Mix.EnsureLocal();}
        catch(Exception){Note("耳机未连接，点击下方输出设备重新选择");}
        OutputBadge();
    }
    void ShowOutput(){
        Commit();StopDemo();sound.End(true);
        StackPanel body;var win=Dialog("耳机输出",437,out body);
        var heading=Text("耳机输出",21,"#F4F6FA");heading.FontWeight=FontWeights.Bold;body.Children.Add(heading);
        var sub=Text("对局配乐、开局倒数和试听共用这个设备。",14,"#BBC1D0");
        sub.Margin=new Thickness(0,5,0,16);body.Children.Add(sub);
        var state=Text("",13,"#96E1CE");state.Margin=new Thickness(0,0,0,8);body.Children.Add(state);
        var devices=new ComboBox{Height=39,FontSize=14,VerticalContentAlignment=VerticalAlignment.Center};
        body.Children.Add(devices);
        var note=Text("选定耳机后会记住设备。耳机断开时，本机配乐暂停，不会自动转到外放。切换到另一副耳机时，在这里重新选择即可。",13,"#C9D1DF");
        var band=new Border{Padding=new Thickness(13,10,13,10),Background=ColorOf("#232830"),CornerRadius=new CornerRadius(9),Child=note,Margin=new Thickness(0,16,0,0)};body.Children.Add(band);
        var buttons=new Grid{Margin=new Thickness(0,17,0,0)};
        var refresh=Small("刷新设备",98);refresh.HorizontalAlignment=HorizontalAlignment.Left;
        var listen=Small("试听所选设备",130);listen.HorizontalAlignment=HorizontalAlignment.Right;listen.Margin=new Thickness(0,0,130,0);
        var save=Small("使用此设备",120);save.HorizontalAlignment=HorizontalAlignment.Right;save.Background=ColorOf("#FF8187");save.Foreground=ColorOf("#16191F");save.FontWeight=FontWeights.SemiBold;
        buttons.Children.Add(refresh);buttons.Children.Add(listen);buttons.Children.Add(save);body.Children.Add(buttons);
        var foot=Text("仅改变瓦音盒的本机播放。不会修改游戏、Windows 默认输出或队伍混音。",12,"#AEB9C7");foot.Margin=new Thickness(0,14,0,0);body.Children.Add(foot);
        var ids=new List<string>();var labels=new List<string>();
        Action scan=()=>{
            devices.Items.Clear();ids.Clear();labels.Clear();
            ids.Add("");labels.Add("跟随 Windows 默认播放设备");
            try{
                foreach(var pair in Mixer.LocalDevices()){ids.Add(pair.Key);labels.Add(pair.Value);}
            }catch{state.Text="无法列出音频设备，请稍后刷新";}
            foreach(var name in labels)devices.Items.Add(name);
            int idx=ids.IndexOf(cfg.OutputId);
            if(idx<0){devices.Items.Add("未连接  ·  "+cfg.OutputName);idx=ids.Count;}
            devices.SelectedIndex=idx;
        };
        devices.SelectionChanged+=(s,e)=>{
            int k=devices.SelectedIndex;save.IsEnabled=listen.IsEnabled=false;
            if(k<0)return;
            if(k>=ids.Count){state.Text="等待耳机重新连接，或选择其他设备";state.Foreground=ColorOf("#FFAE91");return;}
            try{
                string label;Mixer.ResolveLocal(ids[k],out label);
                state.Text="将播放到   /   "+label;state.Foreground=ColorOf("#96E1CE");
                save.IsEnabled=listen.IsEnabled=true;
            }catch(Exception ex){state.Text=ex.Message;state.Foreground=ColorOf("#FFAE91");}
        };
        Action<bool> use=preview=>{
            int k=devices.SelectedIndex;if(k<0||k>=ids.Count)return;
            try{
                string name;Mixer.ResolveLocal(ids[k],out name);
                sound.End(true);sound.UpdateLevels();sound.Mix.LocalId=ids[k];sound.Mix.EnsureLocal();
                if(preview){
                    var clip=PlayerSource.Local("本机试听",cfg.Tracks[0].Original,0,1.32);
                    sound.Mix.Local.Play(clip,.5f,0);state.Text="正在试听   /   "+name;
                }else{
                    cfg.OutputId=ids[k];cfg.OutputName=k==0?"":name;
                    SaveSoon();Save();OutputBadge();Note("本机输出已切换到  ·  "+name);win.Close();
                }
            }catch(Exception ex){state.Text="切换失败   ·   "+ex.Message;state.Foreground=ColorOf("#FFAE91");}
        };
        refresh.Click+=(s,e)=>scan();
        listen.Click+=(s,e)=>use(true);save.Click+=(s,e)=>use(false);
        win.Closed+=(s,e)=>{
            sound.End(true);
            if(sound.Mix.LocalId!=cfg.OutputId){sound.Mix.LocalId=cfg.OutputId;CheckOutput();}
        };
        scan();Display(win,"output");
    }
    void ShowTeam(){
        StackPanel body;var win=Dialog("队伍混音  ·  VB-CABLE",611,out body);
        var heading=Text("队伍混音",21,"#FFFFFF");heading.FontWeight=FontWeights.Bold;body.Children.Add(heading);
        var state=Text("",13,"#8FE3C8");state.Margin=new Thickness(0,8,0,12);body.Children.Add(state);
        var directions=Text("1    输入选 CABLE Output 或已配置的默认设备，输出选耳机。\n2    按住全队语音键（默认 V），路人队友才能听到。\n3    自由发言仅适用于预先组队的房间语音。",14,"#E4E7EE");
        directions.LineHeight=26;
        body.Children.Add(new Border{Background=ColorOf("#242932"),CornerRadius=new CornerRadius(10),Padding=new Thickness(13,10,10,10),Child=directions});
        var boot=new Grid{Margin=new Thickness(1,17,1,2)};
        var bootMix=new CheckBox{Content="启动时开启队伍混音",IsChecked=cfg.AutoMix,HorizontalAlignment=HorizontalAlignment.Left,FontSize=13};
        var bootPlay=new CheckBox{Content="启动时开启自动配乐",IsChecked=cfg.AutoPlay,HorizontalAlignment=HorizontalAlignment.Right,FontSize=13};
        bootMix.Click+=(s,e)=>{cfg.AutoMix=bootMix.IsChecked==true;SaveSoon();Save();};
        bootPlay.Click+=(s,e)=>{cfg.AutoPlay=bootPlay.IsChecked==true;SaveSoon();Save();};
        boot.Children.Add(bootMix);boot.Children.Add(bootPlay);body.Children.Add(boot);
        var mic=new ComboBox{Width=322,Height=33,VerticalContentAlignment=VerticalAlignment.Center,FontSize=13};
        var devices=Mixer.Inputs();var keys=new List<int>{-1};mic.Items.Add("只传音乐，不混入我的麦克风");mic.SelectedIndex=0;

        foreach(var d in devices){keys.Add(d.Key);mic.Items.Add(d.Value);
            if(cfg.Microphone==d.Value)mic.SelectedIndex=keys.Count-1;}
        Line(body,"我的麦克风",mic).Margin=new Thickness(0,16,0,4);
        var music=new Slider{Width=300,Minimum=0,Maximum=85,Value=cfg.SendLevel*100};
        var delay=new Slider{Width=300,Minimum=0,Maximum=1.8,Value=cfg.Delay,TickFrequency=.05,IsSnapToTickEnabled=true};
        var musicTxt=(TextBlock)Line(body,"",music).Children[0];var delayTxt=(TextBlock)Line(body,"",delay).Children[0];
        Action labels=()=>{musicTxt.Text="队伍音量   "+Math.Round(music.Value)+"%";delayTxt.Text="留出按键时间   "+delay.Value.ToString("0.00")+" 秒";};labels();
        music.ValueChanged+=(s,e)=>{cfg.SendLevel=music.Value/100;labels();SaveSoon();sound.UpdateLevels();};
        delay.ValueChanged+=(s,e)=>{cfg.Delay=delay.Value;labels();SaveSoon();};
        var tip=Text("仅在自动识别前台游戏时混入选定麦克风。试听只在本机播放。关闭混音或退出瓦音盒后，如需说话，请把游戏语音输入换回耳机麦克风。",13,"#B1B9C7");tip.LineHeight=21;
        tip.Margin=new Thickness(0,4,0,10);body.Children.Add(tip);
        var bar=new Grid{Margin=new Thickness(0,6,0,0)};
        var detect=Small("重新检测",103);detect.HorizontalAlignment=HorizontalAlignment.Left;bar.Children.Add(detect);
        var apply=Small("",164);apply.HorizontalAlignment=HorizontalAlignment.Right;apply.FontWeight=FontWeights.Bold;apply.Foreground=ColorOf("#211418");bar.Children.Add(apply);
        body.Children.Add(bar);
        Action check=()=>{
            bool ready=sound.Mix.Ready;
            apply.Content=ready?"本次关闭混音":teamWanted?"停止重连":"开启队伍混音";apply.Background=ColorOf(ready?"#89E6CA":"#FF777D");mic.IsEnabled=!ready;
            apply.IsEnabled=true;
            try{
                using(var a=Mixer.Cable(DataFlow.Render))using(var b=Mixer.Cable(DataFlow.Capture)){
                    bool ok=a!=null && b!=null;
                    state.Text=teamIssue!=""?teamIssue:ok?(ready?(watch==null?"混音已开启   ·   请在主界面开启自动配乐":cfg.Microphone=="-"||cfg.Microphone==""?"队伍混音已开启   ·   仅传音乐":"队伍混音已开启   ·   配乐和麦克风 → CABLE Output"):"VB-CABLE 已就绪   ·   试听仅你可听"):"未检测到 VB-CABLE，请检查虚拟声卡";
                    state.Foreground=ColorOf(ok && teamIssue==""?"#8FE3C8":"#FFBD90");apply.IsEnabled=ok||ready||teamWanted;
                }
            }catch{state.Text="无法读取音频设备，请检查 Windows 声音设置";}
            RadioStatus();
        };
        detect.Click+=(s,e)=>{MaintainTeam(true);check();};
        apply.Click+=(s,e)=>{
            if(sound.Mix.Ready || teamWanted){
                teamWanted=false;teamIssue="";sound.Mix.Disable();check();Note("队伍混音已关闭，请将游戏输入切回麦克风");return;
            }
            cfg.Microphone=mic.SelectedIndex<=0?"-":mic.SelectedItem.ToString();
            teamWanted=true;MaintainTeam(true);check();SaveSoon();
        };
        check();Display(win,"team");
    }
}
}
