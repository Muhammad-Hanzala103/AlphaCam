using System.Runtime.InteropServices;
using System.Drawing.Text;

namespace AlphaCam;

internal sealed class SmartFrame {
    [DllImport("AlphaCore")] static extern void ac_face([In,Out]byte[] buf,int w,int h,int[] points,int beauty,int gaze,int style);
    readonly int[] values=new int[Effects.Dials.Length],coords=new int[16];
    int[]? face;
    byte[]? refined,luma;
    public byte[]? Luma=>luma;
    double zoom=100,panX,panY;
    long last,until,reactionTime;
    int sticker,stickerX,stickerY;
    byte[]? glyph;
    public void Reset(StudioBus bus){
        bus.ViewZoom=100;bus.ViewX=bus.ViewY=0;
        zoom=100;panX=panY=0;last=until=reactionTime=0;face=null;
        refined=luma=glyph=null;sticker=0;
    }
    public int[] Frame(StudioBus bus,int[] settings,int w,int h,long now){
        settings.CopyTo(values,0);
        long stamp=bus.TrackingTime;
        var points=bus.Tracking;
        if(points==null || now-stamp>390 || points[19]!=(h>w?1:0))points=null;
        face=points!=null && points[2]-points[0]>300 && points[3]-points[1]>400?points:null;
        double z=100,x=0,y=0;
        if(values[56]!=0 && face!=null){
            double size=(face[3]-face[1])/10000d;
            z=Math.Clamp((values[56]==2?48:36)/size,110,values[56]==2?180:142);
            if(values[13]>100)z=Math.Min(z,values[13]);
            double span=1-100/z;
            x=Math.Clamp(((face[0]+face[2])/20000d-.5)*200/span,-100,100);
            y=Math.Clamp(((face[1]+face[3])/20000d-.5+.075*100/z)*200/span,-100,100);
        }
        double ease=last==0?.12:Math.Clamp((now-last)/340d,.015,.4);
        last=now;zoom+=(z-zoom)*ease;panX+=(x-panX)*ease;panY+=(y-panY)*ease;
        if(values[56]!=0){
            values[13]=(int)Math.Round(zoom);values[42]=(int)Math.Round(panX);values[43]=(int)Math.Round(panY);
        }
        bus.ViewZoom=values[13];bus.ViewX=values[42];bus.ViewY=values[43];
        if(values[59]==0)until=0;
        else if(points!=null && points[16] is >=1 and <=3 && reactionTime!=stamp){
            reactionTime=stamp;until=now+1450;
            if(sticker!=points[16])glyph=null;
            sticker=points[16];stickerX=points[17];stickerY=points[18];
        }
        return values;
    }
    public byte[] Refine(byte[] raw,byte[] src,int w,int h,int trim){
        luma??=new byte[65536];refined??=new byte[65536];
        int cx=face==null?128:(face[0]+face[2])*128/10000;
        int half=face==null?0:Math.Max(12,(face[2]-face[0])*128/10000);
        int chin=face==null?256:face[3]*256/10000;
        for(int y=0;y<256;y++){
            int row=((2*y+1)*h/512)*w;
            for(int x=0;x<256;x++){
                int i=y*256+x;
                luma[i]=src[row+(2*x+1)*w/512];
                int a=raw[i];
                if(trim>0 && y>chin && a<245 && Math.Abs(x-cx)>half*2){
                    int falloff=Math.Min(100,(Math.Abs(x-cx)-half*2)*5);
                    a=Math.Max(0,a-trim*falloff*(255-a)/10000);
                }
                refined[i]=(byte)a;
            }
        }
        return refined;
    }
    public void Finish(byte[] output,int w,int h,int[] v,long now){
        if(v[15]!=0)return;
        int Project(int value,int size,int pan,bool flip){
            double scale=v[13]/100d;
            double n=value/10000d*scale-(scale-1)*(100+pan)/200;
            return (int)Math.Round((flip?1-n:n)*size);
        }
        int X(int n)=>Project(n,w,v[42],v[14]!=0);
        int Y(int n)=>Project(n,h,v[43],false);
        if(face!=null && (v[57]>0 || v[58]>0 || v[61]!=0)){
            for(int i=0;i<12;i+=2){coords[i]=X(face[i]);coords[i+1]=Y(face[i+1]);}
            for(int i=12;i<16;i++)coords[i]=(int)(face[i]*(long)(i<14?w:h)*v[13]/1000000);
            ac_face(output,w,h,coords,v[57],v[58],v[61]);
        }
        if(now>=until || sticker==0)return;
        glyph??=Glyph(sticker);
        int side=Math.Min(w,h)/7&~1;
        if(side<8)return;
        int left=Math.Clamp(X(stickerX)-side/2,0,w-side)&~1;
        int top=Math.Clamp(Y(stickerY)-side-(int)(1450-until+now)/22,0,h-side)&~1;
        int opacity=(int)Math.Min(255,until-now);
        for(int y=0;y<side;y++)for(int x=0;x<side;x++){
            int i=(top+y)*w+left+x;
            int a=glyph[y*96/side*96+x*96/side]*opacity/255;
            if(a==0)continue;
            static byte Blend(byte val,int target,int alpha)=>(byte)(val+(target-val)*alpha/255);
            output[i]=Blend(output[i],sticker==1?98:195,a);
            if(((x|y)&1)==0){
                int uv=w*h+(top+y)/2*w+left+x;
                output[uv]=Blend(output[uv],sticker==1?126:49,a);
                output[uv+1]=Blend(output[uv+1],sticker==1?224:155,a);
            }
        }
    }
    static byte[] Glyph(int kind){
        using var bitmap=new Bitmap(96,96);
        using var g=Graphics.FromImage(bitmap);
        using var font=new Font("Segoe UI Emoji",67,GraphicsUnit.Pixel);
        using var format=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center};
        g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
        g.DrawString(kind switch{1=>"♥",2=>"✌",_=>"👍"},font,Brushes.White,new RectangleF(0,0,96,96),format);
        var alpha=new byte[96*96];
        for(int i=0;i<alpha.Length;i++)alpha[i]=bitmap.GetPixel(i%96,i/96).A;
        return alpha;
    }
}
