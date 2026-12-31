using System.Diagnostics;
using System.Security.Cryptography;
using Microsoft.Win32;

namespace AlphaCam;

internal static class Registration {
    internal static void Apply(bool remove){
        var devices=new[]{
            ("AlphaCamera.dll","{746FE98D-B912-4F26-B29E-03F6B0EBA247}"),
            ("AlphaMic.dll","{3949BDF6-A0E2-4767-8C72-1B538DBB52CE}")
        };
        foreach(var (name,_) in devices)
            if(!File.Exists(Path.Combine(AppContext.BaseDirectory,name)))
                throw new FileNotFoundException("Extract the complete AlphaCam folder first. Missing "+name);
        foreach(var (name,id) in devices){
            var source=Path.Combine(AppContext.BaseDirectory,name);
            var hash=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(source)));
            var folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AlphaCam","Camera",hash[..16]);
            string file=source;
            if(!remove){
                Directory.CreateDirectory(folder);
                file=Path.Combine(folder,name);
                if(!File.Exists(file))File.Copy(source,file);
                if(Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file)))!=hash)
                    throw new IOException("The local device copy does not match this download.");
            }
            var psi=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"regsvr32.exe")){
                UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Environment.SystemDirectory
            };
            psi.ArgumentList.Add("/s");
            if(remove)psi.ArgumentList.Add("/u");
            psi.ArgumentList.Add(file);
            using var process=Process.Start(psi) ?? throw new IOException("Could not launch device registration.");
            process.WaitForExit();
            using var key=Registry.CurrentUser.OpenSubKey(@"Software\Classes\CLSID\"+id+@"\InprocServer32");
            if(process.ExitCode!=0 || (remove?key!=null:!string.Equals(key?.GetValue(null) as string,file,StringComparison.OrdinalIgnoreCase)))
                throw new IOException("Could not update "+name+". Close video clients and try again.");
        }
        string menu=Environment.GetFolderPath(Environment.SpecialFolder.Programs,Environment.SpecialFolderOption.Create);
        string link=Path.Combine(menu,"AlphaCam.lnk");
        if(!remove || File.Exists(link)){
            dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true)!)!;
            dynamic shortcut=shell.CreateShortcut(link);
            if(!remove){
                shortcut.TargetPath=Application.ExecutablePath;
                shortcut.WorkingDirectory=AppContext.BaseDirectory;
                shortcut.IconLocation=Application.ExecutablePath+",0";
                shortcut.Description="Open the AlphaCam webcam receiver";
                shortcut.Save();
                using var startup=Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
                if(startup.GetValue("AlphaCam")!=null)
                    startup.SetValue("AlphaCam","\""+Application.ExecutablePath+"\" /tray");
            }else if(string.Equals((string)shortcut.TargetPath,Application.ExecutablePath,StringComparison.OrdinalIgnoreCase)){
                File.Delete(link);
            }
        }
        if(remove){
            using var run=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run",true);
            if(run?.GetValue("AlphaCam") is string path && path.Contains(Application.ExecutablePath,StringComparison.OrdinalIgnoreCase))
                run.DeleteValue("AlphaCam",false);
        }
    }
}
