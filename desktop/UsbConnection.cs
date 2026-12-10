using System.IO.Ports;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace DialConsole;

internal static class UsbConnection
{
    // Serial status lines and signed data frames share the same CDC endpoint.
    private static JsonObject Read(SerialPort port,Func<JsonObject,bool> match,CancellationToken ct){
        var line=new StringBuilder();
        while(true){
            ct.ThrowIfCancellationRequested();
            int ch;
            try{ch=port.ReadByte();}catch(TimeoutException){continue;}
            if(ch=='\r')continue;
            if(ch!='\n'){
                if(line.Length>=8192)throw new IOException("USB frame too large");
                line.Append((char)ch);continue;
            }
            try{
                // Collect bytes first so non-ASCII JSON survives serial framing.
                var text=Encoding.UTF8.GetString(Encoding.Latin1.GetBytes(line.ToString()));
                if(JsonNode.Parse(text) is JsonObject msg && match(msg))return msg;
            }catch(JsonException){}finally{line.Clear();}
        }
    }
    private static JsonObject Wait(SerialPort port,Func<JsonObject,bool> match,int ms,CancellationToken cancel){
        using var timed=CancellationTokenSource.CreateLinkedTokenSource(cancel);
        timed.CancelAfter(ms);
        try{return Read(port,match,timed.Token);}
        catch(OperationCanceledException) when(!cancel.IsCancellationRequested){throw new IOException("Dial did not reply. Check the USB cable and dual-mode Dial firmware.");}
    }
    public static async Task Run(string name,Settings cfg,Link link,Action<string> log,CancellationToken cancel){
        using var port=new SerialPort(name,115200){ReadTimeout=150,WriteTimeout=750,NewLine="\n",Encoding=Encoding.UTF8};
        port.Open();
        void Send(object o)=>port.WriteLine(JsonSerializer.Serialize(o));
        Send(new {op="hello"});
        var hi=Wait(port,j=>j.ContainsKey("device"),3500,cancel);
        string mac=hi.S("mac");
        if(hi.S("device")!="Dial"||hi.I("proto")!=1||mac.Length!=12||mac=="000000000000"||!mac.All(Uri.IsHexDigit))throw new InvalidDataException("Selected port is not a compatible Dial.");
        if(hi.I("usb_control")!=1)throw new InvalidDataException("This Dial firmware supports Wi-Fi setup only. Install dual-mode Dial firmware.");
        bool legacyIdentity=cfg.DialMac=="000000000000";
        if(cfg.DialMac!="" && !legacyIdentity && mac!=cfg.DialMac)throw new InvalidDataException("This port belongs to a different Dial.");
        if(cfg.DialMac=="" || legacyIdentity || hi.I("paired")==0){
            Send(new {op="setup-usb",key=cfg.Key,radio=cfg.RadioKey,peer=cfg.DualMac});
            log("Tap Dial to confirm USB pairing");
            try{Wait(port,j=>j.S("status")=="usb-paired",35000,cancel);}
            catch(IOException e){throw new InvalidDataException("Pairing timed out. Select Connect via USB to try again.",e);}
            cfg.DialMac=mac;cfg.Save();
        }
        try{
            Send(new {op="usb-open"});
            await link.Session(ct=>Task.Run(()=>Read(port,j=>j.ContainsKey("nonce")||j.ContainsKey("session"),ct),ct),
                (bytes,ct)=>{ct.ThrowIfCancellationRequested();port.Write(bytes,0,bytes.Length);port.Write("\n");return Task.CompletedTask;},cancel);
        }finally{try{Send(new {op="usb-close"});}catch(IOException){}}
    }
}
