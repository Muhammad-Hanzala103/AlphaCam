using System.Buffers.Binary;
using System.Runtime.InteropServices;
namespace AlphaCam;

// AC07 uses fixed indices and big endian signed values. Never transmit file paths.
internal sealed record Dial(string Name,int Min,int Max,int Value,string? Options=null);
internal sealed record SliderGuide(string Pattern,string Hint){
    public string Format(int value)=>value==-80 && Pattern=="# dB"?"Off":Pattern.Replace("#",value.ToString());
    public static readonly Dictionary<int,SliderGuide> All=Read();
    static Dictionary<int,SliderGuide> Read(){
        using var stream=typeof(SliderGuide).Assembly.GetManifestResourceStream("sliders.txt")!;
        using var reader=new StreamReader(stream);
        var guides=new Dictionary<int,SliderGuide>();
        while(reader.ReadLine() is string row){
            if(string.IsNullOrWhiteSpace(row))continue;
            string[] parts=row.Split('|',3);
            guides.Add(int.Parse(parts[0]),new(parts[1],parts[2]));
        }
        return guides;
    }
}
internal sealed class Effects {
    public static readonly Dial[] Dials=[
        new("Background",0,8,0,"Off|Portrait blur|Remove to green|Solid color|Photo|Looping video|Green screen|Blue screen|Luma key"),
        new("Portrait AI",0,1,0,"PC|Phone"),
        new("Face light",0,100,0),
        new("Background blur",1,5,3),
        new("Backdrop",0,5,0,"Charcoal|White|Studio blue|Forest|Green|Black"),
        new("Key sensitivity",0,100,35),
        new("Edge softness",1,100,20),
        new("Key fill",0,3,0,"Solid color|Photo|Looping video|Blur"),
        new("Video exposure",-60,60,0),
        new("Contrast",50,160,100),
        new("Saturation",0,175,100),
        new("Warmth",-40,40,0),
        new("Sharpness",0,100,0),
        new("Zoom amount",100,200,100),
        new("Mirror",0,1,0),
        new("Scroll speed",-50,50,0),
        new("Video delay",0,200,0),
        new("Photo opacity",0,100,0),
        new("Hue",-180,180,0),
        new("Tone curve",0,4,0,"Neutral|Soft film|High contrast|Lift shadows|Custom LUT"),
        new("Microphone gain",-24,24,0),
        new("Noise gate",-80,-10,-80),
        new("Expander",-80,-10,-80),
        new("Compressor threshold",-48,0,0),
        new("Compression ratio",1,12,4),
        new("Limiter ceiling",-24,0,0),
        new("Attack time",1,80,5),
        new("Release time",5,600,80),
        new("Low cut",0,250,0),
        new("Bass",-12,12,0),
        new("Midrange",-12,12,0),
        new("Treble",-12,12,0),
        new("De esser",0,100,0),
        new("Invert polarity",0,1,0),
        new("Noise suppression",0,1,0),
        new("Recording mode",0,3,1,"Video with mic|Video only|Microphone WAV|Video plus separate WAV"),
        new("Recording bitrate",2,60,16),
        new("Recording FPS",0,2,0,"Match camera|30 FPS|60 FPS"),
        new("Audio kbps",0,3,3,"128|192|256|320"),
        new("Container",0,1,0,"MKV|MP4"),
        new("Video encoder",0,2,0,"Software AVC|NVIDIA AVC|Intel AVC"),
        new("Audio delay",0,500,0),
        new("Horizontal position",-100,100,0),
        new("Vertical position",-100,100,0),
        new("Custom key",0,4,0,"Use selected key|Red|Yellow|Cyan|Magenta"),
        new("Letterbox",0,3,0,"Original|Square|Cinema|4 by 3"),
        new("Photo mask",0,2,0,"Off|Luma mask|Inverted mask"),
        new("Gamma",50,180,100),
        new("Phone look",0,8,0,"Off|Mono|Negative|Solarize|Sepia|Posterize|Whiteboard|Blackboard|Aqua"),
        new("Camera exposure",-6,6,0),
        new("Auto lighting",0,1,1),
        new("Autofocus",0,2,1,"Lock focus|Continuous|Face and eyes"),
        new("WiFi bitrate limit",2,24,10),
        new("WiFi policy",0,1,0,"Motion adaptive|Save data"),
        new("Portrait detail",0,2,2,"Light|Balanced|Hair and hands"),
        new("Chair cleanup",0,100,0),
        new("Auto zoom",0,2,0,"Off|Center me|Close up"),
        new("Skin softness",0,100,0),
        new("Eye contact",0,100,0),
        new("Hand reactions",0,1,0),
        new("Eye line guide",0,1,0),
        new("Face style",0,3,0,"Original|Natural|Warm studio|Cool daylight"),
    ];
    public static readonly string[] Help=LoadHelp();
    static string[] LoadHelp(){
        using var stream=typeof(Effects).Assembly.GetManifestResourceStream("effects.txt")!;
        using var reader=new StreamReader(stream);
        return reader.ReadToEnd().Split(['\r','\n'],StringSplitOptions.RemoveEmptyEntries);
    }
    public static readonly string[] Scenes=["Everyday call","Low light","Portrait studio","Shared WiFi","Reactions"];
    public Effects Scene(int index){
        if(index==5){
            var clean=(int[])Values.Clone();
            for(int i=0;i<clean.Length;i++)if(i<20 || i>=42)clean[i]=Dials[i].Value;
            return new(clean);
        }
        if((uint)index>=Scenes.Length)throw new InvalidDataException("Unknown camera mode");
        // Keep recording, voice and manual color settings intact.
        var v=(int[])Values.Clone();
        foreach(int i in new[]{0,1,2,3,13,42,43,49,50,51,52,53,54,55,56,57,58,59,60,61})v[i]=Dials[i].Value;
        switch(index){
            case 0:v[51]=2;v[61]=1;break;
            case 1:v[51]=2;v[2]=35;v[57]=16;v[61]=2;break;
            case 2:v[0]=1;v[1]=1;v[51]=2;v[55]=25;v[57]=24;v[61]=1;break;
            case 3:v[52]=4;v[53]=1;v[54]=0;break;
            case 4:v[51]=2;v[59]=1;v[61]=1;break;
        }
        return new(v);
    }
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
            if((i<20 || i is >=42 and <=47 or >=56 and <=59 or 61) && d.Value!=v[i])Video=true;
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
    public byte[] Packet(long session,int status,bool extended=false){
        int count=extended?Values.Length:50;
        byte[] packet=new byte[24+count*4];
        // Legacy readers ignore the two reserved words. Wait for a capability reply
        // before sending anything beyond the original 50 values.
        BinaryPrimitives.WriteInt32BigEndian(packet.AsSpan(12),8);
        BinaryPrimitives.WriteInt32BigEndian(packet.AsSpan(16),count);
        BinaryPrimitives.WriteInt64BigEndian(packet,session);
        BinaryPrimitives.WriteInt32BigEndian(packet.AsSpan(8),status);
        BinaryPrimitives.WriteInt32BigEndian(packet.AsSpan(20),6);
        for(int i=0;i<count;i++)BinaryPrimitives.WriteInt32BigEndian(packet.AsSpan(24+i*4),Values[i]);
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
