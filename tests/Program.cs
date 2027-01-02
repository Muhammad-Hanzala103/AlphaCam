using AlphaCam;
using System.Buffers.Binary;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Diagnostics;
using System.Security.Authentication;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;

static void Check(bool b,string name){if(!b)throw new Exception(name);Console.WriteLine("PASS "+name);}
static void Reject(Action action,string name){try{action();}catch(InvalidDataException){Check(true,name);return;}throw new Exception(name);}
if(args.Length==1 && args[0]=="core"){
    CoreChecks.Run(Check);
    StudioChecks.Run(Check);
    return;
}
var rotationHeader=new byte[38];
rotationHeader[37]=4;
Reject(()=>Wire.Rotation(rotationHeader),"reject invalid orientation");
Check(Wire.Rotation(new byte[37])==0 && Wire.Rotation(new byte[25])==0,"older clients use landscape");
var header=new byte[25]; header[20]=1;header[24]=10;
Reject(()=>Wire.Header(header,12,0,-1),"stale generation");
Reject(()=>Wire.Header(header,0,1,-1),"sequence gap");
Reject(()=>Wire.Header(header,0,0,0),"timestamp replay");
Reject(()=>Wire.Dimensions(8192,8192),"oversize dimensions");
header[21]=1;Reject(()=>Wire.Header(header,0,0,-1),"frame limit");
Reject(()=>Receiver.Command(1,1080,41),"reject bitrate above limit");
Reject(()=>Receiver.Command(1,720,1),"reject bitrate below limit");
Reject(()=>Receiver.Command(1,480,5),"reject invalid resolution");
Check(Receiver.Command(32,720,0).Length==16,"automatic target");
Reject(()=>Receiver.Command(1,1080,40,50),"reject invalid FPS");
bool combinedProtocol=args.Contains("combined");
bool soundTest=args[0]=="sound";
bool modern=args.Contains("60") || soundTest;
int rate=modern?60:30;
using var mutex=new Mutex(true,@"Local\AlphaCam.Producer",out bool first);
if(!first)throw new Exception("Close AlphaCam before testing.");
var folder=Directory.CreateTempSubdirectory("AlphaCamTest");
try{
using var id=new Identity(folder.FullName);
var studio=new StudioBus(folder.FullName);
using var store=new FrameStore();
int observed=0;
using var rx=new Receiver(IPAddress.Loopback,id,store,Console.WriteLine,_=>false,b=>{
    if(b==null)return;
    Interlocked.Exchange(ref observed,Math.Max(b.Height,b.Width)<1280?-1:b.Height>b.Width?1:2);b.Dispose();
},studio:studio);
var secret=RandomNumberGenerator.GetBytes(32);
SslStream Start(byte[] invite,byte[] key,bool v2=false){
    var socket=new TcpClient("127.0.0.1",Receiver.Port);
    if(args.Contains("studio")){
        socket.ReceiveTimeout=4000;
        var raw=socket.GetStream();
        raw.Write("ACP1"u8);
        byte[] length=new byte[4];raw.ReadExactly(length);
        int n=Wire.Int(length,0);
        Check(n>=128 && n<=8192,"bounded public certificate");
        byte[] cert=new byte[n];raw.ReadExactly(cert);
        Check(Convert.ToHexString(SHA256.HashData(cert))==id.Pin,"discovered certificate matches paired fingerprint");
    }
    var stream=new SslStream(socket.GetStream(),false,(_,cert,_,_)=>cert?.GetCertHashString(HashAlgorithmName.SHA256)==id.Pin);
    stream.ReadTimeout=4000;
    stream.AuthenticateAsClient("AlphaCam",null,args.Contains("tls12")?SslProtocols.Tls12:SslProtocols.Tls12|SslProtocols.Tls13,false);
    stream.Write(v2?(modern?(args.Contains("studio")?"AC07"u8:combinedProtocol?"AC06"u8:"AC05"u8):"AC03"u8):"AC01"u8);stream.WriteByte(1);stream.Write(invite);stream.Write(key);
    return stream;
}
using(var bad=Start(new byte[32],secret))Check(bad.ReadByte()==0,"invalid invitation");
var token=Convert.FromHexString(rx.Payload.Split('|')[4]);
if(soundTest){
    using var audio=Start(token,secret,true);
    Check(audio.ReadByte()==1,"audio peer");
    audio.ReadExactly(header.AsSpan(0,8));
    byte[] size=new byte[8];Put(size,0,1920);Put(size,4,1080);
    audio.Write(size);audio.WriteByte(2);
    if(args.Contains("studio")){
        byte[] greeting=new byte[24+4*50];
        audio.ReadExactly(greeting);
        Check(Wire.Int(greeting,12)==8 && Wire.Int(greeting,16)==50,"studio starts with compatible control count");
        audio.WriteByte(4);
        byte[] snapshot=new byte[24+4*Effects.Dials.Length];
        audio.ReadExactly(snapshot);
        Check(Wire.Int(snapshot,16)==Effects.Dials.Length,"phone negotiates full control set");
        Check(Wire.Int(snapshot,20)==6 && Wire.Int(snapshot,8)==0,"phone controls start with recording locked");
        audio.WriteByte(2);Put(size,0,20);Put(size,4,5);audio.Write(size);
        audio.ReadExactly(snapshot);
        Check(rx.Studio.Value.Values[20]==5 && Wire.Int(snapshot,104)==5,"phone gain acknowledged on PC");
        rx.Studio.Set(2,33);audio.ReadExactly(snapshot);
        Check(Wire.Int(snapshot,32)==33,"PC relight synchronized to phone");
    }
    VoiceCheck.Run(rx,audio,args.Contains("cable"));
    return;
}
var path=args[0];
int width=int.Parse(args[1]),height=width==1280?720:1080;
byte[] probe=new byte[width*height*3/2],turned=new byte[probe.Length];
new Random(42).NextBytes(probe);
foreach(int turn in new[]{1,2,3}){
    Decoder.Rotate(probe,turned,width,height,turn);
    for(int plane=0;plane<2;plane++){
        int unit=plane+1,offset=plane*width*height,w=width/unit,h=height/unit;
        for(int y=0;y<h;y++)for(int x=0;x<w;x++){
            int dst=turn switch{1=>x*h+h-1-y,2=>w*h-1-y*w-x,_=>(w-1-x)*h+y};
            for(int c=0;c<unit;c++)if(probe[offset+(y*w+x)*unit+c]!=turned[offset+dst*unit+c])
                throw new Exception($"Bad rotation {turn}, plane {plane}, coordinate {x} {y}");
        }
    }
    Check(true,$"{width} by {height} luma and paired chroma rotation {turn*90}");
}
var speed=Stopwatch.StartNew();
for(int k=0;k<30;k++)Decoder.Rotate(probe,turned,width,height,1);
Console.WriteLine($"Mean rotation time on generated NV12 {height}p  {speed.Elapsed.TotalMilliseconds/30:F2} ms");
var annex=File.ReadAllBytes(path);
List<int> offsets=[];
for(int i=0;i<annex.Length-5;i++)if(annex[i]==0 && annex[i+1]==0 && annex[i+2]==0 && annex[i+3]==1 && (annex[i+4]&31)==9)offsets.Add(i);
offsets.Add(annex.Length);
Check(offsets.Count>60,"H264 test input");
using var client=Start(token,secret,true);
Check(client.ReadByte()==1,"TLS pairing");
client.ReadExactly(header.AsSpan(0,8));
static void Put(byte[] b,int pos,int value)=>BinaryPrimitives.WriteInt32BigEndian(b.AsSpan(pos),value);
byte[] dims=new byte[8];Put(dims,0,width);Put(dims,4,height);client.Write(dims);
Array.Resize(ref header,modern?40:38);
bool combined=args.Contains("combined");
byte[]? audioPacket=combined?VoiceCheck.Packet():null;
if(modern){client.WriteByte(combined?(byte)1:(byte)0);header[38]=60;header[39]=2;}
Put(header,25,height);Put(header,29,0);Put(header,33,4000000);
ProcessStartInfo ps=new("ffmpeg",$"-v error -f dshow -rtbufsize 48M -pixel_format nv12 -framerate {rate} -video_size {width}x{height} -i video=AlphaCam -frames:v 32 -f framemd5 -"){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true};
if(args.Length>2 && args[2]=="vcam"){
    ps.Arguments=ps.Arguments.Replace("video=AlphaCam","video=\"VCam Camera\"").Replace("-frames:v 32","-frames:v 120");
}
bool take=args.Contains("take");
bool vertical=args.Length>2 && args[2]=="portrait";
if(vertical)ps.Arguments=ps.Arguments.Replace($"{width}x{height}",$"{height}x{width}");
using var capture=combined?null:Process.Start(ps)!;
var log=capture?.StandardOutput.ReadToEndAsync();
long earlyVideo=0,earlyAudio=0;
var timer=Stopwatch.StartNew();
for(int i=0;i<(offsets.Count-1)*(args.Contains("vcam")?4:1);i++){
    int j=i%(offsets.Count-1); int len=offsets[j+1]-offsets[j];
    Put(header,8,i);BinaryPrimitives.WriteInt64BigEndian(header.AsSpan(12),i*1000000L/rate);
    header[20]=(byte)(i%rate==0?1:0);Put(header,21,len);
    header[37]=(byte)(i<48?(vertical?1:0):(vertical?0:3));
    if(take){
        header[37]=0;
        if(i==18){
            studio.Set(35,3);studio.Set(8,5);studio.Record(true,rx);
            Check(studio.Status==2,"start generated recording "+studio.RecordNote);
        }
        if(i==162)studio.Stop();
    }
    if(combined && i%6!=5){client.WriteByte(1);client.Write(audioPacket!);}
    if(combined && i==35){earlyAudio=rx.LastSound;earlyVideo=rx.LastFrame;}
    if(modern){client.WriteByte(0);header[39]=(byte)(2+(header[37]%2)+(combined?8:0)+(combined && i>=20 && i<46?16:0));}
    client.Write(header); client.Write(annex,offsets[j],len);
    if(combined && i==35){
        Check((rx.Flags&24)==24,"flash state from phone");
        rx.SetQuality(height,12,rate,5).GetAwaiter().GetResult();
        byte[] off=new byte[24];client.ReadExactly(off);Check(Wire.Int(off,20)==5,"flash off command");
    }
    if(combined && i==78)Check((rx.Flags&24)==8,"flash off confirmed");
    if(i==35)Check(Volatile.Read(ref observed)==(vertical?1:2),"initial preview aspect");
    if(i==78 && !take)Check(Volatile.Read(ref observed)==(vertical?2:1),"live orientation switch without reconnect");
    if(i==12){
        Check(SpinWait.SpinUntil(()=>rx.Current?.Height==height,5000),"receiver read height");
        rx.SetQuality(height,12,rate).GetAwaiter().GetResult();
        var control=new byte[modern?24:16];client.ReadExactly(control);
        if(modern){
            Check(Wire.Int(control,16)==60 && Wire.Int(control,20)==0,"60 FPS control");
            rx.SetQuality(height,12,rate,2).GetAwaiter().GetResult();
            client.ReadExactly(control);Check(Wire.Int(control,20)==2,"portrait command");
            if(combined){
                rx.SetQuality(height,12,rate,4).GetAwaiter().GetResult();
                client.ReadExactly(control);Check(Wire.Int(control,20)==4,"flash on command");
            }
        }
        Check(Wire.Long(control,0)==Wire.Long(header,0) && Wire.Int(control,8)==height && Wire.Int(control,12)==12,"authenticated bitrate command");
        Put(header,29,12);Put(header,33,12000000);
    }
    if(i==35)Check(SpinWait.SpinUntil(()=>rx.Current?.Target==12000000,2000),"new target echoed by test peer");
    Thread.Sleep((int)Math.Max(0,(i+1)*1000/rate-timer.ElapsedMilliseconds));
}
if(args.Length==2 && width==1920){
    var other=File.ReadAllBytes(".work/other.h264");
    rx.SetQuality(720,4).GetAwaiter().GetResult();
    byte[] request=new byte[16];client.ReadExactly(request);
    Check(Wire.Int(request,8)==720 && Wire.Int(request,12)==4,"live resolution control");
    Put(header,8,90);BinaryPrimitives.WriteInt64BigEndian(header.AsSpan(12),3000000);
    header[20]=1;Put(header,21,other.Length);Put(header,25,720);Put(header,29,4);Put(header,33,4000000);
    client.Write(header);client.Write(other);
    Check(SpinWait.SpinUntil(()=>rx.Current?.Height==720 && rx.Current?.Mbps==4,3000),"new resolution on same stream");
}
if(combined){
    Check(earlyAudio!=0 && earlyVideo!=0 && rx.LastSound>earlyAudio && rx.LastFrame>earlyVideo && rx.Sound!=null,
        "Simultaneous 1080p60 and Opus packets");
}else{
    Check(rx.Media==0 && rx.Sound==null && rx.LastSound==0 && rx.LastFrame!=0,
        "Video only delivers frames with no microphone or audio timestamps");
    if(modern){
        client.WriteByte(1);
        Check(SpinWait.SpinUntil(()=>!rx.Connected,2500) && rx.Sound==null && rx.LastSound==0,
            "Video only receiver rejects unexpected audio before reading its payload");
    }
}
if(take){
    Check(SpinWait.SpinUntil(()=>folder.GetFiles("*.mkv").Any(f=>f.Length>1024) &&
        folder.GetFiles("*.wav").Any(f=>f.Length>1024),5000),"separate MKV and WAV "+studio.RecordNote);
    foreach(var f in folder.GetFiles().Where(f=>f.Extension is ".mkv" or ".wav")){
        using var proc=Process.Start(new ProcessStartInfo("ffprobe"){
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,
            ArgumentList={"-v","error","-show_entries","stream=codec_name","-of","csv=p=0",f.FullName}})!;
        string streams=proc.StandardOutput.ReadToEnd();proc.WaitForExit();
        Check(f.Extension==".mkv"?streams.Contains("h264") && streams.Contains("aac"):streams.Contains("pcm_s24le"),"recorded streams "+f.Extension);
    }
}
client.Dispose();
if(capture!=null){
if(!capture.WaitForExit(4000)){capture.Kill();throw new Exception("Camera timeout");}
var hashes=log!.Result.Split('\n').Where(l=>l.StartsWith('0')).Select(l=>l.Split(',').Last().Trim()).Distinct().Count();
Check(hashes>15,$"{(vertical?"Portrait DirectShow":args.Contains("vcam")?"VCam":"DirectShow")} {height}p changing frames, {hashes} unique hashes");
}
using(var bad=Start(token,new byte[32]))Check(bad.ReadByte()==0,"invitation replay with different peer");
using(var good=Start(new byte[32],secret))Check(good.ReadByte()==1,"trusted reconnect");
rx.Dispose();rx.Worker?.Wait(3000);
}finally{folder.Delete(true);}



