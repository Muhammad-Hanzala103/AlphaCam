using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Net.Security;
using System.Text.RegularExpressions;
using AlphaCam;
static class VoiceCheck {
    [DllImport("AlphaOpus")] static extern IntPtr opus_encoder_create(int fs,int channels,int application,out int error);
    [DllImport("AlphaOpus")] static extern int opus_encoder_ctl(IntPtr enc,int request,int value);
    [DllImport("AlphaOpus")] static extern int opus_encode_float(IntPtr enc,float[] pcm,int frames,[Out]byte[] packet,int max);
    [DllImport("AlphaOpus")] static extern void opus_encoder_destroy(IntPtr enc);
    public static byte[] Packet(){
        IntPtr enc=opus_encoder_create(48000,1,2049,out int error);
        try{
            if(error!=0 || enc==IntPtr.Zero || opus_encoder_ctl(enc,4002,-1)!=0 || opus_encoder_ctl(enc,4006,0)!=0)
                throw new Exception("Opus setup failed");
            byte[] result=new byte[800];
            if(opus_encode_float(enc,new float[960],960,result,800)!=800)throw new Exception("Opus size");
            return result;
        }finally{if(enc!=IntPtr.Zero)opus_encoder_destroy(enc);}
    }
    public static void Run(Receiver rx,SslStream sender,bool cable){
        IntPtr enc=opus_encoder_create(48000,1,2049,out int error);
        if(error!=0 || enc==IntPtr.Zero || opus_encoder_ctl(enc,4002,-1)!=0 || opus_encoder_ctl(enc,4006,0)!=0 ||
           opus_encoder_ctl(enc,4036,24)!=0)throw new Exception("Cannot configure test encoder");
        try{
            rx.Bridge=cable;rx.Reduce=true;
            if(cable && PhoneAudio.Cable()<0)throw new Exception("Virtual cable unavailable");
            string device=cable?"CABLE Output (VB-Audio Virtual Cable)":"AlphaCam Mic";
            using var reader=Process.Start(new ProcessStartInfo("ffmpeg",$"-hide_banner -nostats -f dshow -i \"audio={device}\" -t 2 -af volumedetect -f null -"){
                UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true
            })!;
            var report=reader.StandardError.ReadToEndAsync();
            var pcm=new float[960];var packet=new byte[800];var t=Stopwatch.StartNew();
            var random=new Random(48);
            for(int k=0;k<160;k++){
                for(int j=0;j<960;j++)pcm[j]=(float)(random.NextDouble()-.5)*.08f;
                if(opus_encode_float(enc,pcm,960,packet,800)!=800)throw new Exception("Opus CBR packet size");
                sender.WriteByte(1);sender.Write(packet);
                Thread.Sleep((int)Math.Max(0,20*(k+1)-t.ElapsedMilliseconds));
            }
            if(!reader.WaitForExit(3500)){reader.Kill();throw new Exception("Mic capture timed out");}
            var result=Regex.Match(report.Result,@"max_volume:\s*(-?[\d.]+) dB");
            if(!result.Success || double.Parse(result.Groups[1].Value,System.Globalization.CultureInfo.InvariantCulture)<-55)
                throw new Exception("Missing test signal "+report.Result+" "+rx.Sound?.Route);
            rx.Muted=true;
            if(rx.Sound?.Level!=0)throw new Exception("Mute failed");
            Console.WriteLine($"PASS Generated audio via Opus 320 kbps mono 48 kHz, TLS, {device}, mute");
        }finally{opus_encoder_destroy(enc);}
    }
}