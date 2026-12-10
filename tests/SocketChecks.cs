using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using DialConsole;

public static class SocketChecks
{
    public static async Task Run(string root,string repo){
        var cfg=new Settings{DialMac="001122334455",StorageFolder=root};
        using var probe=new TcpListener(IPAddress.Loopback,0);probe.Start();int port=((IPEndPoint)probe.LocalEndpoint).Port;probe.Stop();
        var link=new Link(cfg,$"http://127.0.0.1:{port}");int pushed=0,released=0;bool down=false;
        var t=await GitService.Inspect(repo);
        link.Connected=online=>{if(!online&&down){down=false;released++;}};
        link.Handle=async p=>{
            if(p.S("op")=="push"){Interlocked.Increment(ref pushed);await GitService.Execute(repo,"push",t.Token);}
            if(p.S("op")=="down")down=true;
            return new JsonObject{["op"]="state"};
        };
        await link.Start();try{
            using var ct=new CancellationTokenSource(TimeSpan.FromSeconds(10));
            async Task Send(ClientWebSocket ws,object o)=>await ws.SendAsync(JsonSerializer.SerializeToUtf8Bytes(o),WebSocketMessageType.Text,true,ct.Token);
            async Task<JsonObject> Read(ClientWebSocket ws){
                var b=new byte[8192];var r=await ws.ReceiveAsync(new ArraySegment<byte>(b),ct.Token);
                return JsonNode.Parse(b.AsSpan(0,r.Count))!.AsObject();
            }
            async Task<(ClientWebSocket,string)> Connect(){
                var ws=new ClientWebSocket();await ws.ConnectAsync(new Uri($"ws://127.0.0.1:{port}/dial"),ct.Token);
                await Send(ws,new{mac=cfg.DialMac,proto=1,nonce="0123456789ABCDEF"});var hello=await Read(ws);
                if(hello.S("tag")!=Link.Sign(cfg.Key,"S",hello.S("session"),0,hello.S("body")))throw new Exception("Server authentication");
                return(ws,hello.S("session"));
            }
            object Packet(string session,int seq,string op){
                var body=JsonSerializer.Serialize(new{op});
                return new{session,seq,body,tag=Link.Sign(cfg.Key,"D",session,seq,body)};
            }
            async Task ExpectClose(ClientWebSocket ws){
                try{await Read(ws);}catch(Exception e) when(e is WebSocketException or JsonException or InvalidOperationException){return;}
                throw new Exception("Replay accepted");
            }
            var (first,id)=await Connect();
            using(first){
                await Send(first,Packet(id,1,"ready"));await Read(first);
                // A simultaneous USB handshake cannot acquire the control session.
                var inbound=new Queue<JsonObject>();
                inbound.Enqueue(new JsonObject{["mac"]=cfg.DialMac,["proto"]=1,["nonce"]="FEDCBA9876543210"});
                async Task ContestUsb(){
                    await link.Session(_=>Task.FromResult(inbound.Dequeue()),(bytes,_)=>{
                        var challenge=JsonNode.Parse(bytes)!.AsObject();
                        inbound.Enqueue(JsonSerializer.SerializeToNode(Packet(challenge.S("session"),1,"ready"))!.AsObject());
                        return Task.CompletedTask;
                    },ct.Token);
                }
                try{await ContestUsb();throw new Exception("Concurrent USB session admitted");}
                catch(IOException e) when(e.Message=="Session unavailable"){}
                await Send(first,Packet(id,2,"down"));await Read(first);
                await Send(first,Packet(id,3,"push"));await Read(first);
                await Send(first,Packet(id,3,"push"));await ExpectClose(first);
            }
            var (second,id2)=await Connect();
            using(second){await Send(second,Packet(id,3,"push"));await ExpectClose(second);}
            if(id==id2 || pushed!=1 || released!=1 || down)throw new Exception("Session/drag invariants failed");
            var serial=new Queue<JsonObject>();
            serial.Enqueue(new JsonObject{["mac"]=cfg.DialMac,["proto"]=1,["nonce"]="FEDCBA9876543210"});
            int replies=0;
            using var unplug=new CancellationTokenSource(TimeSpan.FromSeconds(2));
            await link.Session(_=>Task.FromResult(serial.Dequeue()),(data,_)=>{
                var response=JsonNode.Parse(data)!.AsObject();
                string sid=response.S("session");
                if(response.S("tag")!=Link.Sign(cfg.Key,"S",sid,replies,response.S("body")))throw new Exception("USB signature");
                if(replies<2)serial.Enqueue(JsonSerializer.SerializeToNode(Packet(sid,replies+1,replies==0?"ready":"down"))!.AsObject());
                else unplug.Cancel();
                replies++;return Task.CompletedTask;
            },unplug.Token);
            if(down||released!=2||replies!=3||pushed!=1)throw new Exception("USB disconnect did not release drag");
            Console.WriteLine("PASS USB signed round trips, exclusive transport ownership, USB drag release");
            Console.WriteLine("PASS authenticated loopback, duplicate push executed once, previous session rejected, drag released");
        }finally{await link.Stop();}
    }
}
