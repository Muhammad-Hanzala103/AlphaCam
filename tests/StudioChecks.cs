using AlphaCam;
using System.Diagnostics;
static class StudioChecks {
    public static void Run(Action<bool,string> check){
        var bus=new StudioBus();
        using var mixer=new Mixer(bus);
        int w=1280,h=720;
        var frame=new byte[w*h*3/2];Array.Fill(frame,(byte)128);
        check(ReferenceEquals(frame,mixer.Process(frame,w,h,60,60)),"bypass does not copy frames");
        bus.Set(8,12);
        check(mixer.Process(frame,w,h,60,60)[0]==140,"exposure");
        bus.Set(8,0);bus.Set(0,6);
        for(int i=w*h;i<frame.Length;i+=2){frame[i]=42;frame[i+1]=26;}
        check(mixer.Process(frame,w,h,60,60)[0]==36,"green key removes green");
        bus.Set(0,2);bus.Set(1,1);bus.Mask=new byte[65536];bus.MaskTime=Environment.TickCount64;
        check(mixer.Process(frame,w,h,60,60)[0]==173,"phone matte removes background");
        Array.Fill(bus.Mask,(byte)255);
        check(mixer.Process(frame,w,h,60,60)[0]==128,"phone matte retains foreground");
        bus.Set(2,75);
        check(mixer.Process(frame,w,h,60,60)[0]>128,"subject relighting");
        bus.Set(0,1);bus.Set(2,0);
        var clock=Stopwatch.StartNew();
        for(int i=0;i<12;i++)mixer.Process(frame,w,h,60,60);
        Console.WriteLine($"720p cached matte blur mean {clock.Elapsed.TotalMilliseconds/12:F2} ms");
        bus.Set(-3,0);
        var files=Directory.CreateTempSubdirectory("AlphaScene");
        try{
            string path=Path.Combine(files.FullName,"scene.png");
            using(var image=new Bitmap(64,64)){
                using(var g=Graphics.FromImage(image))g.Clear(Color.White);
                image.Save(path,System.Drawing.Imaging.ImageFormat.Png);
            }
            bus.Files=new(Photo:path);bus.Set(0,4);bus.Set(1,1);
            bus.MaskTime=Environment.TickCount64;Array.Clear(bus.Mask);
            check(mixer.Process(frame,w,h,30,30)[0]==235,"photo background");
            string lut=Path.Combine(files.FullName,"tone.cube");
            File.WriteAllText(lut,"LUT_1D_SIZE 2\n0 0 0\n0.5 0.5 0.5\n");
            bus.Set(-3,0);bus.Files=new(Curve:lut);bus.Set(19,4);
            check(mixer.Process(frame,w,h,30,30)[0]==64,"custom tone curve");
            string movie=Path.Combine(files.FullName,"loop.mp4");
            using var make=StudioFiles.Start("-v","error","-f","lavfi","-i","color=white:s=320x180:r=15","-frames:v","10","-threads","1",movie);
            check(make.WaitForExit(8000) && make.ExitCode==0,"loop fixture");
            using var loop=new Backdrop(movie,w,h);
            check(SpinWait.SpinUntil(()=>loop.Latest()?[0]>220,8000),"looping MP4 backdrop");
        }finally{files.Delete(true);}
        bus.Set(-3,0);bus.Set(16,34);
        frame[0]=92;mixer.Process(frame,w,h,30,30);
        frame[0]=122;check(mixer.Process(frame,w,h,30,30)[0]==92,"delayed frame");
        bus.Set(-3,0);
        using(var ai=new PortraitModel()){
            ai.Sample(frame,w,h,100);
            var wait=Stopwatch.StartNew();
            while(!ai.Failed && ai.Current==null && wait.ElapsedMilliseconds<15000){
                Thread.Sleep(20);ai.Sample(frame,w,h,100);
            }
            check(ai.Current?.Length==65536,"local ONNX portrait mask");
        }
        var voice=new VoiceRack();
        var pcm=Enumerable.Repeat(.1f,960).ToArray();
        bus.Set(20,6);voice.Apply(pcm,bus.Value.Voice);
        check(Math.Abs(pcm[400]-.1995)<.001,"gain");
        bus.Set(33,1);bus.Set(25,-18);voice.Apply(pcm,bus.Value.Voice);
        check(pcm[100]<0 && pcm.Min()>-.127f,"polarity and limiter");
        for(int i=0;i<4;i++){
            bus.Set(-1,i);
            voice.Apply(pcm,bus.Value.Voice);
            check(pcm.All(float.IsFinite),"preset "+Effects.Voices[i]);
        }
        bool rejected=false;
        try{bus.Set(1,100);}catch(InvalidDataException){rejected=true;}
        check(rejected,"reject invalid synced control");
    }
}
