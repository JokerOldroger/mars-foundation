using System.IO.Ports;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace DialConsole;

public static class Dialogs
{
    public static int Pick(string title,string[] items){
        using var f=new Form{Text=title,Width=550,Height=310,StartPosition=FormStartPosition.CenterScreen};
        var list=new ListBox{Dock=DockStyle.Fill};list.Items.AddRange(items);
        var ok=new Button{Text="Select",Dock=DockStyle.Bottom,DialogResult=DialogResult.OK};
        f.Controls.Add(list);f.Controls.Add(ok);if(items.Length>0)list.SelectedIndex=0;
        return f.ShowDialog()==DialogResult.OK?list.SelectedIndex:-1;
    }
    public static string? Prompt(string title,string initial="",bool password=false){
        using var f=new Form{Text=title,Width=480,Height=135,StartPosition=FormStartPosition.CenterScreen};
        var box=new TextBox{Text=initial,Dock=DockStyle.Top,UseSystemPasswordChar=password};
        var ok=new Button{Text="Continue",Dock=DockStyle.Bottom,DialogResult=DialogResult.OK};
        f.Controls.Add(box);f.Controls.Add(ok);f.AcceptButton=ok;return f.ShowDialog()==DialogResult.OK?box.Text:null;
    }
    private static async Task<JsonObject> Next(SerialPort port,Func<JsonObject,bool> test,int ms){
        return await Task.Run(()=>{
            long end=Environment.TickCount64+ms;
            while(Environment.TickCount64<end){
                try{var j=JsonNode.Parse(port.ReadLine())!.AsObject();if(test(j))return j;}
                catch(TimeoutException){}catch(JsonException){}
            }
            throw new TimeoutException("USB response timed out");
        });
    }
    internal static string? PickPort(){
        var ports=PortDiscovery.EspressifPorts();bool detected=ports.Length>0;
        if(!detected)ports=SerialPort.GetPortNames().Order().ToArray();
        if(ports.Length==0)throw new IOException("No serial ports. Connect Dial with a USB data cable.");
        int i=detected && ports.Length==1?0:Pick("Choose USB port to identify",ports);
        return i<0?null:ports[i];
    }
    public static async Task Setup(Settings cfg,Action<string> status,Func<bool> wireless){
        string? name=PickPort();if(name==null)return;
        using var port=new SerialPort(name,115200){ReadTimeout=250,WriteTimeout=1000,NewLine="\n"};
        port.Open();
        void Send(object o)=>port.WriteLine(JsonSerializer.Serialize(o));
        Send(new {op="hello"});var hello=await Next(port,j=>j.ContainsKey("device"),3500);
        var model=hello.S("device");var mac=hello.S("mac");
        if(hello.I("proto")!=1 || mac.Length!=12)throw new IOException("Incompatible device or protocol");
        status("USB identified: "+model+" "+hello.S("fw")+" · "+name);
        if(model=="DualKey"){
            if(cfg.DialMac=="")throw new IOException("Set up Dial first");
            Send(new {op="pair",peer=cfg.DialMac,radio=cfg.RadioKey});await Next(port,j=>j.S("status")=="saved",3000);
            cfg.DualMac=mac;cfg.Save();status("DualKey paired. Update Dial by USB to install its peer address.");return;
        }
        if(model!="Dial")throw new IOException("Unknown board");
        bool newDevice=cfg.DialMac!="" && mac!=cfg.DialMac;
        var hostKey=newDevice?Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)):cfg.Key;
        var radioKey=newDevice?Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16)):cfg.RadioKey;
        if(cfg.DialMac==mac && cfg.DualMac!=""){
            int task=Pick("Dial USB setup",["Update DualKey pairing","Set up Wi-Fi"]);
            if(task<0)return;
            if(task==0){
                Send(new {op="peer-update",peer=cfg.DualMac,radio=cfg.RadioKey,key=cfg.Key});
                status("Tap Dial to confirm accessory pairing");
                await Next(port,j=>j.S("status")=="saved",35000);
                status("Accessory pairing saved. Watch Devices for the DualKey heartbeat.");return;
            }
        }
        Send(new {op="scan"});var scan=await Next(port,j=>j.ContainsKey("ssids"),18000);
        var networks=scan["ssids"]!.AsArray().Select(n=>n!.ToString()).Distinct().Append("Enter hidden network…").ToArray();
        int n=Pick("Choose a network scanned by Dial",networks);if(n<0)return;
        var ssid=n==networks.Length-1?Prompt("Hidden network SSID"):networks[n];if(string.IsNullOrWhiteSpace(ssid))return;
        var pass=Prompt("Wi-Fi password","",true);if(pass==null)return;
        var addresses=Dns.GetHostAddresses(Dns.GetHostName()).Where(a=>a.AddressFamily==AddressFamily.InterNetwork&&!IPAddress.IsLoopback(a)).Select(a=>a.ToString()).ToArray();
        var host=Prompt("PC LAN address",cfg.Host!=""?cfg.Host:addresses.FirstOrDefault()??"");if(string.IsNullOrWhiteSpace(host))return;
        Send(new {op="setup",ssid,pass,host,key=hostKey,peer=newDevice?"":cfg.DualMac,radio=radioKey});
        status("Confirm binding on Dial touchscreen");
        await Next(port,j=>j.S("status")=="saved",35000);cfg.Host=host;cfg.DialMac=mac;cfg.Key=hostKey;cfg.RadioKey=radioKey;if(newDevice)cfg.DualMac="";cfg.Save();
        var joined=await Next(port,j=>j.S("status") is "joined" or "wifi-failed" or "bad-password",30000);
        if(joined.S("status")!="joined")throw new IOException("Wi-Fi: "+joined.S("status"));
        status("Joined Wi-Fi. Checking authenticated wireless round trip…");
                JsonObject verdict; try{verdict=await Next(port,j=>j.S("status") is "wireless-ok" or "auth-failed",18000);}catch(TimeoutException){throw new IOException("Joined Wi-Fi, but PC did not reply. Check LAN address, firewall and Diagnostics.");}
        if(verdict.S("status")=="auth-failed")throw new IOException("Authentication failed. Repeat USB pairing with this PC.");
        for(int k=0;k<10&&!wireless();k++)await Task.Delay(100);
        if(!wireless())throw new IOException("PC unreachable or authentication failed. Check Devices diagnostics and Private-network firewall.");
        status("Wireless verified. Use independent power to test reconnection.");
    }
}
