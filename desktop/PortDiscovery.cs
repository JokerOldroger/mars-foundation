using System.IO.Ports;
using Microsoft.Win32;
namespace DialConsole;
internal static class PortDiscovery
{
    // Limit automatic probes to USB devices reporting Espressif's vendor ID.
    public static string[] EspressifPorts(){
        var found=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var usb=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\USB");
        foreach(string model in usb?.GetSubKeyNames()??[]){
            if(!model.StartsWith("VID_303A",StringComparison.OrdinalIgnoreCase))continue;
            using var board=usb!.OpenSubKey(model);
            foreach(string serial in board?.GetSubKeyNames()??[]){
                using var param=board!.OpenSubKey(serial+@"\Device Parameters");
                if(param?.GetValue("PortName") is string port)found.Add(port);
            }
        }
        return SerialPort.GetPortNames().Where(found.Contains).Order().ToArray();
    }
}

