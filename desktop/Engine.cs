using System.Text.Json.Nodes;


namespace DialConsole;

public sealed class Engine(Settings cfg,Review review,IWindowsInput? output=null)
{
    private readonly IWindowsInput input=output??new WindowsInput();
    private bool held,busy;
    private int repoIndex;
    private string previewPath="",repoId="",token="",branch="",target="",gitStatus="",reviewStatus="";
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
    public void Release(){if(held){input.Mouse(4);held=false;}}
    public void SetTest(bool on){Release();Testing=on;}
    public async Task Widgets(){
        string template=cfg.Widget=="Weather"?cfg.WeatherUrl:cfg.StockUrl;
        string location=cfg.Widget=="Weather"?cfg.Location:cfg.Symbol;
        string fingerprint=template+"|"+location+"|"+cfg.Widget;
        if(cfg.Widget=="Timer"){widgetConfig="";WidgetValue="No data";return;}
        if(fingerprint==widgetConfig && DateTime.UtcNow-widgetAt<TimeSpan.FromMinutes(5))return;
        widgetAt=DateTime.UtcNow;widgetConfig=fingerprint;
        try{
            string result=await WidgetFeeds.Query(http,cfg.Widget,location,template);
            if(widgetConfig==fingerprint)WidgetValue=result;
        }catch{if(widgetConfig==fingerprint)WidgetValue="Unavailable";}
    }
    public async Task SelectRepo(int change){
        if(busy)return;
        if(cfg.Repositories.Count==0){repoId=token=branch=target="";gitStatus="Configure a repository";return;}
        repoIndex=(repoIndex+cfg.Repositories.Count+Math.Sign(change))%cfg.Repositories.Count;
        string path=cfg.Repositories[repoIndex];
        busy=true;token="";
        try{
            var next=await GitService.Inspect(path);repoId=repoIndex.ToString();
            previewPath=path;token=next.Token;branch=next.Branch;target=next.Target;gitStatus=next.Block;
        }catch{gitStatus="Repository unavailable";}finally{busy=false;}
    }
    private async Task Git(string action,string id,string tag){
        if(busy||Testing||tag.Length==0||id!=repoId||tag!=token||repoIndex>=cfg.Repositories.Count)return;
        if(!string.Equals(cfg.Repositories[repoIndex],previewPath,StringComparison.OrdinalIgnoreCase)){await SelectRepo(0);return;}
        var path=previewPath;
        busy=true;gitStatus="Working";
        try{gitStatus=await GitService.Execute(path,action,tag);}
        catch(Exception e){gitStatus=e is TimeoutException?"Git timed out":"Git unavailable";}
        finally{busy=false;}
        if(gitStatus=="Target changed; preview again"){await SelectRepo(0);gitStatus="Target changed; check preview";}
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
                case "volume":volume=input.Volume(val);break;
                case "mute":volume=input.Volume(mute:true);break;
                case "down":if(!held){input.Mouse(2);held=true;}break;
                case "up":Release();break;
                case "right":input.Mouse(8);input.Mouse(16);break;
                case "move":input.Mouse(1,Math.Clamp(p.I("x"),-40,40),Math.Clamp(p.I("y"),-40,40));break;
                case "wheel":input.Mouse(0x800,0,0,120*Math.Clamp(val,-6,6));break;
                case "repo":_=SelectRepo(val);break;
                case "fetch":case "push":_=Git(op,p.S("repo"),p.S("preview"));break;
                case "review":reviewStatus=review.Navigate(val);break;
                case "done":reviewStatus=review.Navigate(1,true);break;
                case "detail":reviewStatus=review.Toggle();break;
            }
            if(op=="ready" || op=="beat" && Environment.TickCount-lastRead>=300){lastRead=Environment.TickCount;volume=input.Volume();}
        }catch(Exception e){if(op is "review" or "done" or "detail")reviewStatus="Word: "+e.GetType().Name;else if(op is "beat" or "volume")volume=-1;}
        if(op is "beat" or "ready")_=Widgets();
        string command=Testing?PendingCalibration:"";PendingCalibration="";
        return new JsonObject{["command"]=command,["op"]="state",["vol"]=volume,["test"]=Testing?1:0,["repo"]=repoId,["name"]=repoIndex<cfg.Repositories.Count?Path.GetFileName(cfg.Repositories[repoIndex]):"",["branch"]=branch,["dest"]=target,["preview"]=token,["git"]=gitStatus,["review"]=reviewStatus,["widget"]=cfg.Widget,["value"]=WidgetValue};
    }
}
