using System;
using System.Text.RegularExpressions;
using System.Threading;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;
namespace Echo {
// Cues are matched locally, never stored as text.
public class Words{
    OcrEngine zh,en;
    public Words(){
        try{zh=OcrEngine.TryCreateFromLanguage(new Language("zh-Hans"));}catch{}
        try{en=OcrEngine.TryCreateFromLanguage(new Language("en-US"));}catch{}
    }
    public bool Chinese {get{return zh!=null;}}
    static string Read(OcrEngine engine,byte[] a,int w,int h){
        if(engine==null)return "";
        var ib=(IBuffer)typeof(WindowsRuntimeBufferExtensions).GetMethod("AsBuffer",new Type[]{typeof(byte[])}).Invoke(null,new object[]{a});
        using(var image=SoftwareBitmap.CreateCopyFromBuffer(ib,BitmapPixelFormat.Bgra8,w,h,BitmapAlphaMode.Ignore)){
            var op=engine.RecognizeAsync(image);
            for(int i=0;op.Status==Windows.Foundation.AsyncStatus.Started;i++){
                if(i>220){op.Cancel();return "";}
                Thread.Sleep(5);
            }
            if(op.Status!=Windows.Foundation.AsyncStatus.Completed)return "";
            return Regex.Replace(op.GetResults().Text.ToUpperInvariant(),"[^A-Z\u4e00-\u9fff]","");
        }
    }
    public static int Parse(string s,bool buy){
        if(buy)return s.Contains("购买阶段") || s.Contains("購買階段") || s.Contains("BUYPHASE")?6:-1;
        if(s.Contains("胜利")||s.Contains("勝利")||s.Contains("获胜")||s.Contains("獲勝")||s.Contains("VICTORY"))return 9;
        if(s.Contains("失败")||s.Contains("失敗")||s.Contains("战败")||s.Contains("戰敗")||s.Contains("败北")||s.Contains("敗北")||s.Contains("DEFEAT"))return 10;
        if(s.Contains("平局")||s.Contains("平手")||s.Contains("DRAW"))return 11;
        return -1;
    }
    public int Check(Frame f,bool buy){
        int w=buy?320:Frame.MW,h=buy?106:Frame.MH;
        var src=buy?f.Top:f.Mid;
        int stride=buy?Frame.W:Frame.MW;
        // Top starts at x=480. Read the centred 320 px of the phase banner.
        int start=buy?f.P(480,87):0;
        int white=0,mint=0,red=0,dark=0;
        for(int y=0;y<h;y+=2)for(int x=0;x<w;x+=2){
            int k=start+(x+y*stride)*4,b=src[k],g=src[k+1],r=src[k+2];
            if(r>184&&g>184&&b>177)white++;
            if(g>141&&b>101&&g-r>52&&b-r>22)mint++;
            if(r>163&&r-g>65&&r-b>42)red++;
            if(r+g+b<232)dark++;
        }
        if(buy){if(white<285 || white>3200 || f.Banner()!=0)return -1;}
        else if((dark<3800 || (mint<390 && red<390 && white<410)))return -1;
        // Make coloured lettering and white lettering black on white for the local OCR engine.
        int step=buy?1:2, nw=(w+step-1)/step,nh=(h+step-1)/step;
        byte[] patch=new byte[nw*nh*4];
        for(int y=0;y<h;y+=step)for(int x=0;x<w;x+=step){
            int k=start+(x+y*stride)*4,b=src[k],g=src[k+1],r=src[k+2];
            bool ink=r>184&&g>184&&b>177;
            if(!buy){
                if(mint>white && mint>red)ink=g>142&&b>105&&g-r>49&&b-r>20;
                else if(red>white)ink=r>161&&r-g>60&&r-b>40;
            }
            int p=(x/step+(y/step)*nw)*4;
            patch[p]=patch[p+1]=patch[p+2]=(byte)(ink?0:255);patch[p+3]=255;
        }
        int tag=Parse(Read(zh,patch,nw,nh),buy);
        if(!buy && tag<0){
            // Some wide title fonts segment poorly at half resolution.
            foreach(int scale in new[]{3,1}){
                int rw=w/scale,rh=h/scale;
                byte[] alt=new byte[rw*rh*4];
                for(int y=0;y<rh;y++)for(int x=0;x<rw;x++){
                    int q=(x+y*rw)*4,p=(x*scale/2+y*scale/2*nw)*4;
                    alt[q]=alt[q+1]=alt[q+2]=patch[p];alt[q+3]=255;
                }
                tag=Parse(Read(zh,alt,rw,rh),buy); if(tag>=0)break;
            }
        }
        if(tag<0)tag=Parse(Read(en,patch,nw,nh),buy);
        return tag;
    }
}
}
