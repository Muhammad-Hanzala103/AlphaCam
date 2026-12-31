using System.Diagnostics;
namespace AlphaCam;

internal sealed class StudioBus {
    public volatile Effects Value=Effects.Default;
    public volatile LocalAssets Files=new();
    public volatile byte[]? Mask;
    public long MaskTime;
    public volatile int[]? Tracking;
    public long TrackingTime;
    public volatile int ViewZoom=100,ViewX,ViewY;
    public volatile string Note="";
    public volatile bool Remote;
    public volatile string RecordNote="";
    public volatile int Width,Height,Fps;
    readonly string? testFolder;
    public StudioBus(string? recordingFolder=null){testFolder=recordingFolder;}
    Process? encoder;
    public int Status {get{lock(this)return encoder!=null?2:RecordNote.StartsWith("Failed")?3:Remote?1:0;}}
    public event Action? Changed;
    public void Set(int index,int value){
        lock(this){
            if(index==-1){
                if((uint)value>=Effects.Presets.Length)throw new InvalidDataException("Unknown preset");
                var v=(int[])Value.Values.Clone();
                Effects.Presets[value].CopyTo(v,20);Value=new(v);
            }else if(index==-4)Value=Value.Scene(value);
            else if(index==-5){
                var frame=(int[])Value.Values.Clone();
                foreach(int i in new[]{13,42,43,56})frame[i]=Effects.Dials[i].Value;
                Value=new(frame);
            }else if(index==-3)Value=Effects.Default;
            else Value=Value.Change(index,value);
        }
        Changed?.Invoke();
    }
    public void Notify()=>Changed?.Invoke();
    public void Disconnect(){
        Remote=false;
        Stop();
        Tracking=null;TrackingTime=0;ViewZoom=100;ViewX=ViewY=0;
        Mask=null;MaskTime=0;Width=Height=Fps=0;Note="";
    }
    public void Record(bool start,Receiver rx,bool remote=false){
        lock(this){
            if(remote && !Remote)return;
            if(!start){Stop();return;}
            if(encoder!=null)return;
            try{
                int[] v=Value.Values;
                int w=Width,h=Height,fps=Fps;
                bool picture=v[35]!=2,voice=v[35]!=1;
                if(!rx.IsLive || (picture && (w==0 || rx.Media==2)) || (voice && rx.Media==0))
                    throw new IOException("Start the selected camera and microphone on the phone first.");
                string folder=testFolder??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),"AlphaCam");
                if(!Path.IsPathFullyQualified(folder))throw new IOException("Windows Videos folder unavailable.");
                Directory.CreateDirectory(folder);
                string path=Path.Combine(folder,"Capture "+DateTime.Now.ToString("yyyyMMdd HHmmss fff"));
                List<string> args=["-hide_banner","-loglevel","error","-n"];
                if(picture)args.AddRange(["-thread_queue_size","6","-f","dshow","-rtbufsize","24M",
                    "-video_size",$"{w}x{h}","-framerate",fps.ToString(),"-pixel_format","nv12","-i","video=AlphaCam"]);
                if(voice)args.AddRange(["-thread_queue_size","64","-itsoffset",(v[41]/1000.0).ToString(System.Globalization.CultureInfo.InvariantCulture),
                    "-f","dshow","-i","audio=AlphaCam Mic"]);
                if(picture){
                    args.AddRange(["-map","0:v:0","-c:v",new[]{"libx264","h264_nvenc","h264_qsv"}[v[40]],
                        "-b:v",v[36]+"M","-pix_fmt","yuv420p","-r",(v[37]==0?fps:v[37]*30).ToString()]);
                    if(v[40]==0)args.AddRange(["-preset","ultrafast","-threads","2"]);
                    if(voice)args.AddRange(["-map","1:a:0","-c:a","aac","-b:a",new[]{"128k","192k","256k","320k"}[v[38]]]);
                    if(v[39]==1)args.AddRange(["-movflags","+frag_keyframe+empty_moov"]);
                    args.Add(path+(v[39]==0?".mkv":".mp4"));
                }
                if(!picture || v[35]==3)
                    args.AddRange(["-map",picture?"1:a:0":"0:a:0","-c:a","pcm_s24le",path+".wav"]);
                var proc=StudioFiles.Start(args.ToArray());
                encoder=proc;RecordNote="Recording in Videos / AlphaCam";
                _=MonitorEncoder(proc);
            }catch(Exception e){RecordNote="Failed • "+e.Message;}
        }
        Notify();
    }
    async Task MonitorEncoder(Process proc){
        await proc.WaitForExitAsync().ConfigureAwait(false);
        lock(this){
            if(encoder==proc){
                encoder=null;RecordNote="Failed • Check FFmpeg, available space, capture devices and encoder.";
            }else if(proc.ExitCode!=0 && encoder==null)RecordNote="Failed • Check the output file and encoder.";
        }
        proc.Dispose();
        Notify();
    }
    public void Stop(){
        lock(this){
            if(encoder==null)return;
            var proc=encoder;encoder=null;
            RecordNote="Stopped • Check Videos / AlphaCam";
            try{proc.StandardInput.WriteLine("q");proc.StandardInput.Flush();}catch{}
            _=Task.Run(async()=>{
                await Task.Delay(5000);
                try{if(!proc.HasExited)proc.Kill();}catch{}
            });
        }
        Notify();
    }
}
