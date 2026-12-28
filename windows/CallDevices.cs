using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace AlphaCam;

// Compatibility helper for the user initiated repair only. It never selects the cable
// as a default, installs drivers or changes unrelated device visibility.
internal static class CallDevices {
    [ComImport,Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class DeviceList {}
    [ComImport,Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Enumerator {
        void EnumAudioEndpoints();
        void Default(int flow,int role,out Device device);
        void Get([MarshalAs(UnmanagedType.LPWStr)]string id,out Device device);
    }
    [ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Device {
        void Activate();void OpenPropertyStore();
        void Id([MarshalAs(UnmanagedType.LPWStr)]out string id);
        void State(out int state);
    }
    [ComImport,Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")] class PolicyClient {}
    [ComImport,Guid("F8679F50-850A-41CF-9C72-430F290290C8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Policy {
        void GetMixFormat();void GetDeviceFormat();void ResetDeviceFormat();void SetDeviceFormat();
        void GetProcessingPeriod();void SetProcessingPeriod();void GetShareMode();void SetShareMode();
        void GetPropertyValue();void SetPropertyValue();
        void SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)]string id,int role);
        void SetEndpointVisibility([MarshalAs(UnmanagedType.LPWStr)]string id,int enabled);
    }
    static string? Default(Enumerator list,int flow,int role){
        try{list.Default(flow,role,out var endpoint);endpoint.Id(out string id);return id;}
        catch(COMException){return null;}
    }
    static IEnumerable<string> Candidates(int flow){
        string type=flow==0?"Render":"Capture";
        string name=flow==0?"CABLE Input":"CABLE Output";
        using var devices=Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\"+type);
        if(devices==null)yield break;
        foreach(string key in devices.GetSubKeyNames()){
            if(!Guid.TryParse(key,out _))continue;
            using var props=devices.OpenSubKey(key+@"\Properties");
            if(props?.GetValue("{a45c254e-df1c-4efd-8020-67d146a850e0},2") as string==name &&
               props.GetValue("{b3f8fa53-0004-438e-9003-51a46e139bfc},6") as string=="VB-Audio Virtual Cable")
                yield return "{0.0."+flow+".00000000}."+key;
        }
    }
    public static async Task Repair(){
        var list=(Enumerator)new DeviceList();
        var policy=(Policy)new PolicyClient();
        string?[,] saved=new string?[2,3];
        var enabled=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for(int flow=0;flow<2;flow++)for(int r=0;r<3;r++)saved[flow,r]=Default(list,flow,r);
        try{
            for(int flow=0;flow<2;flow++){
                if(flow==0?PhoneAudio.Cable()>=0:PhoneAudio.CallMicPresent())continue;
                for(int r=0;r<3;r++)if(saved[flow,r]==null)
                    throw new InvalidOperationException("Select your normal speakers and microphone in Windows Sound first.");
                foreach(string id in Candidates(flow)){
                    try{list.Get(id,out var d);d.State(out int state);if(state!=2)continue;}
                    catch(COMException){continue;}
                    enabled.Add(id);
                    policy.SetEndpointVisibility(id,1);
                    break;
                }
            }
        }finally{
            if(enabled.Count>0){
                await Task.Delay(900);
                for(int flow=0;flow<2;flow++)for(int r=0;r<3;r++){
                    string? now=Default(list,flow,r);
                    if(saved[flow,r] is string old && now!=null && enabled.Contains(now) && now!=old)
                        policy.SetDefaultEndpoint(old,r);
                }
            }
        }
    }
}
