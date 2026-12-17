using System;
using System.Text;
using System.Runtime.InteropServices;
using System.Threading;
using System.Diagnostics;

namespace Echo {
// Only normal visible client pixels. No game handle, overlays, input listeners or network.
class Grabber:IDisposable{
    [StructLayout(LayoutKind.Sequential)] struct Header{
        public uint size;public int width,height; public ushort planes,bits;
        public uint compression,sizeImage;public int xppm,yppm;public uint used,important;
    }
    [StructLayout(LayoutKind.Sequential)] public struct Rect{public int l,t,r,b;}
    [StructLayout(LayoutKind.Sequential)] struct Pt{public int x,y;}
    [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]static extern bool GetClientRect(IntPtr h,out Rect a);
    [DllImport("user32.dll")]static extern bool ClientToScreen(IntPtr h,ref Pt a);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetWindowText(IntPtr h,StringBuilder a,int m);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassName(IntPtr h,StringBuilder a,int m);
    [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr w,out uint pid);
    [DllImport("user32.dll")]static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")]static extern int ReleaseDC(IntPtr h,IntPtr dc);
    [DllImport("gdi32.dll")]static extern IntPtr CreateCompatibleDC(IntPtr h);
    [DllImport("gdi32.dll")]static extern IntPtr CreateDIBSection(IntPtr dc,ref Header h,uint use,out IntPtr bits,IntPtr section,uint offset);
    [DllImport("gdi32.dll")]static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
    [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")]static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")]static extern int SetStretchBltMode(IntPtr d,int mode);
    [DllImport("gdi32.dll")]static extern bool SetBrushOrgEx(IntPtr d,int x,int y,IntPtr p);
    [DllImport("gdi32.dll")]static extern bool StretchBlt(IntPtr dest,int x,int y,int w,int h,IntPtr src,int sx,int sy,int sw,int sh,uint op);
    [DllImport("gdi32.dll")]static extern bool GdiFlush();
    [DllImport("user32.dll")]static extern IntPtr SetThreadDpiAwarenessContext(IntPtr value);
    public static void PhysicalPixels(){try{SetThreadDpiAwarenessContext((IntPtr)(-4));}catch{}}
    internal class Buf:IDisposable{
        IntPtr dc,bmp,old,ptr;
        int w,h;
        public Buf(int width,int height) {
            w=width;h=height;
            dc=CreateCompatibleDC(IntPtr.Zero);
            Header header=new Header{size=40,width=w,height=-h,planes=1,bits=32};
            bmp=CreateDIBSection(dc,ref header,0,out ptr,IntPtr.Zero,0);
            if(bmp==IntPtr.Zero || dc==IntPtr.Zero){Dispose();throw new Exception("无法建立画面缓冲区");}
            old=SelectObject(dc,bmp);SetStretchBltMode(dc,4);SetBrushOrgEx(dc,0,0,IntPtr.Zero);
        }
        public bool Read(IntPtr source,Rect box,int x,int y,byte[] dst){
            double sx=(box.r-box.l)/1280.0,sy=(box.b-box.t)/720.0;
            bool ok=StretchBlt(dc,0,0,w,h,source,box.l+(int)Math.Round(sx*x),box.t+(int)Math.Round(sy*y),
                      (int)Math.Round(w*sx),(int)Math.Round(h*sy),0x00CC0020);
            if(ok){GdiFlush();Marshal.Copy(ptr,dst,0,w*h*4);}
            return ok;
        }
        public void Dispose(){
            if(old!=IntPtr.Zero)SelectObject(dc,old);
            if(bmp!=IntPtr.Zero)DeleteObject(bmp);
            if(dc!=IntPtr.Zero)DeleteDC(dc);
            old=bmp=dc=ptr=IntPtr.Zero;
        }
    }
    Buf top=new Buf(Frame.W,Frame.H), mid=new Buf(Frame.MW,Frame.MH);
    IntPtr found=IntPtr.Zero;
    bool Game(IntPtr h){
        if(h==IntPtr.Zero)return false;
        if(h==found)return true;
        var title=new StringBuilder(192);
        var cls=new StringBuilder(128);
        GetClassName(h,cls,cls.Capacity);
        GetWindowText(h,title,title.Capacity);
        string caption=title.ToString().Trim().ToUpperInvariant();
        if(cls.ToString()!="UnrealWindow" && caption!="VALORANT" && caption!="无畏契约")return false;
        bool ok=cls.ToString()=="UnrealWindow" && (caption.StartsWith("VALORANT") || caption.Contains("无畏契约"));
        if(!ok){
            uint pid;GetWindowThreadProcessId(h,out pid);
            foreach(Process p in Process.GetProcessesByName("VALORANT-Win64-Shipping")){
                using(p)if(p.Id==pid)ok=true;
            }
        }
        if(ok)found=h;
        return ok;
    }
    public bool Read(Frame frame,bool withMid,out string status){
        status="等待切回无畏契约";
        var h=GetForegroundWindow();
        if(!Game(h)){found=IntPtr.Zero;return false;}
        Rect area;Pt pt=new Pt();
        if(!GetClientRect(h,out area)|| !ClientToScreen(h,ref pt) || area.r<640 || area.b<360)return false;
        int w=area.r,hgt=area.b;
        double ratio=(double)w/hgt;
        if(Math.Abs(ratio-16.0/9)>.045) {
            status="需要 16∶9 游戏画面 · 建议无边框窗口";
            return false;
        }
        area.l=pt.x;area.t=pt.y;area.r+=pt.x;area.b+=pt.y;
        var screen=GetDC(IntPtr.Zero);
        try{
            frame.HasMid=false;
            if(screen==IntPtr.Zero || !top.Read(screen,area,Frame.X,0,frame.Top)){
                status="未能读取画面 · 请试无边框窗口";return false;
            }
            if(withMid)frame.HasMid=mid.Read(screen,area,Frame.MX,Frame.MY,frame.Mid);
        }finally{if(screen!=IntPtr.Zero)ReleaseDC(IntPtr.Zero,screen);}
        if(GetForegroundWindow()!=h)return false;
        if(frame.IsDark()){status="画面偏黑 · 若持续请切换无边框窗口";return false;}
        status=w+" × "+hgt+"   ·   正在识别游戏画面";return true;
    }
    public void Dispose(){top.Dispose();mid.Dispose();}
}
class Watch {
    public volatile bool Run,Fast;
    public Action<string,bool> State;
    public Action<int> Cue;
    public Action<int> Count;
    public Action Fade;
    public volatile int CountMode;
    Thread loop;
    public void Start(){
        Run=true;loop=new Thread(Work){IsBackground=true,Name="Local screen cues"};
        loop.SetApartmentState(ApartmentState.MTA);loop.Start();
    }
    public void Stop(){Run=false;}
    void Work(){
        try {
            Grabber.PhysicalPixels();
            using(var reader=new Grabber()){
                var words=new Words();var frame=new Frame();var sense=new Sense();
                var countdown=new BuyClock();
                countdown.Fade=()=>{if(Run && Fade!=null)Fade();};
                sense.Emit=(id,ts)=>{countdown.Phase(id,ts);if(Run)Cue(id);};
                var clock=Stopwatch.StartNew();double ocrAt=0,seen=-999;
                bool wasOn=false;string prev="";int stable=0,old=-1;double suspended=-1;
                while(Run){
                    double t=clock.Elapsed.TotalSeconds;
                    bool ocr=t>=ocrAt;
                    string status;
                    bool active=reader.Read(frame,ocr,out status);
                    if(active && !words.Chinese)status+=" · 缺中文 OCR";
                    if(status!=prev){State(status,active);prev=status;}
                    if(active) {
                        if(t-seen>18 && seen>=0)sense.Reset();
                        if(!wasOn && seen>=0)suspended=t+.32;
                        sense.MutedFeed=t<suspended;
                        seen=t;sense.Fast=Fast;
                        sense.Scan(frame,t);
                        if(countdown.Watching(t)){
                            int remaining=countdown.Tick(ClockDigits.Read(frame),t,CountMode);
                            if(Run && remaining>0 && Count!=null)Count(remaining);
                        }
                        if(ocr){
                            ocrAt=t+.55;
                            int id=-1;
                            try{
                                if(frame.HasMid)id=words.Check(frame,false);
                                if(id<0)id=words.Check(frame,true);
                            }catch {State("文字识别暂不可用 · 击杀与回合识别仍在运行",true);}
                            if(old!=id){stable=0;old=id;}
                            if(id>=0 && ++stable==2)sense.WordEvent(id,t);
                        }
                    }else{stable=0;old=-1;}
                    wasOn=active;
                    int delay=(int)((active?120:450)-(clock.Elapsed.TotalSeconds-t)*1000);
                    if(Run)Thread.Sleep(Math.Max(10,delay));
                }
            }
        }catch(Exception ex){if(Run)State("画面识别中断 · "+ex.Message,false);Run=false;}
    }
}
}
