using System.Diagnostics;
using System.Buffers.Binary;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace AlphaCam;

internal class Identity : IDisposable {
    readonly string dir;
    public X509Certificate2 Certificate {get;}
    public string Pin => Convert.ToHexString(SHA256.HashData(Certificate.RawData));
    public byte[]? Peer {get;private set;}
    public Identity(string? folder=null){
        dir=folder??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AlphaCam");
        Directory.CreateDirectory(dir);
        if(!File.Exists(Path.Combine(dir,"identity.dat"))){
            using var key=RSA.Create(2048);
            CertificateRequest csr=new("CN=AlphaCam",key,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
            csr.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection{new Oid("1.3.6.1.5.5.7.3.1")},false));
            using var tmp=csr.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1),DateTimeOffset.UtcNow.AddYears(5));
            Save("identity.dat",tmp.Export(X509ContentType.Pfx));
        }
        Certificate=X509CertificateLoader.LoadPkcs12(Read("identity.dat"),null,X509KeyStorageFlags.UserKeySet);
        if(File.Exists(Path.Combine(dir,"peer.dat")))Peer=Read("peer.dat");
    }
    byte[] Read(string f)=>ProtectedData.Unprotect(File.ReadAllBytes(Path.Combine(dir,f)),null,DataProtectionScope.CurrentUser);
    void Save(string f,byte[] data){
        string target=Path.Combine(dir,f);
        File.WriteAllBytes(target+".tmp",ProtectedData.Protect(data,null,DataProtectionScope.CurrentUser));
        File.Move(target+".tmp",target,true);
    }
    public void Trust(byte[] secret){Save("peer.dat",secret);Peer=secret;}
    public void Forget(){ File.Delete(Path.Combine(dir,"peer.dat")); Peer=null; }
    public void Dispose()=>Certificate.Dispose();
}

internal sealed class Receiver : IDisposable {
    [System.Runtime.InteropServices.DllImport("AlphaCore", CallingConvention=System.Runtime.InteropServices.CallingConvention.Cdecl)]
    internal static extern int ac_preview_limit(int requested,int nominal,int frames,long elapsedMs);
    public const int Port=37921;
    readonly Identity id;
    readonly FrameStore store;
    readonly Action<string> report;
    readonly Func<string,bool> approve;
    readonly Action<Bitmap?> preview;
    readonly TcpListener? listener;
    readonly IPAddress local;
    readonly IPAddress? target;
    readonly IPAddress? mask;
    public bool Connected {get;private set;}
    public volatile bool PreviewEnabled=true;
    internal sealed record Quality(int Height,int Mbps,int Target,int Fps);
    bool fastMode;
    public volatile bool TorchControl,Extended,Reduce=false,Bridge=false,LowPower=false;
    public void TrimMemory(){
        lock(gate){Interlocked.Exchange(ref spare,null)?.Dispose();}
    }
    bool muted;
    public bool Muted{
        get{lock(gate)return muted;}
        set{lock(gate){if(!muted && value)Sound?.Silence();muted=value;}}
    }
    public volatile int Media,Flags;
    public volatile int PreviewLimit=30;
    public volatile PhoneAudio? Sound;
    public long LastFrame,LastSound;
    public bool IsLive=>Environment.TickCount64-Math.Max(Interlocked.Read(ref LastFrame),Interlocked.Read(ref LastSound))<750 && Connected;
    Bitmap? spare;
    public void Recycle(Bitmap b){
        lock(gate){
            if(stopped || Current==null)b.Dispose();
            else Interlocked.Exchange(ref spare,b)?.Dispose();
        }
    }
    public volatile Quality? Current;
    SslStream? channel;
    long sessionId;
    readonly SemaphoreSlim writes=new(1);
    internal static byte[] Command(long session,int height,int mbps,int fps=0){
        if(fps is not (0 or 30 or 60))throw new InvalidDataException("Invalid frame rate");
        if(height is not (720 or 1080) || (mbps!=0 && (mbps<2||mbps>40)))
            throw new InvalidDataException("Invalid video settings");
        byte[] data=new byte[fps==0?16:20];
        if(fps!=0)BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(16),fps);
        BinaryPrimitives.WriteInt64BigEndian(data,session);
        BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(8),height);
        BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(12),mbps);
        return data;
    }
    public async Task SetQuality(int height,int mbps,int fps=30,int action=0){
        if(fps is not (30 or 60))throw new InvalidDataException("Invalid frame rate");
        SslStream dest;long session;bool extended;
        lock(gate){
            if(stopped || channel==null || Current==null)throw new IOException("Start video from the updated phone first.");
            if(!fastMode && (fps!=30 || mbps>20))throw new IOException("Update the phone app to use these settings.");
            if(!fastMode)fps=0;
            extended=Extended;
            if(action is <0 or >5 || (action>=4 && !TorchControl) || (!extended && action!=0))throw new IOException("Phone update required");
            dest=channel;session=sessionId;
        }
        using var timeout=new CancellationTokenSource(2500);
        await writes.WaitAsync(timeout.Token).ConfigureAwait(false);
        try{
            byte[] data=Command(session,height,mbps,fps);
            if(extended){Array.Resize(ref data,24);BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(20),action);}
            await dest.WriteAsync(data,timeout.Token).ConfigureAwait(false);
        }
        finally{writes.Release();}
    }
    internal static void DecodeMatte(byte[] data,int count,byte[] target){
        using var input=new MemoryStream(data,0,count,false);
        using var zip=new System.IO.Compression.ZLibStream(input,System.IO.Compression.CompressionMode.Decompress);
        zip.ReadExactly(target);
        if(zip.ReadByte()!=-1)throw new InvalidDataException("Oversize matte");
    }
    internal readonly StudioBus Studio;
    volatile bool sync;
    public volatile bool Smart;
    public async Task FocusAt(double u,double v){
        using var timeout=new CancellationTokenSource(2000);
        await writes.WaitAsync(timeout.Token).ConfigureAwait(false);
        try{
            SslStream dest;long session;
            lock(gate){
                if(!Smart || stopped || channel==null || Current==null)throw new IOException("Update both apps for point focus.");
                dest=channel;session=sessionId;
            }
            byte[] data=new byte[24];
            BinaryPrimitives.WriteInt64BigEndian(data,session);
            BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(8),(int)Math.Round(Math.Clamp(u,0,1)*10000));
            BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(12),(int)Math.Round(Math.Clamp(v,0,1)*10000));
            BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(20),7);
            await dest.WriteAsync(data,timeout.Token);
        }finally{writes.Release();}
    }
    int dirty,writing;
    void SyncStudio(){
        if(!sync)return;
        Interlocked.Exchange(ref dirty,1);
        if(Interlocked.Exchange(ref writing,1)!=0)return;
        _=Task.Run(async()=>{
            try{
                while(sync && Interlocked.Exchange(ref dirty,0)!=0){
                    using var timeout=new CancellationTokenSource(2500);
                    await writes.WaitAsync(timeout.Token);
                    try{
                        SslStream? dest;long id;
                        lock(gate){dest=channel;id=sessionId;}
                        if(sync && dest!=null)await dest.WriteAsync(Studio.Value.Packet(id,Studio.Status,Smart),timeout.Token);
                    }finally{writes.Release();}
                }
            }catch(Exception){report("Studio sync interrupted. Reconnect the phone.");}
            finally{
                Interlocked.Exchange(ref writing,0);
                if(sync && dirty!=0)SyncStudio();
            }
        });
    }
    readonly object gate=new();
    TcpClient? client;
    volatile bool stopped;
    readonly byte[] invitation=RandomNumberGenerator.GetBytes(32);
    readonly long expires=Environment.TickCount64+180000;
    public int Remaining=>(int)Math.Max(0,(expires-Environment.TickCount64)/1000);
    public string Payload => $"AC1|{local}|{Port}|{id.Pin}|{Convert.ToHexString(invitation)}";
    public Task? Worker;
    public Receiver(IPAddress address,Identity identity,FrameStore frames,Action<string> status,Func<string,bool> confirm,Action<Bitmap?> image, IPAddress? phone=null,IPAddress? subnet=null,bool reduce=false,bool bridge=false,bool silence=false,int limit=30,StudioBus? studio=null){
        Studio=studio??new();Studio.Changed+=SyncStudio;
        Reduce=reduce;Bridge=bridge;muted=silence;PreviewLimit=limit;
        id=identity;store=frames; report=status; approve=confirm;preview=image;
        local=address;target=phone;mask=subnet;
        if(IPAddress.IsLoopback(address)){
            listener=new(address,Port);
            listener.Server.ExclusiveAddressUse=true;
            listener.Start(2);
        }
        Worker=Task.Factory.StartNew(Run,TaskCreationOptions.LongRunning);
    }
    static uint Ip(IPAddress a)=>System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(a.GetAddressBytes());
    public static bool Within(IPAddress ip,IPAddress local,IPAddress mask)=>
        ip.AddressFamily==AddressFamily.InterNetwork && !ip.Equals(local) && !IPAddress.IsLoopback(ip) &&
        ((Ip(local)^Ip(ip))&Ip(mask))==0 && (Ip(ip)&~Ip(mask))!=0 && (Ip(ip)&~Ip(mask))!=~Ip(mask);
    IPAddress? lastPhone;
    int attempts;
    IPAddress? FindPhone(){
        var preferred=target??lastPhone;
        if(preferred!=null && (mask==null || attempts++%3!=2))return preferred;
        if(mask==null)return null;
        using var udp=new UdpClient(new IPEndPoint(local,0));
        udp.EnableBroadcast=true;
        udp.Client.ReceiveTimeout=850;
        byte[] group=new byte[4];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(group,Ip(local)|~Ip(mask));
        udp.Send("ALPHACAM_FIND_2"u8,new IPEndPoint(new IPAddress(group),Port+1));
        IPEndPoint source=new(IPAddress.Any,0);
        try{
            var msg=udp.Receive(ref source);
            if(msg.AsSpan().SequenceEqual("ALPHACAM_HERE_2"u8) && source.Port==Port+1 && Within(source.Address,local,mask))
                return source.Address;
        }catch(SocketException){}
        return null;
    }
    TcpClient Dial(){
        while(!stopped){
            try{
                var remote=FindPhone();
                if(remote!=null && mask!=null && Within(remote,local,mask)){
                    var c=new TcpClient(new IPEndPoint(local,0));
                    try{
                        using var timeout=new CancellationTokenSource(2000);
                        c.ConnectAsync(remote,Port,timeout.Token).AsTask().GetAwaiter().GetResult();
                        return c;
                    }catch{c.Dispose();throw;}
                }
            }catch(Exception e) when(e is SocketException or OperationCanceledException){}
            Thread.Sleep(350);
        }
        throw new OperationCanceledException();
    }
    void Run(){
        while(!stopped){
            try{
                using var c=listener!=null?listener.AcceptTcpClient():Dial();
                lock(gate){if(stopped)return;client=c;}
                c.NoDelay=true;
                c.ReceiveTimeout=8000;c.SendTimeout=3000;
                var transport=c.GetStream();
                // Older clients begin with a TLS ClientHello. Updated clients
                // request the public certificate to initialize Android's trust store.
                byte[] marker=new byte[4];
                if(c.Client.Receive(marker,0,1,SocketFlags.Peek)!=1)throw new EndOfStreamException();
                if(marker[0]=='A'){
                    transport.ReadExactly(marker);
                    if(!marker.AsSpan().SequenceEqual("ACP1"u8))throw new InvalidDataException("Invalid certificate request");
                    byte[] certificate=id.Certificate.RawData;
                    BinaryPrimitives.WriteInt32BigEndian(marker,certificate.Length);
                    transport.Write(marker);transport.Write(certificate);
                }
                using var tls=new SslStream(transport,false);
                tls.AuthenticateAsServer(id.Certificate,false,SslProtocols.Tls12|SslProtocols.Tls13,false);
                byte[] hello=new byte[69];
                tls.ReadExactly(hello);
                bool modernStudio=hello.AsSpan(0,4).SequenceEqual("AC07"u8);
                TorchControl=modernStudio || hello.AsSpan(0,4).SequenceEqual("AC06"u8);
                Extended=TorchControl || hello.AsSpan(0,4).SequenceEqual("AC05"u8);
                bool fast=Extended||hello.AsSpan(0,4).SequenceEqual("AC04"u8);
                bool orientation=fast||hello.AsSpan(0,4).SequenceEqual("AC03"u8);
                bool controls=orientation||hello.AsSpan(0,4).SequenceEqual("AC02"u8);
                if(!controls && !hello.AsSpan(0,4).SequenceEqual("AC01"u8)) throw new InvalidDataException("Unsupported app version.");
                byte[] secret=hello[37..69];
                bool fresh=id.Peer==null;
                bool ok=fresh ? Remaining>0 && (hello[4] switch {
                    1=>CryptographicOperations.FixedTimeEquals(hello.AsSpan(5,32),invitation),
                    2=>approve(Convert.ToHexString(SHA256.HashData(secret))[..8]),
                    _=>false
                }): CryptographicOperations.FixedTimeEquals(secret,id.Peer!);
                if(!ok || stopped || (fresh && Remaining==0)){
                    tls.WriteByte(0);
                    throw new InvalidDataException("Phone declined. Check the pairing or choose Forget on both devices.");
                }
                lock(gate){
                    if(stopped)return;
                    if(fresh)id.Trust(secret);
                }
                byte[] g=RandomNumberGenerator.GetBytes(8);
                tls.WriteByte(1);tls.Write(g);
                Connected=true;LowPower=false;
                if(listener==null && c.Client.RemoteEndPoint is IPEndPoint ep)lastPhone=ep.Address;
                report("Phone trusted   •   Waiting for camera");
                lock(gate){fastMode=fast;sessionId=Wire.Long(g,0);channel=controls?tls:null;}
                Smart=false;sync=modernStudio;SyncStudio();
                Receive(tls,sessionId,controls,orientation,fast);
            }catch(Exception e) when(!stopped){
                report(e is InvalidDataException?e.Message:
                    e is System.Runtime.InteropServices.COMException ? $"Decoder error  {e.HResult:X8}. Try 720p." :
                    e is AuthenticationException ? "TLS handshake failed. Update both apps to 0.9.1 or re-pair." :
                    e is EndOfStreamException ? "Phone closed connection. Check pairing and restart on the phone." :
                    "Waiting for phone   •   Start again on the phone");
            }catch(Exception) when(stopped){return;}
            finally{
                lock(gate){
                    sync=false;
                    if(!stopped)Studio.Disconnect();
                    client=null;Connected=false;LowPower=true;Current=null;channel=null;
                    Smart=false;Media=Flags=0;Sound?.Dispose();Sound=null;TorchControl=false;Extended=false;
                    Interlocked.Exchange(ref LastFrame,0);Interlocked.Exchange(ref LastSound,0);
                    Interlocked.Exchange(ref spare,null)?.Dispose();
                    if(!stopped){store.Black();preview(null);}
                }
            }
        }
    }
    void Receive(Stream s,long generation,bool controls,bool orientation,bool fast){
        var dims=new byte[8]; s.ReadExactly(dims);
        (int w,int h)=Wire.Dimensions(Wire.Int(dims,0),Wire.Int(dims,4));
        Media=Extended?s.ReadByte():0;
        if(Media is <0 or >2)throw new InvalidDataException("Invalid media selection");
        PhoneAudio? sound;
        lock(gate){
            if(stopped)return;
            Sound=sound=Media==0?null:new PhoneAudio();
        }
        using var mixer=new Mixer(Studio);
        byte[] opus=new byte[800];byte[]? matte=null,packed=null;
        long window=Environment.TickCount64;int edits=0,mattes=0,tracks=0;long lastHello=0;
        Decoder? active=null;
        int currentFps=30;
        bool needKey=false;
        try{
        byte[] buf=Media==2?[]:new byte[Wire.Max],header=new byte[Extended?40:fast?39:orientation?38:controls?37:25];
        int seq=0,count=0,decoded=0;
        long bytes=0,last=-1,draw=0;
        int adaptiveLimit=60;
        var time=Stopwatch.StartNew();
        while(!stopped){
            if(Extended){
                int kind=s.ReadByte();
                if(kind<0)throw new EndOfStreamException();
                if(sync && kind is >=2 and <=6){
                    if(Environment.TickCount64-window>=1000){edits=mattes=tracks=0;window=Environment.TickCount64;}
                    if(kind==4){
                        if(++lastHello>8)throw new InvalidDataException("Repeated studio greeting");
                        Smart=true;SyncStudio();
                    }else if(kind==5 && Smart && Media!=2){
                        if(++tracks>30)throw new InvalidDataException("Too many tracking updates");
                        s.ReadExactly(header);
                        int[] points=new int[20];
                        for(int i=0;i<20;i++){
                            points[i]=BinaryPrimitives.ReadUInt16BigEndian(header.AsSpan(2*i));
                            if(points[i]>10000)throw new InvalidDataException("Invalid tracking location");
                        }
                        if(points[16]>3 || points[19]>1)throw new InvalidDataException("Unknown tracking data");
                        Studio.Tracking=points;Studio.TrackingTime=Environment.TickCount64;
                    }else if(kind==2){
                        if(++edits>120)throw new InvalidDataException("Too many studio edits");
                        s.ReadExactly(header.AsSpan(0,8));
                        int index=Wire.Int(header,0),value=Wire.Int(header,4);
                        lock(gate){
                            if(stopped)return;
                            if(index==-2 && value is 0 or 1){Studio.Record(value==1,this,true);SyncStudio();}
                            else if((index>=-1 && index<(Smart?Effects.Dials.Length:50)) || (Smart && index==-4))Studio.Set(index,value);
                            else throw new InvalidDataException("Invalid control");
                        }
                    }else{
                        if(kind!=3 && !(Smart && kind==6))throw new InvalidDataException("Unsupported studio packet");
                        if(++mattes>25 || Media==2)throw new InvalidDataException("Invalid portrait update");
                        matte??=new byte[65536];
                        if(kind==3)s.ReadExactly(matte);
                        else{
                            s.ReadExactly(header.AsSpan(0,2));
                            int length=BinaryPrimitives.ReadUInt16BigEndian(header);
                            if(length==0)throw new InvalidDataException("Empty matte");
                            packed??=new byte[65536];s.ReadExactly(packed.AsSpan(0,length));
                            DecodeMatte(packed,length,matte);
                        }
                        if(stopped)return;
                        Studio.Mask=matte;Studio.MaskTime=Environment.TickCount64;
                    }
                    continue;
                }
                if(kind==1 && sound!=null){
                    s.ReadExactly(opus);
                    lock(gate){
                        if(stopped)return;
                        sound.Push(opus,Reduce,Bridge,muted,Studio.Value);
                    }
                    Interlocked.Exchange(ref LastSound,Environment.TickCount64);
                    if(Media==2 && time.ElapsedMilliseconds>=1000){
                        report("Microphone   •   Opus   •   48 kHz mono   •   320 kbps");
                        time.Restart();
                    }
                    continue;
                }
                if(kind!=0 || Media==2)throw new InvalidDataException("Unexpected media packet");
            }
            s.ReadExactly(header);
            if(Extended){
                if(header[39]>(TorchControl?31:7) || (header[39]&24)==16)throw new InvalidDataException("Invalid camera state");
                Flags=header[39];
            }
            int n=Wire.Header(header,generation,seq++,last);
            int turns=Wire.Rotation(header);
            last=Wire.Long(header,12);
            if(controls){
                int nominal=fast?header[38]:30;
                if(nominal is not (30 or 60))throw new InvalidDataException("Invalid FPS from camera.");
                int height=Wire.Int(header,25), mbps=Wire.Int(header,29), targetBps=Wire.Int(header,33);
                if(height is not (720 or 1080) || (mbps!=0 && (mbps<2||mbps>40)) || targetBps is <100000 or >50000000)
                    throw new InvalidDataException("Invalid camera settings.");
                if(height!=h || nominal!=currentFps){
                    if(header[20]!=1)throw new InvalidDataException("Mode change requires an AVC keyframe.");
                    active?.Dispose();active=null;
                    h=height;w=h*16/9;currentFps=nominal;
                    time.Restart();bytes=0;count=decoded=0;draw=0;
                }
                var previous=Current;
                if(previous==null || previous.Height!=height || previous.Mbps!=mbps || previous.Target!=targetBps || previous.Fps!=nominal)
                    Current=new(height,mbps,targetBps,nominal);
            }
            s.ReadExactly(buf.AsSpan(0,n));
            if(buf[0]!=0 || buf[1]!=0 || (buf[2]!=1 && (buf[2]!=0||buf[3]!=1))) throw new InvalidDataException("Expected AVC Annex B video.");
            count++;bytes+=n;
            if(needKey && header[20]!=1)continue;
            needKey=false;
            active??=new Decoder(w,h,true,currentFps);
            bool ready;
            long pts;
            try{ready=active.Decode(buf,n,last,out pts);}
            catch(System.Runtime.InteropServices.COMException) when(active.Hardware){
                active.Dispose();
                active=new Decoder(w,h,false,currentFps);
                if(header[20]!=1){needKey=true;continue;}
                ready=active.Decode(buf,n,last,out pts);
            }
            if(ready){
                var frame=active.Orient(turns);
                if(!LowPower || Studio.Status==2 || Studio.Value.Video)
                    frame.Buffer=mixer.Process(frame.Buffer,frame.Width,frame.Height,currentFps,adaptiveLimit);
                else mixer.Suspend();
                lock(gate){
                    if(stopped)return;
                    if(Studio.Width!=0 && (Studio.Width!=frame.Width || Studio.Height!=frame.Height || Studio.Fps!=currentFps))Studio.Stop();
                    Studio.Width=frame.Width;Studio.Height=frame.Height;Studio.Fps=currentFps;
                    store.Publish(frame.Buffer,frame.Width,frame.Height,pts,currentFps);
                    Interlocked.Exchange(ref LastFrame,Environment.TickCount64);
                    decoded++;
                }
                long now=Stopwatch.GetTimestamp();
                int previewRate=Math.Min(PreviewLimit,adaptiveLimit);
                if(!LowPower && PreviewEnabled && previewRate>0 && (draw==0 || Stopwatch.GetElapsedTime(draw,now).TotalMilliseconds>=870.0/previewRate)){
                    draw=now;
                    var img=Decoder.Preview(frame.Buffer,frame.Width,frame.Height,Interlocked.Exchange(ref spare,null));
                    lock(gate){ if(stopped){img.Dispose();return;} preview(img); }
                }
            }
            if(time.ElapsedMilliseconds>=1000){
                adaptiveLimit=ac_preview_limit(60,currentFps,decoded,time.ElapsedMilliseconds);
                double t=time.Elapsed.TotalSeconds;
                report($"{(active.Hardware?"GPU":"CPU")}   •   {h}p   •   {(turns%2==1?"Portrait":"Landscape")}   •   {decoded/t:F1} / {currentFps} FPS   •   {bytes*8/t/1e6:F1} Mbps");
                if(decoded==0 && seq>60)throw new InvalidDataException("No decoded frames. Restart at 720p.");
                time.Restart();bytes=0;count=decoded=0;
            }
        }
        }finally{active?.Dispose();}
    }
    public void Dispose(){
        lock(gate){
            if(stopped)return;
            sync=false;Studio.Changed-=SyncStudio;Studio.Disconnect();
            stopped=true;Sound?.Dispose();Sound=null;Interlocked.Exchange(ref spare,null)?.Dispose();listener?.Stop();client?.Dispose();
            store.Black();preview(null);
        }
    }
}

internal sealed class Usb : IDisposable {
    static readonly string adb=File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),@"Android\Sdk\platform-tools\adb.exe"))
        ?Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),@"Android\Sdk\platform-tools\adb.exe"):"adb.exe";
    readonly string serial;
    readonly string remote;
    readonly CancellationTokenSource stop=new();
    readonly object control=new();
    bool owned;
    public static string PhoneAddress(){
        try{
            string output=Run("-d","shell","ip","-4","-o","addr","show","wlan0");
            return System.Text.RegularExpressions.Regex.Match(output,@"inet (\d+\.\d+\.\d+\.\d+)/").Groups[1].Value;
        }catch{return "";}
    }
    static string Run(params string[] args){
        ProcessStartInfo psi=new(adb){CreateNoWindow=true,UseShellExecute=false,RedirectStandardOutput=true,RedirectStandardError=true};
        foreach(string a in args)psi.ArgumentList.Add(a);
        using var p=Process.Start(psi)!;
        var result=p.StandardOutput.ReadToEndAsync();var err=p.StandardError.ReadToEndAsync();
        if(!p.WaitForExit(6000)){p.Kill();throw new IOException("USB timed out. Unlock the phone and check the cable.");}
        if(p.ExitCode!=0)throw new IOException("USB tunnel unavailable. Check trust and the selected phone.");
        return result.Result.Trim();
    }
    public static List<(string id,string state)> Devices()=>Run("devices","-l").Split('\n').Select(l=>l.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries))
        .Where(a=>a.Length>=2 && a[1] is "device" or "unauthorized" or "offline" && !a[0].Contains(':') && !a[0].StartsWith("emulator-") && !a[0].Contains("._adb"))
        .Select(a=>(a[0],a[1])).ToList();
    public Usb(string device){
        serial=device;
        if(Run("-s",serial,"get-devpath").StartsWith("usb:")==false && Run("-d","get-serialno")!=serial)
            throw new IOException("Select a USB device.");
        remote=$"tcp:{Receiver.Port}";
        Ensure();
        _=Watch();
    }
    bool Mapped()=>Run("-s",serial,"reverse","--list").Split('\n').Any(l=>l.Trim().EndsWith($" {remote} {remote}"));
    void Ensure(){
        lock(control){
            if(stop.IsCancellationRequested)return;
            if(Mapped())return;
            Run("-s",serial,"reverse","--no-rebind",remote,remote);
            owned=true;
        }
    }
    async Task Watch(){
        while(!stop.IsCancellationRequested){
            try{await Task.Delay(4000,stop.Token).ConfigureAwait(false);Ensure();}
            catch(OperationCanceledException){return;}
            catch(IOException){owned=false;}
            catch(System.ComponentModel.Win32Exception){return;}
        }
    }
    public void Dispose(){
        stop.Cancel();
        lock(control){
            try{if(owned && Mapped())Run("-s",serial,"reverse","--remove",remote);}
            catch(Exception e) when(e is IOException or System.ComponentModel.Win32Exception){}
        }
    }
}
