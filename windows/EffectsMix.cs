using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using System.Runtime.InteropServices;
using System.Diagnostics;

namespace AlphaCam;

internal sealed class PortraitModel:IDisposable {
    readonly float[] pixels=new float[3*65536];
    InferenceSession? session;
    Task<byte[]>? work;
    long next;
    public bool Failed {get;private set;}
    public byte[]? Current {get;private set;}
    public void Sample(byte[] src,int w,int h,int budget){
        long now=Environment.TickCount64;
        if(work?.IsCompleted==true){
            if(work.IsCompletedSuccessfully)Current=work.Result;
            else{_=work.Exception;Failed=true;Current=null;}
            work=null;
        }
        if(Failed || work!=null || now<next)return;
        // Copy only the model input before releasing the decoder buffer.
        for(int y=0;y<256;y++){
            int sourceY=y*h/256;
            int row=sourceY*w;
            for(int x=0;x<256;x++){
                int col=x*w/256,uv=w*h+(sourceY/2)*w+(col&~1),i=256*y+x;
                float l=(src[row+col]-16)*1.164f,u=src[uv]-128,v=src[uv+1]-128;
                pixels[i]=Math.Clamp((l+1.793f*v)/255,0,1);
                pixels[i+65536]=Math.Clamp((l-.213f*u-.533f*v)/255,0,1);
                pixels[i+131072]=Math.Clamp((l+2.112f*u)/255,0,1);
            }
        }
        work=Task.Run(Infer);
        next=now+budget;
    }
    byte[] Infer(){
        if(session==null){
            using var model=typeof(PortraitModel).Assembly.GetManifestResourceStream("person.onnx")!;
            var bytes=new byte[model.Length];model.ReadExactly(bytes);
            using var options=new SessionOptions{IntraOpNumThreads=1,InterOpNumThreads=1,EnableCpuMemArena=false};
            options.AddSessionConfigEntry("session.intra_op.allow_spinning","0");
            session=new InferenceSession(bytes,options);
        }
        var tensor=new DenseTensor<float>(pixels,new[]{1,3,256,256});
        using var result=session.Run(new[]{NamedOnnxValue.CreateFromTensor("pixel_values",tensor)});
        var alpha=result.First().AsTensor<float>();
        var output=new byte[65536];
        for(int i=0;i<output.Length;i++)output[i]=(byte)Math.Clamp((int)(alpha.GetValue(i)*255),0,255);
        return output;
    }
    public void Dispose(){
        if(work==null)session?.Dispose();
        else _=work.ContinueWith(t=>{_=t.Exception;session?.Dispose();},TaskScheduler.Default);
    }
}

internal sealed class Mixer:IDisposable {
    [DllImport("AlphaCore")] static extern void ac_picture(byte[] src,[Out]byte[] dst,int width,int height,
        int[] p,byte[] tone,byte[]? mask,byte[]? background,byte[]? photo,int scroll,int cosine,int sine,byte[]? guide);
    [DllImport("AlphaCore")] static extern void ac_blur(byte[] src,[Out]byte[] tmp,[Out]byte[] dst,int width,int height,int radius);
    readonly StudioBus bus;
    readonly SmartFrame smart=new();
    PortraitModel? ai;
    byte[]? output,blur,temp,photo,tone;
    string? imageName,lutName;
    Backdrop? movie;
    long nextBlur,lastLocal;
    int width,height,delayCount;

    readonly Queue<byte[]> history=new();
    public Mixer(StudioBus bus){this.bus=bus;}
    public void Suspend(){
        if(output!=null)Dispose();
        bus.Mask=null;bus.Tracking=null;
    }
    public void Dispose(){
        smart.Reset(bus);
        ai?.Dispose();ai=null;movie?.Dispose();movie=null;history.Clear();
        output=blur=temp=photo=tone=null;imageName=lutName=null;delayCount=0;nextBlur=0;
    }
    public byte[] Process(byte[] source,int w,int h,int fps,int adaptive){
        var fx=bus.Value;
        if(!fx.Video){
            if(output!=null)Dispose();
            bus.Note="";return source;
        }
        if(w!=width || h!=height){if(width!=0){bus.Mask=null;bus.Tracking=null;}Dispose();width=w;height=h;}
        int length=w*h*3/2;
        output??=new byte[length];
        long now=Environment.TickCount64;
        var v=smart.Frame(bus,fx.Values,w,h,now);
        var files=bus.Files;
        string note="";
        bool mobile=fx.Portrait && v[1]==1 && bus.Mask!=null && now-bus.MaskTime<(v[54]==2?270:460);
        if(!fx.Portrait || (mobile && now-lastLocal>3500)){ai?.Dispose();ai=null;}
        else if(!mobile){
            lastLocal=now;
            ai??=new();
            ai.Sample(source,w,h,adaptive<30?112:v[54]==2?36:v[54]==1?68:130);
            if(ai.Failed)note="Portrait model unavailable";
            else if(ai.Current==null)note="Starting portrait AI";
            else if(v[1]==1)note="PC fallback • Open phone preview";
        }
        byte[]? mask=mobile?bus.Mask:ai?.Current;
        if(mask==null && fx.Portrait && v[1]==1 && now-bus.MaskTime<650)mask=bus.Mask;
        byte[]? guide=null;
        if(mask!=null && (v[54]==2 || v[55]>0)){
            mask=smart.Refine(mask,source,w,h,v[55]);
            if(v[54]==2 && adaptive>=25)guide=smart.Luma;
        }
        bool needPhoto=fx.Fill==1 || v[17]!=0 || v[46]!=0;
        string? selected=needPhoto?files.Photo:null;
        if(selected!=imageName){
            imageName=selected;
            photo=selected==null?null:StudioFiles.Photo(selected,w,h);
        }
        if(needPhoto && photo==null)note="Choose a valid photo on PC";
        string? lut=v[19]==4?files.Curve:null;
        if(lut!=lutName){lutName=lut;tone=lut==null?null:StudioFiles.Curve(lut);}
        if(v[19]==4 && tone==null)note="Choose a valid 1D LUT on PC";
        string? clip=fx.Fill==2?files.Clip:null;
        if(movie?.Path!=clip){movie?.Dispose();movie=clip==null?null:new Backdrop(clip,w,h);}
        byte[]? background=null;
        if(fx.Fill==1)background=photo;
        if(fx.Fill==2){
            background=movie?.Latest();
            if(background==null)note="Video needs a local file and FFmpeg";
        }
        if(fx.Fill==3){
            if(now>=nextBlur){
                temp??=new byte[length];blur??=new byte[length];
                ac_blur(source,temp,blur,w,h,v[3]*6);
                long cost=Environment.TickCount64-now;
                nextBlur=now+Math.Max(Math.Min(155,3*cost),adaptive<30?104:v[54]==2?35:v[54]==1?64:115);
            }
            background=blur;
        }else{blur=temp=null;nextBlur=0;}
        int shift=(int)((now*v[15]/100%w+w)%w)&~1;
        double angle=v[18]*Math.PI/180;
        ac_picture(source,output,w,h,v,tone??fx.Tone,mask,background,v[17]!=0 || v[46]!=0?photo:null,shift,
            (int)Math.Round(Math.Cos(angle)*v[10]*2.56),(int)Math.Round(Math.Sin(angle)*v[10]*2.56),guide);
        smart.Finish(output,w,h,v,now);
        int count=Math.Min((v[16]*fps+500)/1000,32*1024*1024/length);
        if(count!=delayCount){history.Clear();delayCount=count;}
        bus.Note=note;
        if(count==0)return output;
        var delayed=history.Count==count?history.Dequeue():null;
        history.Enqueue(output);
        // The returned buffer stays valid until the next Process call.
        output=delayed??new byte[length];
        return delayed??history.Peek();
    }
}
