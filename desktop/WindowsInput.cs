using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;

namespace DialConsole;
public interface IWindowsInput
{
    int Volume(int? set = null,bool mute = false);
    void Mouse(uint flags,int x=0,int y=0,int data=0);
}
public sealed class WindowsInput : IWindowsInput
{
    [DllImport("user32.dll")] static extern void mouse_event(uint flags,int x,int y,int data,UIntPtr extra);
    public void Mouse(uint flags,int x=0,int y=0,int data=0)=>mouse_event(flags,x,y,data,0);
    public int Volume(int? set=null,bool mute=false){
        using var enumerator=new MMDeviceEnumerator();
        using var device=enumerator.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia);
        var endpoint=device.AudioEndpointVolume;
        if(set.HasValue)endpoint.MasterVolumeLevelScalar=Math.Clamp(set.Value,0,100)/100f;
        if(mute)endpoint.Mute=!endpoint.Mute;
        return (int)Math.Round(endpoint.MasterVolumeLevelScalar*100);
    }
}

