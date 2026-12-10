using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace DialConsole;

public sealed class Link(Settings config,string endpoint="http://0.0.0.0:8765")
{
    private WebApplication? app;
    private int active;
    private CancellationTokenSource? wirelessStop;
    public Func<JsonObject,Task<JsonObject>> Handle {get; set;} = _=>Task.FromResult(new JsonObject());
    public Action<bool> Connected {get;set;} = _=>{};
    public Action<string> Log {get;set;} = _=>{};
    public static string Sign(string key,string direction,string session,int seq,string body)=>
        Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(key),Encoding.UTF8.GetBytes($"{direction}|{session}|{seq}|{body}")));
    private static async Task<JsonObject> Read(WebSocket ws,CancellationToken ct){
        using var buffer=new MemoryStream();byte[] part=new byte[2048];
        WebSocketReceiveResult packet;
        do{
            packet=await ws.ReceiveAsync(new ArraySegment<byte>(part),ct);
            if(packet.MessageType!=WebSocketMessageType.Text || buffer.Length+packet.Count>8192)throw new IOException("Invalid frame");
            buffer.Write(part,0,packet.Count);
        }while(!packet.EndOfMessage);
        return JsonNode.Parse(buffer.ToArray())?.AsObject()??throw new IOException("Invalid message");
    }
    public async Task Start(){
        var builder=WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();builder.WebHost.UseUrls(endpoint);
        app=builder.Build();app.UseWebSockets();app.Map("/dial",Serve);
        wirelessStop=new CancellationTokenSource();
        await app.StartAsync();
    }
    public async Task Stop(){
        wirelessStop?.Cancel();
        if(app!=null){await app.StopAsync();await app.DisposeAsync();app=null;}
        wirelessStop?.Dispose();wirelessStop=null;
    }
    private async Task Serve(HttpContext context){
        if(!context.WebSockets.IsWebSocketRequest){context.Response.StatusCode=400;return;}
        using var ws=await context.WebSockets.AcceptWebSocketAsync();
        using var stop=CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted,wirelessStop!.Token);
        try{
            await Session(ct=>Read(ws,ct),(bytes,ct)=>ws.SendAsync(new ArraySegment<byte>(bytes),WebSocketMessageType.Text,true,ct),stop.Token);
        }catch(Exception e){Log(e is IOException ? e.Message:"Wireless session ended");}
        finally{ws.Abort();}
    }
    public async Task Session(Func<CancellationToken,Task<JsonObject>> read,Func<byte[],CancellationToken,Task> write,CancellationToken cancel){
        bool owns=false;
        try{
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(cancel);
            timeout.CancelAfter(3500);
            var hello=await read(timeout.Token);
            if(config.DialMac==""||config.DialMac!=hello.S("mac")||hello.I("proto")!=1||hello.S("nonce").Length!=16) throw new IOException("Unexpected identity or protocol");
            var session=hello.S("nonce")+Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
            string key=config.Key;
            int sent=0,received=0;
            async Task Send(JsonObject payload){
                var body=payload.ToJsonString();
                var bytes=JsonSerializer.SerializeToUtf8Bytes(new {session,seq=sent,body,tag=Sign(key,"S",session,sent,body)});
                await write(bytes,timeout.Token);sent++;
            }
            await Send(new JsonObject{["op"]="challenge"});
            while(!cancel.IsCancellationRequested){
                timeout.CancelAfter(3500);
                var frame=await read(timeout.Token);
                timeout.Token.ThrowIfCancellationRequested();
                if(config.Key!=key || config.DialMac!=hello.S("mac"))throw new IOException("Pairing replaced");
                var body=frame.S("body");
                if(frame.I("seq")!=received+1 || frame.S("session")!=session ||
                    !CryptographicOperations.FixedTimeEquals(Convert.FromHexString(frame.S("tag")),Convert.FromHexString(Sign(key,"D",session,received+1,body))))throw new IOException("Authentication or sequence failed");
                received++;
                var payload=JsonNode.Parse(body)!.AsObject();
                if(!owns){
                    if(payload.S("op")!="ready" || Interlocked.CompareExchange(ref active,1,0)!=0)throw new IOException("Session unavailable");
                    owns=true;Connected(true);
                }
                // A Git operation may outlast the heartbeat. The UI queues it separately.
                var reply=await Handle(payload);
                await Send(reply);
            }
        }finally{if(owns){Connected(false);Interlocked.Exchange(ref active,0);}}
    }
}
