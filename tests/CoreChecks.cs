using AlphaCam;
using System.Runtime.InteropServices;

static class CoreChecks {
    [DllImport("AlphaCore",CallingConvention=CallingConvention.Cdecl,CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern int ac_settings(string path,int value);
    [DllImport("AlphaCore",CallingConvention=CallingConvention.Cdecl)]
    static extern int ac_audio([In,Out]float[] state,[In]float[] pcm,[Out]byte[] packed,int reduce,int mute);

    public static void Run(Action<bool,string> check){
        var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".sqlite3");
        try{
            check(ac_settings(path,-1)==-1,"empty preferences");
            check(ac_settings(path,47)==47 && ac_settings(path,-1)==47,"Rust SQLite round trip");
            check(ac_settings(path,64)==-2 && ac_settings(path,-1)==47,"invalid settings rejected");
        }finally{File.Delete(path);}
        var samples=Enumerable.Repeat(.5f,960).ToArray();
        float[] state=[0,0,1,.003f];byte[] output=new byte[2880];
        check(ac_audio(state,samples,output,0,0)==4194304 && output[2]==64,"packed 24 bit output");
        check(ac_audio(state,samples,output,1,1)==0 && output.All(x=>x==0),"muted PCM is silent");
        check(Receiver.ac_preview_limit(60,60,30,1000)==10,"reduce preview work when behind");
        check(Receiver.ac_preview_limit(60,60,59,1000)==60,"restore smooth preview");
        check(Receiver.ac_preview_limit(0,60,60,1000)==0,"disabled preview stays off");
    }
}
