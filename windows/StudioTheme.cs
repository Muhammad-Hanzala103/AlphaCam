using System.Drawing.Text;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace AlphaCam;

internal static class Preferences {
    [DllImport("AlphaCore", CallingConvention=CallingConvention.Cdecl, CharSet=CharSet.Unicode,ExactSpelling=true)]
    internal static extern int ac_settings(string path,int value);
    static readonly string Folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AlphaCam");
    static readonly string FileName=Path.Combine(Folder,"preferences.sqlite3");
    static int cached=Load();
    static int Load(){
        Directory.CreateDirectory(Folder);
        int bits=ac_settings(FileName,-1);
        if(bits is >=0 and <64)return bits;
        using var key=Registry.CurrentUser.OpenSubKey(@"Software\AlphaCam\Studio");
        bool Flag(string name,bool fallback=false)=>key?.GetValue(name) is int n?n!=0:fallback;
        int fps=key?.GetValue("Preview") is int n && n is 0 or 15 or 30 or 60?n:30;
        int legacy=Pack(Flag("Mute"),Flag("Reduce"),Flag("Cable"),Flag("Discovery",true),fps);
        if(bits==-1)ac_settings(FileName,legacy);
        return legacy;
    }
    static int Pack(bool mute,bool reduce,bool cable,bool discovery,int fps)=>
        (mute?1:0)|(reduce?2:0)|(cable?4:0)|(discovery?8:0)|((fps switch {0=>0,15=>1,60=>3,_=>2})<<4);
    public static int Preview=>(cached>>4) switch {0=>0,1=>15,3=>60,_=>30};
    public static bool Flag(int bit)=>(cached&bit)!=0;
    public static void Save(bool mute,bool reduce,bool cable,bool discovery,int fps){
        int value=Pack(mute,reduce,cable,discovery,fps);
        if(ac_settings(FileName,value)!=value)throw new IOException("Could not save the local preferences database. Check the app data folder.");
        cached=value;
    }
}

internal static class StudioTheme {
    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr handle,int attribute,ref int value,int bytes);
    [DllImport("gdi32.dll")]
    static extern IntPtr AddFontMemResourceEx(IntPtr file,uint length,IntPtr reserved,ref uint count);
    static readonly PrivateFontCollection Fonts=new();
    static readonly Dictionary<string,FontFamily> Names=new();
    public static Font Face(float size,bool strong=false){
        string key=size>=17?"Heading":strong?"Strong":"Body";
        if(!Names.TryGetValue(key,out var family)){
            using var file=typeof(StudioTheme).Assembly.GetManifestResourceStream(key+".ttf");
            if(file==null)return new Font("Segoe UI",size,strong?FontStyle.Bold:FontStyle.Regular);
            var bytes=new byte[file.Length];file.ReadExactly(bytes);
            // The private font collection owns these buffers for the process lifetime.
            var ptr=Marshal.AllocCoTaskMem(bytes.Length);
            Marshal.Copy(bytes,0,ptr,bytes.Length);
            uint count=0;
            AddFontMemResourceEx(ptr,(uint)bytes.Length,IntPtr.Zero,ref count);
            Fonts.AddMemoryFont(ptr,bytes.Length);
            family=Fonts.Families.FirstOrDefault(f=>f.Name.Contains(key,StringComparison.OrdinalIgnoreCase));
            if(family==null)return new Font("Segoe UI",size,strong?FontStyle.Bold:FontStyle.Regular);
            Names[key]=family;
        }
        return new Font(family,size);
    }
    public static void Dark(Form form){
        void Apply(){
            if(SystemInformation.HighContrast)return;
            int yes=1;
            if(DwmSetWindowAttribute(form.Handle,20,ref yes,4)!=0)DwmSetWindowAttribute(form.Handle,19,ref yes,4);
            int bg=ColorTranslator.ToWin32(form.BackColor),fg=ColorTranslator.ToWin32(Color.FromArgb(235,244,250));
            DwmSetWindowAttribute(form.Handle,35,ref bg,4);
            DwmSetWindowAttribute(form.Handle,36,ref fg,4);
        }
        form.HandleCreated+=(_,_)=>Apply();
        if(form.IsHandleCreated)Apply();
    }
    public static DialogResult Show(string text,string title)=>Show(null,text,title);
    public static DialogResult Show(IWin32Window? parent,string text,string title,
        MessageBoxButtons buttons=MessageBoxButtons.OK,MessageBoxIcon icon=MessageBoxIcon.None,
        MessageBoxDefaultButton choice=MessageBoxDefaultButton.Button1){
        using var dlg=new Form{Text=title,ClientSize=new Size(476,242),BackColor=Color.FromArgb(13,20,27),
            ForeColor=Color.White,StartPosition=FormStartPosition.CenterParent,ShowInTaskbar=false,
            MinimizeBox=false,MaximizeBox=false,FormBorderStyle=FormBorderStyle.FixedDialog,
            Font=Face(11),Padding=new Padding(22),AutoScaleMode=AutoScaleMode.Dpi,AutoScaleDimensions=new SizeF(96,96)};
        Dark(dlg);
        var bar=new FlowLayoutPanel{Dock=DockStyle.Bottom,FlowDirection=FlowDirection.RightToLeft,Height=48};
        Button Add(string label,DialogResult result){
            Button b=new(){Text=label,Width=130,Height=39,DialogResult=result,FlatStyle=FlatStyle.Flat,
                BackColor=Color.FromArgb(30,50,60),ForeColor=Color.White};
            b.FlatAppearance.BorderSize=0;bar.Controls.Add(b);return b;
        }
        if(buttons==MessageBoxButtons.YesNo){
            dlg.CancelButton=Add("No",DialogResult.No);
            Add("Yes",DialogResult.Yes);dlg.AcceptButton=dlg.CancelButton;
        }else dlg.AcceptButton=dlg.CancelButton=Add("OK",DialogResult.OK);
        var message=new TextBox{Text=text.ReplaceLineEndings("\r\n"),ReadOnly=true,Multiline=true,BorderStyle=BorderStyle.None,
            BackColor=dlg.BackColor,ForeColor=dlg.ForeColor,Dock=DockStyle.Fill,ScrollBars=ScrollBars.Vertical};
        dlg.Controls.Add(message);dlg.Controls.Add(bar);
        dlg.Shown+=(_,_)=>{message.Select(0,0);dlg.ActiveControl=(Control?)dlg.CancelButton;};
        return dlg.ShowDialog(parent);
    }
}
