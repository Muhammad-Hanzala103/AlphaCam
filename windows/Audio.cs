using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using NAudio.Wave;

namespace AlphaCam;

internal sealed class PhoneAudio : IDisposable {
    [DllImport("AlphaOpus",CallingConvention=CallingConvention.Cdecl)] static extern IntPtr opus_decoder_create(int rate,int channels,out int error);
    [DllImport("AlphaOpus",CallingConvention=CallingConvention.Cdecl)] static extern int opus_decode_float(IntPtr dec,byte[] data,int n,[Out] float[] pcm,int frames,int fec);
    [DllImport("AlphaOpus",CallingConvention=CallingConvention.Cdecl)] static extern void opus_decoder_destroy(IntPtr dec);
    [DllImport("winmm")] static extern int waveOutGetNumDevs();
    [DllImport("winmm",CharSet=CharSet.Unicode)] static extern int waveOutGetDevCapsW(IntPtr device,out WaveOutCapabilities caps,int size);
    public static int Cable(){
        for(int i=0;i<waveOutGetNumDevs();i++){
            if(waveOutGetDevCapsW(i,out var cap,Marshal.SizeOf<WaveOutCapabilities>())==0 &&
               cap.ProductName.StartsWith("CABLE Input (VB-Audio",StringComparison.OrdinalIgnoreCase))return i;
        }
        return -1;
    }
    public static bool CallMicPresent(){
        try{
            for(int i=0;i<WaveInEvent.DeviceCount;i++)
                if(WaveInEvent.GetCapabilities(i).ProductName.StartsWith("CABLE Output (VB-Audio",StringComparison.OrdinalIgnoreCase))return true;
        }catch(NAudio.MmException){}
        return false;
    }
    long retryAt;
    public volatile int PeakDb=-96;
    int peak,blocks;
    public string LevelText=>PeakDb<=-96?"Silent":$"{PeakDb} dBFS";
    readonly MemoryMappedFile file;
    readonly MemoryMappedViewAccessor view;
    readonly float[] pcm=new float[960];
    readonly byte[] bytes=new byte[2880];
    readonly IntPtr decoder;
    WaveOutEvent? cable;
    BufferedWaveProvider? output;
    bool bridge;
    int sequence;
    float prev,filtered,gain=1,noise=.003f;
    public volatile int Level;
    public volatile string Route="AlphaCam Mic";
    public PhoneAudio(){
        decoder=opus_decoder_create(48000,1,out int err);
        if(err!=0 || decoder==IntPtr.Zero)throw new IOException("Opus unavailable");
        file=MemoryMappedFile.CreateOrOpen(@"Local\AlphaCam_Mic_v1",64+2880*8);
        view=file.CreateViewAccessor();
        Clear();
        view.Write(0,0x314d4341);
    }
    void Clear(){
        view.Write(4,0);
        Thread.MemoryBarrier();
        view.WriteArray(64,new byte[2880*8],0,2880*8);
    }
    void ChangeRoute(bool enabled){
        bridge=enabled;
        cable?.Dispose();cable=null;output=null;Route="AlphaCam Mic";
        if(!enabled)return;
        retryAt=Environment.TickCount64+4000;
        try{
            int device=Cable();
            if(device<0){Route="Cable unavailable • AlphaCam Mic only";return;}
            if(!CallMicPresent()){Route="Enable CABLE Output in Windows Sound";return;}
            output=new BufferedWaveProvider(new WaveFormat(48000,24,1)){
                BufferDuration=TimeSpan.FromMilliseconds(160),DiscardOnBufferOverflow=true,ReadFully=true
            };
            cable=new WaveOutEvent{DeviceNumber=device,DesiredLatency=60,NumberOfBuffers=3};
            cable.Init(output);cable.Play();Route="AlphaCam Mic and CABLE Output";
        }catch(Exception){
            cable?.Dispose();cable=null;output=null;Route="Cable error • AlphaCam Mic only";
        }
    }
    bool closed;
    public void Silence(){
        if(closed)return;
        Clear();Level=0;PeakDb=-96;blocks=peak=0;
        if(bridge)ChangeRoute(false);
    }
    public void Push(byte[] packet,bool reduce,bool route,bool mute){
        if(closed)return;
        if(packet.Length!=800 || opus_decode_float(decoder,packet,800,pcm,960,0)!=960)
            throw new InvalidDataException("Invalid Opus packet");
        if(bridge!=(route&&!mute) || (bridge && Environment.TickCount64>=retryAt && cable?.PlaybackState!=PlaybackState.Playing))
            ChangeRoute(route&&!mute);
        // A rumble filter and soft gate reduce steady noise in pauses.
        float power=0;
        for(int i=0;i<960;i++){
            float x=pcm[i];
            filtered=.988f*(filtered+x-prev);prev=x;
            if(reduce)pcm[i]=filtered;
            power+=pcm[i]*pcm[i];
        }
        float rms=MathF.Sqrt(power/960);
        noise=Math.Clamp(noise+(rms-noise)*(rms<noise?.15f:.001f),.0004f,.012f);
        float target=reduce?Math.Clamp((rms/noise-1.2f)*.75f,.07f,1f):1f;
        float step=target>gain?.014f:.00032f;
        for(int i=0;i<960;i++){
            gain+=(target-gain)*step;
            int v=mute?0:(int)Math.Clamp(pcm[i]*gain*8388608f,-8388608f,8388607f);
            peak=Math.Max(peak,Math.Abs(v));
            bytes[i*3]=(byte)v;bytes[i*3+1]=(byte)(v>>8);bytes[i*3+2]=(byte)(v>>16);
        }
        if(++blocks==10 || mute){
            PeakDb=Math.Max(-96,(int)Math.Round(20*Math.Log10(Math.Max(1,peak)/8388608.0)));
            Level=Math.Clamp((PeakDb+72)*100/72,0,100);
            blocks=peak=0;
        }
        sequence++;
        view.WriteArray(64+(sequence%8)*2880,bytes,0,2880);
        view.Write(8,Environment.TickCount);
        Thread.MemoryBarrier();view.Write(4,sequence);
        output?.AddSamples(bytes,0,2880);
    }
    public void Dispose(){
        if(closed)return;
        closed=true;Clear();view.Dispose();file.Dispose();
        opus_decoder_destroy(decoder);
        cable?.Dispose();
    }
}
