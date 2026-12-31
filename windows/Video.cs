using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Drawing.Imaging;
using System.Buffers.Binary;

namespace AlphaCam;

// The DirectShow readers subtract this value from Win32 GetTickCount as an
// unsigned DWORD. A different epoch or a higher precision source can look stale.
internal static class DeviceClock {
    [DllImport("kernel32.dll",ExactSpelling=true)]
    internal static extern int GetTickCount();
}

internal sealed class FrameStore : IDisposable {
    const int Slot=3840*2160*3/2;
    readonly MemoryMappedFile map = MemoryMappedFile.CreateOrOpen(@"Local\AlphaCam_Frame_v2",64+Slot*2);
    readonly MemoryMappedViewAccessor view;
    int serial,active;
    public FrameStore(){
        view=map.CreateViewAccessor();
        serial=view.ReadInt32(24)&~1;
        Black();
        view.Write(0,0x4d414341);
        view.Write(4,2);
        view.Write(20,2);
    }
    public void Black(){
        lock(this){
            view.Write(24,0);
            Thread.MemoryBarrier();
            // Readers can keep a mapping alive after the producer exits.
            unsafe {
                byte* p=null;
                view.SafeMemoryMappedViewHandle.AcquirePointer(ref p);
                try {new Span<byte>(p+64,Slot*2).Clear();}
                finally {view.SafeMemoryMappedViewHandle.ReleasePointer();}
            }
        }
    }
    public void Publish(byte[] pixels,int w,int h,long pts,int fps=30){
        lock(this){
            bool prior=view.ReadInt32(24)!=0 && view.ReadInt32(8)==w && view.ReadInt32(12)==h && view.ReadInt32(36)==fps;
            view.Write(24,serial+1);
            Thread.MemoryBarrier();
            active^=1;
            unsafe {
                byte* start=null;
                view.SafeMemoryMappedViewHandle.AcquirePointer(ref start);
                try {pixels.AsSpan(0,w*h*3/2).CopyTo(new Span<byte>(start+64+active*Slot,w*h*3/2));}
                finally {view.SafeMemoryMappedViewHandle.ReleasePointer();}
            }
            view.Write(8,w); view.Write(12,h); view.Write(16,w);
            view.Write(28,active); view.Write(32,DeviceClock.GetTickCount());
            view.Write(48,prior?serial:0);view.Write(52,1);view.Write(56,view.ReadInt64(40));
            view.Write(36,fps); view.Write(40,pts);
            Thread.MemoryBarrier();
            serial=unchecked(serial+2);
            if(serial==0)serial=2;
            view.Write(24,serial);
        }
    }
    public void Dispose(){Black();view.Dispose();map.Dispose();}
}
internal sealed class Decoder : IDisposable {
    [DllImport("AlphaDecode")] static extern int AcOpen(int w,int h,out IntPtr handle,int preferGpu,int fps);
    [DllImport("AlphaDecode")] static extern int AcDecode(IntPtr handle,byte[] input,int size,long pts,[Out] byte[] output,out long actual);
    [DllImport("AlphaDecode")] static extern void AcClose(IntPtr handle);
    IntPtr handle;
    [DllImport("AlphaDecode")] static extern int AcRotate(byte[] src,[Out] byte[] dst,int w,int h,int turns);
    public static void Rotate(byte[] src,byte[] dst,int w,int h,int turns){
        Wire.Dimensions(w,h);
        if(src.Length<w*h*3/2 || dst.Length<w*h*3/2 || ReferenceEquals(src,dst))
            throw new ArgumentException("Invalid NV12 rotation buffers");
        Marshal.ThrowExceptionForHR(AcRotate(src,dst,w,h,turns));
    }
    readonly byte[] pixels;
    byte[]? rotated;
    public (byte[] Buffer,int Width,int Height) Orient(int turns){
        if(turns==0)return (pixels,width,height);
        rotated??=new byte[pixels.Length];
        Rotate(pixels,rotated,width,height,turns);
        return (rotated,turns==2?width:height,turns==2?height:width);
    }
    public readonly int width,height;
    public readonly bool Hardware;
    public Decoder(int w,int h,bool prefer=true,int fps=30){
        int code=AcOpen(w,h,out handle,prefer && Environment.GetEnvironmentVariable("ALPHACAM_CPU")!="1"?1:0,fps);
        Marshal.ThrowExceptionForHR(code);
        Hardware=code==0;
        width=w;height=h; pixels=new byte[w*h*3/2];
    }
    public bool Decode(byte[] input,int size,long pts,out long actual){
        int hr=AcDecode(handle,input,size,pts,pixels,out actual);
        Marshal.ThrowExceptionForHR(hr);
        return hr==0;
    }
    [DllImport("AlphaDecode")] static extern int AcPreview(byte[] src,int w,int h,IntPtr dst,int stride);
    public static Bitmap Preview(byte[] pixels,int w,int h,Bitmap? spare=null){
        if(pixels.Length<w*h*3/2)throw new ArgumentException("Incomplete NV12 image");
        if(spare!=null && (spare.Width!=w || spare.Height!=h)){
            spare.Dispose();spare=null;
        }
        Bitmap b=spare??new Bitmap(w,h,PixelFormat.Format32bppPArgb);
        try{
            var data=b.LockBits(new Rectangle(0,0,w,h),ImageLockMode.WriteOnly,b.PixelFormat);
            try{Marshal.ThrowExceptionForHR(AcPreview(pixels,w,h,data.Scan0,data.Stride));}
            finally{b.UnlockBits(data);}
            return b;
        }catch{b.Dispose();throw;}
    }

    public void Dispose(){AcClose(handle);handle=IntPtr.Zero;}
}

internal static class Wire {
    public const int Max=4*1024*1024;
    public static int Int(byte[] b,int off)=>BinaryPrimitives.ReadInt32BigEndian(b.AsSpan(off));
    public static long Long(byte[] b,int off)=>BinaryPrimitives.ReadInt64BigEndian(b.AsSpan(off));
    public static (int,int) Dimensions(int w,int h) =>
        (w,h) is (1280,720) or (1920,1080)?(w,h):throw new InvalidDataException("Use 720p or 1080p.");
    public static int Rotation(byte[] b)=>b.Length>=38?
        b[37]<=3?b[37]:throw new InvalidDataException("Invalid camera orientation."):0;
    public static int Header(byte[] b,long generation,int sequence,long lastPts) {
        int n=Int(b,21);
        long pts=Long(b,12);
        if(Long(b,0)!=generation || Int(b,8)!=sequence || pts<=lastPts || pts>long.MaxValue/10 || b[20]>1 ||
            (sequence==0 && b[20]!=1) || n<5 || n>Max)
            throw new InvalidDataException("Invalid frame header. Restart from the phone.");
        return n;
    }
}
