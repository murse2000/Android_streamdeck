using NAudio.CoreAudioApi;
namespace FlowDeck;

public record SoundLevel(int id,string name,int volume,bool mute);
public record OutputChoice(string id,string name,bool selected);
public record AudioPreset(string output,int volume,bool mute,SoundLevel[] apps);
internal static class AudioCenter {
    public static readonly string[] Slots=["업무","음악","게임","야간"];
    public static OutputChoice[] Outputs(){
        using var api=new MMDeviceEnumerator();
        string current="";
        try{using var device=api.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia);current=device.ID;}catch{}
        var choices=new List<OutputChoice>();
        foreach(var device in api.EnumerateAudioEndPoints(DataFlow.Render,DeviceState.Active))using(device){
            try{choices.Add(new(device.ID,device.FriendlyName,device.ID==current));}catch{}
        }
        return choices.OrderBy(x=>x.id).GroupBy(x=>x.name)
            .SelectMany(g=>g.Select((d,i)=>g.Count()>1?d with{name=(i+1)+" · "+d.name}:d)).ToArray();
    }

    // IPolicyConfig vtable up to SetDefaultEndpoint. Leave the communications role alone.
    [ComImport,Guid("F8679F50-850A-41CF-9C72-430F290290C8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPolicy {
        void GetMixFormat();void GetDeviceFormat();void ResetDeviceFormat();void SetDeviceFormat();
        void GetProcessingPeriod();void SetProcessingPeriod();void GetShareMode();void SetShareMode();
        void GetPropertyValue();void SetPropertyValue();
        [PreserveSig]int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)]string device,Role role);
    }
    public static void SelectOutput(string id){
        var choices=Outputs();
        var target=choices.FirstOrDefault(x=>x.id==id)??throw new Exception("출력 장치가 연결되지 않았습니다.");
        if(target.selected)return;
        var policy=(IPolicy)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9"),true)!)!;
        try{
            using var api=new MMDeviceEnumerator();
            using var old=api.GetDefaultAudioEndpoint(DataFlow.Render,Role.Console);
            Marshal.ThrowExceptionForHR(policy.SetDefaultEndpoint(id,Role.Console));
            int result=policy.SetDefaultEndpoint(id,Role.Multimedia);
            if(result<0){
                policy.SetDefaultEndpoint(old.ID,Role.Console);
                Marshal.ThrowExceptionForHR(result);
            }
        }finally{Marshal.ReleaseComObject(policy);}
    }

    // Group multiple audio sessions of the same program into one fader.
    public static SoundLevel[] Sessions(int target=-1,int set=-1,bool toggle=false,SoundLevel[]? restore=null){
        using var api=new MMDeviceEnumerator();
        var levels=new Dictionary<string,SoundLevel>(StringComparer.OrdinalIgnoreCase);
        string? app=null;
        if(target>0){
            using var process=Process.GetProcessById(target);
            app=process.ProcessName;
        }
        try{
            using var mic=api.GetDefaultAudioEndpoint(DataFlow.Capture,Role.Multimedia);
            var endpoint=mic.AudioEndpointVolume;
            if(target==-2){
                if(toggle)endpoint.Mute=!endpoint.Mute;
                else endpoint.MasterVolumeLevelScalar=Math.Clamp(set,0,100)/100f;
            }
            levels[""]=new(-2,mic.FriendlyName,(int)Math.Round(endpoint.MasterVolumeLevelScalar*100),endpoint.Mute);
        }catch when(target!=-2){}
        try{
            using var device=api.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia);
            var sessions=device.AudioSessionManager.Sessions;
            bool? mute=null;
            for(int i=0;i<sessions.Count;i++){
                using var session=sessions[i];int id=(int)session.GetProcessID;
                if(id<=0)continue;
                try{
                    using var process=Process.GetProcessById(id);
                    string name=process.ProcessName;
                    var v=session.SimpleAudioVolume;
                    if(name.Equals(app,StringComparison.OrdinalIgnoreCase)){
                        if(toggle)v.Mute=(mute??=!v.Mute);
                        else v.Volume=Math.Clamp(set,0,100)/100f;
                    }else if(restore?.FirstOrDefault(s=>s.name.Equals(name,StringComparison.OrdinalIgnoreCase)) is {} saved){
                        v.Volume=Math.Clamp(saved.volume,0,100)/100f;v.Mute=saved.mute;
                    }
                    levels.TryAdd(name,new(id,name,(int)Math.Round(v.Volume*100),v.Mute));
                }catch when(id!=target){}
            }
        }catch when(target is -1 or -2 && restore==null){}
        if(app!=null&&!levels.ContainsKey(app))throw new Exception("앱 오디오 세션이 종료되었습니다.");
        return levels.Values.ToArray();
    }
    public static AudioPreset Capture(){
        using var api=new MMDeviceEnumerator();
        using var device=api.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia);
        var endpoint=device.AudioEndpointVolume;
        return new(device.ID,(int)Math.Round(endpoint.MasterVolumeLevelScalar*100),endpoint.Mute,Sessions().Where(s=>s.id>0).ToArray());
    }
    public static void Restore(AudioPreset preset){
        SelectOutput(preset.output);
        using var api=new MMDeviceEnumerator();
        using var device=api.GetDevice(preset.output);
        var volume=device.AudioEndpointVolume;
        if(preset.mute)volume.Mute=true;
        volume.MasterVolumeLevelScalar=Math.Clamp(preset.volume,0,100)/100f;
        Sessions(restore:preset.apps);
        if(!preset.mute)volume.Mute=false;
    }
}

internal sealed class PeakReader:IDisposable {
    readonly MMDeviceEnumerator api=new();
    MMDevice? output,input;
    public void Bind(){
        DisposeDevices();
        try{output=api.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia);}catch{}
        try{input=api.GetDefaultAudioEndpoint(DataFlow.Capture,Role.Multimedia);}catch{}
    }
    static int Peak(MMDevice? device){
        try{return device==null?-1:(int)Math.Round(Math.Clamp(device.AudioMeterInformation.MasterPeakValue,0,1)*100);}
        catch{return -1;}
    }
    public object Sample()=>new{v=1,type="peaks",speaker=Peak(output),mic=Peak(input)};
    void DisposeDevices(){output?.Dispose();input?.Dispose();output=input=null;}
    public void Dispose(){DisposeDevices();api.Dispose();}
}
