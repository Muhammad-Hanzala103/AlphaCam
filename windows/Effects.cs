using System.Buffers.Binary;
using System.Runtime.InteropServices;
namespace AlphaCam;

// AC07 uses fixed indices and big endian signed values. Never transmit file paths.
internal sealed record Dial(string Name,int Min,int Max,int Value,string? Options=null);
internal sealed class Effects {
    public static readonly Dial[] Dials=[
        new("Background",0,8,0,"Off|Portrait blur|Remove to green|Solid color|Photo|Looping video|Green screen|Blue screen|Luma key"),
        new("Portrait AI",0,1,0,"PC|Phone"),
        new("Face light",0,100,0),
        new("Blur radius",1,5,3),
        new("Backdrop",0,5,0,"Charcoal|White|Studio blue|Forest|Green|Black"),
        new("Key threshold",0,100,35),
        new("Edge softness",1,100,20),
        new("Key fill",0,3,0,"Solid color|Photo|Looping video|Blur"),
        new("Exposure",-60,60,0),
        new("Contrast",50,160,100),
        new("Saturation",0,175,100),
        new("Warmth",-40,40,0),
        new("Sharpen",0,100,0),
        new("Zoom",100,200,100),
        new("Mirror",0,1,0),
        new("Scroll speed",-50,50,0),
        new("Render delay ms",0,200,0),
        new("Photo overlay %",0,100,0),
        new("Hue degrees",-180,180,0),
        new("Tone curve",0,4,0,"Neutral|Soft film|High contrast|Lift shadows|Custom LUT"),
        new("Gain dB",-24,24,0),
        new("Noise gate dB",-80,-10,-80),
        new("Expander dB",-80,-10,-80),
        new("Compressor dB",-48,0,0),
        new("Ratio",1,12,4),
        new("Limiter dB",-24,0,0),
        new("Attack ms",1,80,5),
        new("Release ms",5,600,80),
        new("High pass Hz",0,250,0),
        new("Bass dB",-12,12,0),
        new("Mid dB",-12,12,0),
        new("Treble dB",-12,12,0),
        new("De esser %",0,100,0),
        new("Invert polarity",0,1,0),
        new("Noise suppression",0,1,0),
        new("Recording mode",0,3,0,"Video with mic|Video only|Microphone WAV|Video plus separate WAV"),
        new("Video Mbps",2,60,16),
        new("Recording FPS",0,2,0,"Match camera|30 FPS|60 FPS"),
        new("Audio kbps",0,3,3,"128|192|256|320"),
        new("Container",0,1,0,"MKV|MP4"),
        new("Video encoder",0,2,0,"Software AVC|NVIDIA AVC|Intel AVC"),
        new("Audio offset ms",0,500,0),
        new("Pan horizontal",-100,100,0),
        new("Pan vertical",-100,100,0),
        new("Custom key",0,4,0,"Use selected key|Red|Yellow|Cyan|Magenta"),
        new("Letterbox",0,3,0,"Original|Square|Cinema|4 by 3"),
        new("Photo mask",0,2,0,"Off|Luma mask|Inverted mask"),
        new("Gamma %",50,180,100),
        new("Phone look",0,8,0,"Off|Mono|Negative|Solarize|Sepia|Posterize|Whiteboard|Blackboard|Aqua"),
        new("Phone EV steps",-6,6,0),
    ];
    public static readonly int[][] Presets=[[0,-80,-80,0,4,0,5,80,0,0,0,0,0,0,0],[4,-56,-44,-18,3,-2,6,105,85,1,2,1,25,0,1],[6,-48,-39,-21,4,-3,3,70,110,-2,3,1,50,0,1],[3,-65,-54,-14,2,-1,10,140,60,3,0,2,20,0,0]];
    public static readonly string[] Voices=["Original","Podcast","Clear calls","Warm studio"];
    public static readonly Effects Default=new(Dials.Select(d=>d.Value).ToArray());
    public readonly int[] Values;
    public readonly float[]? Voice;
    public readonly byte[] Tone=new byte[256];
    public readonly bool Video;
    public bool Portrait=>Values[0] is >=1 and <=5 || Values[2]>0;
    public int Fill=>Values[0]>=6?Values[7]:Values[0] switch{1=>3,4=>1,5=>2,_=>0};
    public Effects(int[] v) {
        if(v.Length!=Dials.Length)throw new InvalidDataException("Wrong effects version");
        Values=(int[])v.Clone();
        for(int i=0;i<v.Length;i++){
            var d=Dials[i];
            if(v[i]<d.Min || v[i]>d.Max)throw new InvalidDataException("Invalid "+d.Name);
            if((i<20 || i is >=42 and <=47) && d.Value!=v[i])Video=true;
        }
        static float Db(int n)=>MathF.Pow(10,n/20f);
        if(!v.AsSpan(20,14).SequenceEqual(Presets[0].AsSpan(0,14))){
            Voice=[Db(v[20])*(v[33]==1?-1:1),v[21]==-80?0:Db(v[21]),v[22]==-80?0:Db(v[22]),
                v[23]==0?100:Db(v[23]),v[24],Db(v[25]),1f/(48*v[26]),1f/(48*v[27]),
                1-MathF.Exp(-2*MathF.PI*v[28]/48000),Db(v[29]),Db(v[30]),Db(v[31]),v[32]/100f];
        }
        for(int i=0;i<256;i++){
            double y=Math.Pow(i/255.0,100.0/v[47]);
            y=v[19] switch{1=>0.06+0.88*y,2=>y*y*(3-2*y),3=>Math.Sqrt(y),_=>y};
            Tone[i]=(byte)Math.Clamp((int)Math.Round((255*y-128)*v[9]/100+128+v[8]),0,255);
        }
    }
    public Effects Change(int index,int value){
        if((uint)index>=Dials.Length)throw new InvalidDataException("Unknown effect");
        int[] copy=(int[])Values.Clone();copy[index]=value;return new(copy);
    }
    public byte[] Packet(long session,int status){
        byte[] packet=new byte[24+Values.Length*4];
        BinaryPrimitives.WriteInt64BigEndian(packet,session);
        BinaryPrimitives.WriteInt32BigEndian(packet.AsSpan(8),status);
        BinaryPrimitives.WriteInt32BigEndian(packet.AsSpan(20),6);
        for(int i=0;i<Values.Length;i++)BinaryPrimitives.WriteInt32BigEndian(packet.AsSpan(24+i*4),Values[i]);
        return packet;
    }
}

internal sealed class VoiceRack {
    [DllImport("AlphaCore")] static extern void ac_voice([In,Out]float[] pcm,[In,Out]float[] state,[In]float[] settings);
    readonly float[] state=new float[8];
    float[]? previous;
    public void Apply(float[] pcm,float[]? settings){
        if(previous!=settings){
            previous=settings;Array.Clear(state);state[1]=1;
        }
        if(settings!=null)ac_voice(pcm,state,settings);
    }
}
