using NAudio.CoreAudioApi;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using System.Text.Json;

namespace DialConsole;

public sealed class Engine(Settings cfg,Review review)
{
    [DllImport("user32.dll")] private static extern void mouse_event(uint flags,int x,int y,int data,UIntPtr extra);
    private bool held,busy;
    private int repoIndex;
    private string repoId="",token="",branch="",target="",gitStatus="",reviewStatus="";
    private int volume=-1,lastRead;
    public string PendingCalibration {get;set;}="";
    private string lastAction="";
    public bool Testing {get;private set;}
    public string Telemetry {get;private set;}="Waiting for input";
    public string Radio {get;private set;}="Not reported";
    public string Joystick {get;private set;}="Not reported";
    public string DialVersion {get;private set;}="";
    public string WidgetValue {get;private set;}="No data";
    private DateTime widgetAt;
    private string widgetConfig="";
    private readonly HttpClient http=new(){Timeout=TimeSpan.FromSeconds(5)};
    public void Release(){if(held){mouse_event(4,0,0,0,0);held=false;}}
    public void SetTest(bool on){Release();Testing=on;}
    private int Audio(int? set=null,bool mute=false){
        using var enumerator=new MMDeviceEnumerator();
        using var device=enumerator.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia);
        var endpoint=device.AudioEndpointVolume;
        if(set.HasValue)endpoint.MasterVolumeLevelScalar=Math.Clamp(set.Value,0,100)/100f;
        if(mute)endpoint.Mute=!endpoint.Mute;
        return (int)Math.Round(endpoint.MasterVolumeLevelScalar*100);
    }
    public async Task Widgets(){
        string template=cfg.Widget=="Weather"?cfg.WeatherUrl:cfg.StockUrl;
        string location=cfg.Widget=="Weather"?cfg.Location:cfg.Symbol;
        string fingerprint=template+"|"+location+"|"+cfg.Widget;
        if(cfg.Widget=="Timer"||template==""){WidgetValue="No data";return;}
        if(fingerprint==widgetConfig && DateTime.UtcNow-widgetAt<TimeSpan.FromMinutes(5))return;
        widgetAt=DateTime.UtcNow;widgetConfig=fingerprint;
        try{
            var uri=new Uri(template.Replace("{value}",Uri.EscapeDataString(location)));
            if(uri.Scheme!="https")throw new InvalidDataException();
            var item=JsonNode.Parse(await http.GetStringAsync(uri))!.AsObject();
            DateTimeOffset at=DateTimeOffset.Parse(item.S("asOf"));
            WidgetValue=DateTimeOffset.UtcNow-at>TimeSpan.FromMinutes(30)?"Stale":item.S("display");
        }catch{WidgetValue="Unavailable";}
    }
    public async Task SelectRepo(int change){
        if(busy)return;
        if(cfg.Repositories.Count==0){repoId=token=branch=target="";gitStatus="Configure a repository";return;}
        repoIndex=(repoIndex+cfg.Repositories.Count+Math.Sign(change))%cfg.Repositories.Count;
        string path=cfg.Repositories[repoIndex];
        busy=true;token="";
        try{
            var next=await GitService.Inspect(path);repoId=repoIndex.ToString();
            token=next.Token;branch=next.Branch;target=next.Target;gitStatus=next.Block;
        }catch{gitStatus="Repository unavailable";}finally{busy=false;}
    }
    private async Task Git(string action,string id,string tag){
        if(busy||Testing||tag.Length==0||id!=repoId||tag!=token||repoIndex>=cfg.Repositories.Count)return;
        busy=true;gitStatus="Working";
        try{gitStatus=await GitService.Execute(cfg.Repositories[repoIndex],action,tag);}
        catch(Exception e){gitStatus=e is TimeoutException?"Git timed out":"Git unavailable";}
        finally{busy=false;}
    }
    public JsonObject Process(JsonObject p){
        string op=p.S("op");int val=p.I("v");
        if(op=="beat"){
            Radio=p.I("radio")==1?(p.I("dfw")==1?"Receiving · FW 0.1.0":"Receiving · unknown FW"):"No heartbeat";
            Joystick=p.I("joy")==1?"Detected · FW "+p.I("jfw"):"Not detected";
            Telemetry=$"{lastAction} · {p.I("mv")} mV · {p.I("raw")}%   Target {p.I("target")}%   Pickup {p.I("taken")}   Keys {p.I("keys")}";
            DialVersion=p.S("fw");
        }else lastAction=Telemetry="Input: "+op;
        try{
            if(op=="release")Release();
            if(!Testing)switch(op){
                case "volume":volume=Audio(val);break;
                case "mute":volume=Audio(mute:true);break;
                case "down":if(!held){mouse_event(2,0,0,0,0);held=true;}break;
                case "up":Release();break;
                case "right":mouse_event(8,0,0,0,0);mouse_event(16,0,0,0,0);break;
                case "move":mouse_event(1,Math.Clamp(p.I("x"),-40,40),Math.Clamp(p.I("y"),-40,40),0,0);break;
                case "wheel":mouse_event(0x800,0,0,120*Math.Clamp(val,-6,6),0);break;
                case "repo":_=SelectRepo(val);break;
                case "fetch":case "push":_=Git(op,p.S("repo"),p.S("preview"));break;
                case "review":reviewStatus=review.Navigate(val);break;
                case "done":reviewStatus=review.Navigate(1,true);break;
                case "detail":reviewStatus=review.Toggle();break;
            }
            if(op=="ready" || op=="beat" && Environment.TickCount-lastRead>=300){lastRead=Environment.TickCount;volume=Audio();}
        }catch(Exception e){if(op is "review" or "done" or "detail")reviewStatus="Word: "+e.GetType().Name;else if(op is "beat" or "volume")volume=-1;}
        if(op is "beat" or "ready")_=Widgets();
        string command=Testing?PendingCalibration:"";PendingCalibration="";
        return new JsonObject{["command"]=command,["op"]="state",["vol"]=volume,["test"]=Testing?1:0,["repo"]=repoId,["name"]=repoIndex<cfg.Repositories.Count?Path.GetFileName(cfg.Repositories[repoIndex]):"",["branch"]=branch,["dest"]=target,["preview"]=token,["git"]=gitStatus,["review"]=reviewStatus,["widget"]=cfg.Widget,["value"]=WidgetValue};
    }
}




