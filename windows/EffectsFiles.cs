using System.Diagnostics;
using System.Globalization;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
namespace AlphaCam;

internal sealed record LocalAssets(string? Photo=null,string? Clip=null,string? Curve=null);

internal static class StudioFiles {
    // Only local selections made in Windows are accepted. No paths in AC07.
    public static Process Start(params string[] args){
        string? exe=(Environment.GetEnvironmentVariable("PATH")??"").Split(';')
            .Where(Path.IsPathFullyQualified).Select(dir=>Path.Combine(dir,"ffmpeg.exe")).FirstOrDefault(File.Exists);
        if(exe==null)throw new FileNotFoundException("Install FFmpeg with DirectShow and reopen AlphaCam.");
        var cfg=new ProcessStartInfo(exe){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,
            RedirectStandardOutput=true,RedirectStandardError=true};
        foreach(var arg in args)cfg.ArgumentList.Add(arg);
        var proc=Process.Start(cfg)??throw new IOException("Could not start FFmpeg");
        proc.BeginErrorReadLine();
        return proc;
    }
    public static byte[]? Curve(string path){
        try{
            if(new FileInfo(path).Length>1024*1024)return null;
            int size=0;
            List<double> values=new();
            foreach(string raw in File.ReadLines(path)){
                var parts=raw.Split('#')[0].Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);
                if(parts.Length==0 || parts[0]=="TITLE")continue;
                if(parts[0]=="LUT_1D_SIZE"){size=int.Parse(parts[1]);continue;}
                if(parts.Length!=3 || size<2 || size>65536 || values.Count>=size)return null;
                double value=parts.Select(n=>double.Parse(n,CultureInfo.InvariantCulture)).Average();
                if(!double.IsFinite(value))return null;
                values.Add(Math.Clamp(value,0,1));
            }
            if(size<2 || values.Count!=size)return null;
            return Enumerable.Range(0,256).Select(i=>{
                double x=i*(size-1)/255.0;int j=(int)x;
                return (byte)Math.Round(255*(values[j]+(x-j)*(values[Math.Min(size-1,j+1)]-values[j])));
            }).ToArray();
        }catch{return null;}
    }
    public static unsafe byte[]? Photo(string path,int w,int h){
        try{
            if(new FileInfo(path).Length>24*1024*1024)return null;
            using var original=Image.FromFile(path);
            if((long)original.Width*original.Height>32000000)return null;
            using var bmp=new Bitmap(w,h,PixelFormat.Format32bppRgb);
            using(var g=Graphics.FromImage(bmp)){
                float scale=Math.Max((float)w/original.Width,(float)h/original.Height);
                float a=original.Width*scale,b=original.Height*scale;
                g.DrawImage(original,(w-a)/2,(h-b)/2,a,b);
            }
            var data=bmp.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,bmp.PixelFormat);
            byte[] output=new byte[w*h*3/2];
            try{
                for(int y=0;y<h;y++){
                    byte* px=(byte*)data.Scan0+y*data.Stride;
                    for(int x=0;x<w;x++,px+=4){
                        int r=px[2],g=px[1],b=px[0];
                        output[y*w+x]=(byte)(16+((47*r+157*g+16*b)>>8));
                        if(((x|y)&1)==0){
                            int pos=w*h+y/2*w+x;
                            output[pos]=(byte)(128+((-26*r-86*g+112*b)>>8));
                            output[pos+1]=(byte)(128+((112*r-102*g-10*b)>>8));
                        }
                    }
                }
            }finally{bmp.UnlockBits(data);}
            return output;
        }catch{return null;}
    }
}

// Read only complete frames. One pending frame, one currently displayed,
// one writer. The producer never changes the displayed buffer.
internal sealed class Backdrop:IDisposable {
    public readonly string Path;
    readonly Process? process;
    byte[]? pending,display;
    readonly int size;
    public Backdrop(string path,int w,int h){
        Path=path;size=w*h*3/2;
        try{
            process=StudioFiles.Start("-v","error","-nostdin","-stream_loop","-1","-re","-threads","2",
                "-protocol_whitelist","file","-f","mov,mp4,m4a,3gp,3g2,mj2","-i",path,"-an","-sn",
                "-vf",$"fps=15,scale={w}:{h}:force_original_aspect_ratio=increase,crop={w}:{h}",
                "-pix_fmt","nv12","-threads","1","-f","rawvideo","pipe:1");
            _=Read(process);
        }catch{process?.Dispose();}
    }
    byte[]? spare;
    async Task Read(Process p){
        try{
            byte[]? recycled=null;
            while(true){
                byte[] next=recycled??Interlocked.Exchange(ref spare,null)??new byte[size];
                // Read on the worker even when the first frame was requested from Settings.
                await p.StandardOutput.BaseStream.ReadExactlyAsync(next).ConfigureAwait(false);
                recycled=Interlocked.Exchange(ref pending,next);
            }
        }catch(Exception){}
    }
    public byte[]? Latest(){
        var next=Interlocked.Exchange(ref pending,null);
        if(next!=null){
            if(display!=null)Interlocked.Exchange(ref spare,display);
            display=next;
        }
        return display;
    }
    public void Dispose(){
        try{
            if(process!=null && !process.HasExited){
                process.Kill();
                process.WaitForExit(500);
            }
        }catch(InvalidOperationException){}
        process?.Dispose();
    }
}
