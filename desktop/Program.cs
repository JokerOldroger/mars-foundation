using System.Diagnostics;
using System.Drawing.Drawing2D;

namespace DialConsole;

internal static class Program
{
    [STAThread] static void Main(){
        ApplicationConfiguration.Initialize();
        using var single=new Mutex(true,"Local\\MarsDialConsole",out bool first);
        if(!first)return;
        Application.Run(new ConsoleWindow(Settings.Load()));
    }
}
public sealed class ConsoleWindow:Form
{
    readonly Settings cfg;
    readonly Review review;
    readonly Engine engine;
    readonly Link link;
    readonly NotifyIcon tray;
    readonly FlowLayoutPanel nav=new(){Dock=DockStyle.Left,Width=170,FlowDirection=FlowDirection.TopDown,Padding=new(12,22,10,10),BackColor=Color.FromArgb(239,246,253)};
    readonly FlowLayoutPanel page=new(){Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true,Padding=new(24)};
    readonly Label status=new(){Dock=DockStyle.Bottom,Height=44,Padding=new(12,4,8,4)};
    readonly List<string> logs=[];
    readonly Dictionary<string,Label> live=[];
    bool online,exit,switching,wifiStarted;
    CancellationTokenSource? usbStop;
    Task usbTask=Task.CompletedTask;
    async Task ChangeConnection(string port,bool remember){
        if(switching)return;
        switching=true;
        try{
            if(usbStop!=null){
                usbStop.Cancel();await usbTask;usbStop.Dispose();usbStop=null;
            }
            if(wifiStarted){await link.Stop();wifiStarted=false;}
            cfg.UsbPort=port;if(remember)cfg.Save();
            if(port==""){
                await link.Start();wifiStarted=true;Note("Wi-Fi mode · listening on LAN port 8765");
            }else{
                var stop=new CancellationTokenSource();usbStop=stop;
                Note("Connecting by USB · "+port);
                usbTask=Task.Run(async ()=>{
                    try{
                        string lastError="";
                        while(!stop.IsCancellationRequested){
                            try{
                                if(System.IO.Ports.SerialPort.GetPortNames().Contains(port,StringComparer.OrdinalIgnoreCase))
                                    await UsbConnection.Run(port,cfg,link,s=>BeginInvoke(()=>Note(s)),stop.Token);
                            }catch(Exception e) when(!stop.IsCancellationRequested){
                                if(lastError!=e.Message){lastError=e.Message;BeginInvoke(()=>Note("USB: "+e.Message));}
                                if(e is InvalidDataException)break;
                            }
                            await Task.Delay(1200,stop.Token);
                        }
                    }
                    catch(OperationCanceledException) when(stop.IsCancellationRequested){}
                    catch(Exception e){if(!stop.IsCancellationRequested&&!IsDisposed)BeginInvoke(()=>Note("USB: "+e.Message));}
                });
            }
            RefreshLive();
        }catch(Exception e){Note(e.Message);}finally{switching=false;}
    }
    public ConsoleWindow(Settings settings,bool startHost=true){
        cfg=settings;review=new(cfg);engine=new(cfg,review);link=new(cfg);
        Text="Dial Console";Size=new(900,660);MinimumSize=new(760,550);Font=new("Segoe UI",10);BackColor=Color.White;
        Controls.Add(page);Controls.Add(nav);Controls.Add(status);
        foreach(string name in new[]{"Devices","Preferences","Git & Review","Firmware","Shortcuts","Diagnostics"})
            nav.Controls.Add(Button(name,()=>ShowPage(name),145));
        tray=new(){Text=Text,Visible=true,Icon=SystemIcons.Application,ContextMenuStrip=new()};
        tray.ContextMenuStrip.Items.Add("Open",null,(_,_)=>{Show();Activate();});
        tray.ContextMenuStrip.Items.Add("Exit",null,(_,_)=>{exit=true;Close();});
        tray.DoubleClick+=(_,_)=>{Show();Activate();};
        FormClosing+=(_,e)=>{if(!exit && e.CloseReason==CloseReason.UserClosing){e.Cancel=true;if(engine.Testing)ShowPage("Devices");Hide();}else{engine.Release();tray.Visible=false;}};
        link.Log=s=>BeginInvoke(()=>Note(s));
        link.Connected=b=>Invoke(()=>{online=b;if(!b)engine.Release();RefreshLive();});
        link.Handle=p=>(Task<System.Text.Json.Nodes.JsonObject>)Invoke(()=>Task.FromResult(engine.Process(p)))!;
        Shown+=async (_,_)=>{if(!startHost)return;try{cfg.Save();if(cfg.Report!=""&&File.Exists(cfg.Report)){try{review.Import(cfg.Report,cfg.Manuscript);}catch(Exception e){Note("Review import: "+e.Message);}}
            await ChangeConnection(cfg.UsbPort,false);await engine.SelectRepo(0);}catch(Exception e){Note(e.Message);}};
        var timer=new System.Windows.Forms.Timer{Interval=300};timer.Tick+=(_,_)=>RefreshLive();timer.Start();
        FormClosed+=(_,_)=>{usbStop?.Cancel();timer.Dispose();tray.Dispose();};
        ShowPage("Devices");
    }
    static Button Button(string title,Action click,int width=190){
        var b=new Button{Text=title,UseMnemonic=false,Width=width,Height=37,FlatStyle=FlatStyle.Flat,BackColor=Color.White};
        b.FlatAppearance.BorderColor=Color.FromArgb(205,216,228);b.Click+=(_,_)=>{try{click();}catch(Exception e){MessageBox.Show(e.Message,"Dial Console");}};return b;
    }
    void Note(string s){status.Text=s;logs.Add(DateTime.Now.ToString("T")+"  "+s);if(logs.Count>200)logs.RemoveAt(0);}
    void Heading(string text)=>page.Controls.Add(new Label{Text=text,Font=new("Segoe UI",22,FontStyle.Bold),AutoSize=true,Margin=new(0,0,0,18)});
    void Add(string name,Action action)=>page.Controls.Add(Button(name,action,270));
    private static PictureBox Thumbnail(string key,Rectangle bounds){
        string path=Path.Combine(AppContext.BaseDirectory,"assets",key+".png");
        using var source=new Bitmap(path);
        var bitmap=new Bitmap(source);
        var box=new PictureBox{Bounds=bounds,Image=bitmap,SizeMode=PictureBoxSizeMode.Zoom};
        box.Disposed+=(_,_)=>bitmap.Dispose();
        return box;
    }
    void Row(string key,string name){
        var row=new FlowLayoutPanel{Width=525,Height=60,FlowDirection=FlowDirection.LeftToRight,WrapContents=false};
        row.Controls.Add(Thumbnail(key,new Rectangle(0,0,66,48)));
        row.Controls.Add(new Label{Text=name,Width=160,Height=45,TextAlign=ContentAlignment.MiddleLeft,Font=new("Segoe UI",11,FontStyle.Bold)});
        var label=new Label{Width=260,Height=45,TextAlign=ContentAlignment.MiddleLeft};row.Controls.Add(label);live[key]=label;page.Controls.Add(row);
    }
    void DialCard(){
        var card=new Panel{Width=520,Height=108,Margin=new(0,0,0,14),BackColor=Color.White};
        card.Paint+=(_,e)=>{using var pen=new Pen(Color.FromArgb(200,214,226));e.Graphics.DrawRectangle(pen,0,0,card.Width-1,card.Height-1);};
        card.Controls.Add(Thumbnail("dial",new Rectangle(14,19,68,68)));
        card.Controls.Add(new Label{Text="M5Stack Dial v1.1",AutoSize=true,Location=new(95,22),Font=new("Segoe UI",15,FontStyle.Bold)});
        var connection=new Label{Location=new(96,62),Width=270,ForeColor=Color.DimGray};
        live["dial"]=connection;card.Controls.Add(connection);
        var test=Button("Test inputs",()=>ShowPage("Test inputs"),112);
        test.Location=new(392,33);test.BackColor=Color.FromArgb(0,116,208);test.ForeColor=Color.White;test.FlatAppearance.BorderSize=0;
        card.Controls.Add(test);page.Controls.Add(card);
    }
    void RefreshLive(){
        foreach(var (id,label) in live)label.Text=id switch{
            "dial"=>online?"Connected via "+(cfg.UsbPort==""?"Wi-Fi":"USB "+cfg.UsbPort)+" · "+engine.DialVersion:(cfg.UsbPort==""?"Offline · Wi-Fi":"Offline · USB "+cfg.UsbPort),
            "dual"=>online?engine.Radio:"No current heartbeat","joy"=>online?engine.Joystick:"No current report",
            "fader"=>cfg.FaderChecked==""?"Calibration unverified":"Manually checked "+cfg.FaderChecked,
            "hex"=>cfg.HexChecked==""?"Mapping unverified":"Manually checked "+cfg.HexChecked,
            _=>engine.Telemetry};
    }
    void ShowPage(string name){
        engine.SetTest(name=="Test inputs");live.Clear();while(page.Controls.Count>0)page.Controls[0].Dispose();
        foreach(Button item in nav.Controls){item.TextAlign=ContentAlignment.MiddleLeft;item.FlatAppearance.BorderSize=0;item.BackColor=item.Text==name?Color.FromArgb(205,235,249):nav.BackColor;}
        Heading(name=="Devices"?"My devices":name);
        switch(name){
            case "Devices":
                DialCard();Row("dual","Chain DualKey");Row("joy","Chain Joystick");Row("fader","Unit Fader");Row("hex","Unit HEX");
                Add("Connect via USB",async ()=>{try{string? p=Dialogs.PickPort();if(p!=null)await ChangeConnection(p,true);}catch(Exception e){Note(e.Message);}});
                Add("Use Wi-Fi",async ()=>await ChangeConnection("",true));
                Add("Set up Wi-Fi / pair accessory",async ()=>{try{if(switching)return;if(cfg.UsbPort!=""||!wifiStarted)await ChangeConnection("",true);await Dialogs.Setup(cfg,Note,()=>online);}catch(Exception e){Note(e.Message);}});
                break;
            case "Test inputs":
                Row("test","Live inputs");Add("Capture slider minimum",()=>engine.PendingCalibration="low");Add("Capture slider maximum",()=>engine.PendingCalibration="high");
                Add("Record Fader check",()=>{cfg.FaderChecked=DateTime.Today.ToString("yyyy-MM-dd");cfg.Save();});
                Add("Record HEX mapping check",()=>{cfg.HexChecked=DateTime.Today.ToString("yyyy-MM-dd");cfg.Save();});
                Add("Finish test",()=>ShowPage("Devices"));break;
            case "Preferences":
                Add("Home widget · "+cfg.Widget,()=>{string[] w=["Timer","Weather","Stocks"];int i=Dialogs.Pick("Home widget",w);if(i>=0)cfg.Widget=w[i];cfg.Save();ShowPage(name);});
                Add("Weather location and feed",()=>{cfg.Location=Dialogs.Prompt("Location",cfg.Location)??cfg.Location;cfg.WeatherUrl=Dialogs.Prompt("HTTPS JSON feed · {value} = location",cfg.WeatherUrl)??cfg.WeatherUrl;cfg.Save();});
                Add("Stock symbol and feed",()=>{cfg.Symbol=Dialogs.Prompt("Symbol",cfg.Symbol)??cfg.Symbol;cfg.StockUrl=Dialogs.Prompt("HTTPS JSON feed · {value} = symbol",cfg.StockUrl)??cfg.StockUrl;cfg.Save();});break;
            case "Git & Review":
                foreach(var path in cfg.Repositories)page.Controls.Add(new Label{Text=path,AutoSize=true});
                Add("Add Git repository",async ()=>{using var dlg=new FolderBrowserDialog();if(dlg.ShowDialog()!=DialogResult.OK)return;
                    try{var r=await GitService.Run(dlg.SelectedPath,"rev-parse","--show-toplevel");if(r.Code!=0)throw new IOException("Not a Git worktree");
                        var path=Path.GetFullPath(r.Output);if(!cfg.Repositories.Contains(path,StringComparer.OrdinalIgnoreCase))cfg.Repositories.Add(path);cfg.Save();await engine.SelectRepo(0);ShowPage(name);}
                    catch(Exception e){Note(e.Message);}});
                Add("Remove repository",async ()=>{int i=Dialogs.Pick("Remove from allowlist",cfg.Repositories.ToArray());if(i>=0){cfg.Repositories.RemoveAt(i);cfg.Save();await engine.SelectRepo(0);ShowPage(name);}});
                Add("Import review report and manuscript",()=>{using var file=new OpenFileDialog{Filter="Review JSON|*.json"};if(file.ShowDialog()!=DialogResult.OK)return;var report=file.FileName;
                    file.Filter="Word manuscript|*.docx";file.FileName="";if(file.ShowDialog()!=DialogResult.OK)return;review.Import(report,file.FileName);Note(review.Status);});
                Add("Locate current passage",()=>Note(review.Navigate(0)));break;
            case "Firmware":
                page.Controls.Add(new Label{AutoSize=true,Text=$"Protocol 1 · Config {cfg.ConfigVersion} · Targets: Dial 0.2.0 · DualKey 0.1.0\nDial: {(online?engine.DialVersion:"Unknown")}   DualKey: {engine.Radio}\nUpgrade Dial first, then DualKey; both require protocol 1."});
                                foreach(string device in new[]{"Dial","DualKey","Joystick","Fader","HEX"}){
                    Add(device+" · HW "+cfg.HardwareRevisions.GetValueOrDefault(device,"unregistered"),()=>{
                        var revision=Dialogs.Prompt("Hardware revision from board label",cfg.HardwareRevisions.GetValueOrDefault(device,""));
                        if(revision!=null){cfg.HardwareRevisions[device]=revision;cfg.Save();ShowPage(name);}
                    });
                }
                foreach(var model in new[]{"Dial","DualKey"})Add("Flash "+model+"…",async ()=>{try{using var pick=new OpenFileDialog{Filter="Flash kit|Flash-Dial.ps1"};if(pick.ShowDialog()!=DialogResult.OK)return;
                    var p=new ProcessStartInfo("powershell.exe"){UseShellExecute=true};foreach(var s in new[]{"-NoProfile","-NoExit","-File",pick.FileName,"-Device",model})p.ArgumentList.Add(s);var previous=cfg.UsbPort;
                    if(previous!="")await ChangeConnection("",false);
                    try{using var flashing=Process.Start(p);if(flashing!=null)await flashing.WaitForExitAsync();}
                    finally{if(previous!="")await ChangeConnection(previous,false);}
                }catch(Exception e){Note(e.Message);}});break;
            case "Shortcuts":page.Controls.Add(new Label{AutoSize=true,Text="Home    Rotate to browse · Left to enter · Right to mute\nPaint    Turn for color · Left to paint · Right to undo\nPointer    Left to drag · Right to click · Turn to scroll\nGit    Left to fetch · Right to push · Turn to select repository\nReview    Turn to browse · Left for source · Right to mark reviewed\nHold Right for one second to return home."});break;
            default:page.Controls.Add(new TextBox{Multiline=true,ReadOnly=true,Width=500,Height=300,ScrollBars=ScrollBars.Vertical,Lines=logs.ToArray()});break;
        }
        RefreshLive();
    }
}
