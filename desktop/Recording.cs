using System.Net.WebSockets;
using System.Security.Cryptography;

namespace FlowDeck;

// The OBS tile only queries status. Explicit plugin actions use a separate connection.
internal sealed class Recording : IDisposable {
    ClientWebSocket? socket;
    string? previous;
    long next;
    Task<string>? pending;
    readonly CancellationTokenSource stop=new();
    string status="확인 중";
    public string Read(bool visible,string? secret){
        if(pending is {IsCompleted:true}){
            status=pending.Result;pending=null;
            next=Environment.TickCount64+(socket==null?12000:1000);
        }
        if(!visible){
            if(pending==null)Disconnect();
            return "";
        }
        if(pending==null&&(secret!=previous||Environment.TickCount64>=next)){
            if(secret!=previous)Disconnect();
            previous=secret;
            pending=Query(secret);
        }
        return status;
    }
    static string Hash(string value)=>Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    public Task<string> Toggle(string? secret)=>Query(secret,true);
    async Task<string> Query(string? secret,bool toggle=false){
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
        timeout.CancelAfter(3000);
        var ct=timeout.Token;
        async Task<JsonElement> Receive(int op){
            var buffer=new byte[16384];int n=0;
            while(n<buffer.Length){
                var read=await socket!.ReceiveAsync(buffer.AsMemory(n),ct);
                if(read.MessageType!=WebSocketMessageType.Text)throw new IOException();
                n+=read.Count;
                if(!read.EndOfMessage)continue;
                using var doc=JsonDocument.Parse(buffer.AsMemory(0,n));
                if(doc.RootElement.GetProperty("op").GetInt32()!=op)throw new InvalidDataException();
                return doc.RootElement.GetProperty("d").Clone();
            }
            throw new InvalidDataException();
        }
        Task Send(object body)=>socket!.SendAsync(new ArraySegment<byte>(JsonSerializer.SerializeToUtf8Bytes(body)),WebSocketMessageType.Text,true,ct);
        try{
            if(socket==null){
                socket=new ClientWebSocket();
                socket.Options.Proxy=null;
                await socket.ConnectAsync(new Uri("ws://127.0.0.1:4455"),ct);
                var hello=await Receive(0);
                var identify=new Dictionary<string,object>{{"rpcVersion",1},{"eventSubscriptions",0}};
                if(hello.TryGetProperty("authentication",out var auth)){
                    var password=SecretStore.Unprotect(secret);
                    if(string.IsNullOrEmpty(password)){Disconnect();if(toggle)throw new IOException();return "암호 설정 필요";}
                    identify["authentication"]=Hash(Hash(password+auth.GetProperty("salt").GetString())+auth.GetProperty("challenge").GetString());
                }
                await Send(new{op=1,d=identify});await Receive(2);
            }
            if(toggle){
                await Send(new{op=6,d=new{requestType="ToggleRecord",requestId="toggle"}});
                var result=await Receive(7);
                if(!result.GetProperty("requestStatus").GetProperty("result").GetBoolean())throw new IOException();
                return result.GetProperty("responseData").GetProperty("outputActive").GetBoolean()?"녹화 시작":"녹화 종료";
            }
            await Send(new{op=6,d=new{requestType="GetRecordStatus",requestId="deck"}});
            var response=(await Receive(7)).GetProperty("responseData");
            return !response.GetProperty("outputActive").GetBoolean()?"대기":response.GetProperty("outputPaused").GetBoolean()?"일시 정지":"녹화 중";
        }catch{Disconnect();if(toggle)throw new Exception("OBS 연결 및 암호 확인");return "연결 확인";}
    }
    void Disconnect(){socket?.Dispose();socket=null;}
    public void Dispose(){stop.Cancel();Disconnect();stop.Dispose();}
}
