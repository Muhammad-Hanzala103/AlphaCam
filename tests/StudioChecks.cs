using AlphaCam;
using System.Diagnostics;
static class StudioChecks {
    public static void Run(Action<bool,string> check){
        var bus=new StudioBus();
        check(bus.Value.Values[35]==1,"recording defaults to video only");
        using(var host=new SettingsPages()){
            int builds=0,updates=0;
            var tabs=Enumerable.Range(0,9).Select(_=>new SettingsPage()).ToArray();
            foreach(var page in tabs){
                host.Controls.Add(page);
                page.Build=()=>{
                    builds++;
                    page.Controls.Add(new SliderRow(2,0,_=>{},()=>{}));
                };
                page.Sync+=()=>updates++;
            }
            host.CreateControl();
            foreach(var control in tabs.SelectMany(page=>page.Warmup()))_ = control.Handle;
            check(tabs.All(page=>!page.Visible && page.Controls[0].IsHandleCreated) && updates==0,
                "Preparing native sliders keeps hidden pages out of view");
            var handles=tabs.Select(page=>page.Controls[0].Handle).ToArray();
            for(int i=0;i<270;i++){
                var page=tabs[i%tabs.Length];
                host.SelectPage(page);
                host.SelectPage(page);
                if(host.ActivePage!=page || !page.Visible || tabs.Count(t=>t.Visible)!=1 ||
                    page.Controls[0].Handle!=handles[i%tabs.Length])
                    throw new Exception("Settings transition left incorrect pages visible");
            }
            check(builds==9 && updates==270,"270 settings switches reuse pages and sync only the selected page");
        }
        check(Effects.Help.Length==Effects.Dials.Length && Effects.Help.All(x=>x.Length>20),"one explanation for each dial");
        SliderChecks.Run(check);
        for(int mode=0;mode<Effects.Scenes.Length;mode++){
            var result=bus.Value.Scene(mode).Values;
            check(result[56]==0 && result[13]==100,"preset keeps full view "+mode);
        }
        bus.Set(51,2);bus.Set(56,2);bus.Set(13,149);bus.Set(42,12);bus.Set(43,8);bus.Set(20,3);
        bus.Set(-5,0);
        check(bus.Value.Values[51]==2 && bus.Value.Values[56]==0 && bus.Value.Values[13]==100 &&
            bus.Value.Values[42]==0 && bus.Value.Values[43]==0,"full frame preserves focus");
        bus.Set(0,1);bus.Set(57,36);bus.Set(-4,5);
        check(!bus.Value.Video && bus.Value.Values[51]==1 && bus.Value.Values[20]==3,"original camera preserves voice");
        bus.Set(-3,0);
        var legacy=bus.Value.Packet(1,0);
        var extended=bus.Value.Packet(1,0,true);
        check(legacy.Length==224 && Wire.Int(legacy,16)==50 && Wire.Int(legacy,20)==6,"legacy packet framing");
        check(extended.Length==272 && Wire.Int(extended,16)==62 && legacy.AsSpan(24).SequenceEqual(extended.AsSpan(24,200)),"negotiated studio layout");
        using(var packed=new MemoryStream()){
            var raw=new byte[65536];
            Array.Fill(raw,(byte)235,10000,24000);
            using(var zip=new System.IO.Compression.ZLibStream(packed,System.IO.Compression.CompressionLevel.Fastest,true))zip.Write(raw);
            var decoded=new byte[raw.Length];
            Receiver.DecodeMatte(packed.ToArray(),(int)packed.Length,decoded);
            check(decoded.SequenceEqual(raw),"compressed portrait mask round trip");
            bool limited=false;
            try{Receiver.DecodeMatte(packed.ToArray(),(int)packed.Length,new byte[1024]);}
            catch(InvalidDataException){limited=true;}
            check(limited,"reject oversize portrait data");
        }
        bus.Set(20,6);bus.Set(36,24);
        for(int mode=0;mode<5;mode++){
            bus.Set(-4,mode);
            check(bus.Value.Values[20]==6 && bus.Value.Values[36]==24,"mode preserves voice and recording");
        }
        bus.Set(-3,0);
        using var mixer=new Mixer(bus);
        int w=1280,h=720;
        var frame=new byte[w*h*3/2];Array.Fill(frame,(byte)128);
        check(ReferenceEquals(frame,mixer.Process(frame,w,h,60,60)),"bypass does not copy frames");
        int[] eyes=[2000,1800,5400,7200,3000,3450,4260,3450,3100,3450,4360,3450,680,680,330,330,0,0,0,0];
        bus.Tracking=eyes;bus.TrackingTime=Environment.TickCount64;
        bus.Set(61,1);bus.Set(57,40);
        var beauty=mixer.Process(frame,w,h,60,60);
        check(beauty[320*w+460]>128 && beauty[0]==128,"face style bounded by tracked region");
        bus.TrackingTime-=1000;
        check(mixer.Process(frame,w,h,60,60)[320*w+460]==128,"expired face is ignored");
        bus.TrackingTime=Environment.TickCount64;bus.Set(56,2);
        for(int step=0;step<8;step++){
            bus.TrackingTime=Environment.TickCount64;
            mixer.Process(frame,w,h,60,60);
        }
        check(bus.ViewZoom>100 && bus.ViewX<0,"off center face drives crop");
        bus.Set(-3,0);
        mixer.Process(frame,w,h,60,60);
        check(bus.ViewZoom==100 && bus.ViewX==0,"crop cleared on bypass");
        bus.Set(58,100);bus.TrackingTime=Environment.TickCount64;
        int eye=248*w+384;
        frame[eye]=40;
        var corrected=mixer.Process(frame,w,h,30,30);
        check(corrected[eye]!=40 && corrected[0]==128,"limited iris shift");
        frame[eye]=128;
        bus.Set(-3,0);bus.Set(59,1);
        for(int gesture=1;gesture<=3;gesture++){
            eyes[16]=gesture;eyes[17]=eyes[18]=5000;
            bus.TrackingTime=Environment.TickCount64+gesture;
            check(mixer.Process(frame,w,h,30,30).Any(x=>x!=128),"gesture reaches camera "+gesture);
        }
        bus.Set(-3,0);mixer.Suspend();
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
        var hd=new byte[1920*1080*3/2];
        Array.Fill(hd,(byte)128);
        bus.Set(0,1);bus.Set(1,1);
        mixer.Process(hd,1920,1080,60,60);
        var boundary=new byte[65536];
        for(int y=0;y<256;y++)for(int x=0;x<256;x++)boundary[y*256+x]=(byte)Math.Clamp(900-Math.Abs(x-128)*10,0,255);
        bus.Mask=boundary;
        clock.Restart();
        for(int i=0;i<24;i++){
            bus.MaskTime=Environment.TickCount64;
            var result=mixer.Process(hd,1920,1080,60,60);
            if(result[0]!=128 || result[^1]!=128)throw new Exception("HD blur edges");
        }
        Console.WriteLine($"1080p synthetic blur mean {clock.Elapsed.TotalMilliseconds/24:F2} ms");
        mixer.Suspend();bus.Set(-3,0);
        var files=Directory.CreateTempSubdirectory("AlphaScene");
        try{
            string path=Path.Combine(files.FullName,"scene.png");
            using(var image=new Bitmap(64,64)){
                using(var g=Graphics.FromImage(image))g.Clear(Color.White);
                image.Save(path,System.Drawing.Imaging.ImageFormat.Png);
            }
            bus.Files=new(Photo:path);bus.Set(0,4);bus.Set(1,1);
            mixer.Process(frame,w,h,30,30);
            bus.Mask=new byte[65536];bus.MaskTime=Environment.TickCount64;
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
