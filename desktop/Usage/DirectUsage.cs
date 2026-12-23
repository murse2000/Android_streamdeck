using System.Net.Http;

namespace FlowDeck;

internal sealed record Quota(string period, int? remaining, long resetAt);
internal sealed record ServiceUsage(string name, Quota[] limits);

// Only the immutable tablet snapshot crosses from the dispatcher to the socket thread.
internal sealed class DirectUsage(Studio data) {
    internal static readonly string[] Names=["Codex","OpenCode Go","Claude","Gemini"];
    static readonly HttpClient Client=new(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false});
    sealed class Source {
        public DateTimeOffset Due, Success;
        public bool Busy;
        public int Generation;
        public string Status="연결 대기";
        public Quota[] Values=[];
    }
    readonly Source[] sources=Names.Select(_=>new Source()).ToArray();
    public volatile ServiceUsage[] Snapshot=[];
    public string Status(int i)=>sources[i].Status;
    public bool Enabled(int i)=>data.Usage&&!data.HiddenServices.Contains(Names[i]);

    public void Reset(){
        foreach(var s in sources){
            s.Generation++;s.Values=[];s.Due=default;s.Status="대기 중";
        }
        Snapshot=[];
    }
    public void Tick(bool connected,bool manual=false){
        var now=DateTimeOffset.UtcNow;
        for(int i=0;i<sources.Length;i++){
            var s=sources[i];
            if(!Enabled(i))continue;
            if(!s.Busy && (manual||connected&&s.Due<=now))Refresh(i,s);
        }
        Snapshot=Names.Select((name,i)=>new ServiceUsage(name,Enabled(i)?Visible(i,now):[]))
            .Where(x=>x.limits.Length>0).ToArray();
    }
    Quota[] Visible(int i,DateTimeOffset now){
        var s=sources[i];
        return s.Values.Select(q=>now-s.Success>TimeSpan.FromMinutes(15)||q.resetAt<=now.ToUnixTimeSeconds()
            ? q with {remaining=null}:q).ToArray();
    }
    async void Refresh(int i,Source s){
        int generation=s.Generation;
        s.Busy=true;s.Status="조회 중…";
        var retry=TimeSpan.FromMinutes(3);
        try{
            var values=await Task.Run(()=>Read(i));
            if(generation!=s.Generation)return;
            if(values.Length==0)throw new InvalidDataException();
            s.Success=DateTimeOffset.UtcNow;s.Values=values;s.Status=$"{DateTime.Now:HH:mm:ss} 갱신";
            var reset=values.Select(q=>q.resetAt-s.Success.ToUnixTimeSeconds()).Where(t=>t>0).DefaultIfEmpty(180).Min();
            retry=TimeSpan.FromSeconds(Math.Min(180,reset+2));
        }catch(Exception ex){
            if(generation!=s.Generation)return;
            s.Status=ex switch {
                OpenCodeGoNotConfiguredException or OpenCodeGoAuthException=>"Go 키 확인 필요",
                ClaudeNotConfiguredException or ClaudeAuthException=>"Claude Code 로그인 필요",
                GeminiNotConfiguredException=>"agy 설치 필요",
                GeminiAuthException=>"agy 로그인 필요",
                FileNotFoundException=>"Codex CLI 설치 필요",
                UnauthorizedAccessException=>"Codex 로그인 확인",
                OpenCodeGoRateLimitException or GeminiRateLimitException or ClaudeRateLimitException=>"요청 제한 · 15분 뒤 재시도",
                OperationCanceledException or TimeoutException=>"응답 시간 초과",
                _=>"조회 실패 · 연결 및 로그인 확인"
            };
            if(ex is OpenCodeGoRateLimitException or GeminiRateLimitException or ClaudeRateLimitException)
                retry=TimeSpan.FromMinutes(15);
            if(ex is OpenCodeGoAuthException or OpenCodeGoNotConfiguredException or ClaudeAuthException or ClaudeNotConfiguredException or GeminiAuthException or UnauthorizedAccessException)
                s.Values=[];
        }finally{
            s.Busy=false;
            if(s.Generation==generation)s.Due=DateTimeOffset.UtcNow+retry;
        }
    }
    static Quota Limit(int minutes,int used,long reset)=>new(minutes switch {300=>"5H",10080=>"W",0=>"M",_=>""},100-Math.Clamp(used,0,100),reset);
    async Task<Quota[]> Read(int i){
        if(i==0)return await Codex();
        if(i==1)return (await OpenCodeGoUsage.ReadAsync(Client,GoKey())).Select(q=>Limit(q.WindowMinutes,q.UsedPercent,q.ResetsAt)).ToArray();
        if(i==2)return (await ClaudeUsage.ReadAsync(Client,ClaudeCredentialStore.Read().Token))
            .Where(q=>q.Key is "rolling" or "weekly").Select(q=>Limit(q.WindowMinutes,q.UsedPercent,q.ResetsAt)).ToArray();
        return GeminiUsage.Read().Select(q=>Limit(q.WindowMinutes,q.UsedPercent,q.ResetsAt)).ToArray();
    }
    string GoKey(){
        if(!string.IsNullOrEmpty(data.GoSecret))return SecretStore.Unprotect(data.GoSecret)??throw new OpenCodeGoNotConfiguredException();
        var env=Environment.GetEnvironmentVariable("OPENCODE_GO_API_KEY");
        if(!string.IsNullOrWhiteSpace(env))return env.Trim();
        string root=Environment.GetEnvironmentVariable("XDG_DATA_HOME")??
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".local","share");
        var path=Path.Combine(root,"opencode","auth.json");
        if(File.Exists(path)){
            using var doc=JsonDocument.Parse(File.ReadAllBytes(path));
            if(doc.RootElement.TryGetProperty("opencode-go",out var go)&&go.TryGetProperty("key",out var key))
                return key.GetString()??"";
        }
        throw new OpenCodeGoNotConfiguredException();
    }
    static string CodexPath(){
        var root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"OpenAI","Codex","bin");
        if(Directory.Exists(root)&&Directory.EnumerateFiles(root,"codex.exe",SearchOption.AllDirectories)
            .OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault() is {} installed)return installed;
        foreach(var dir in (Environment.GetEnvironmentVariable("PATH")??"").Split(Path.PathSeparator)){
            var path=Path.Combine(dir.Trim('"'),"codex.exe");
            if(Path.IsPathFullyQualified(path)&&File.Exists(path))return path;
        }
        throw new FileNotFoundException();
    }
    static async Task<Quota[]> Codex(){
        Directory.CreateDirectory(Studio.Root);
        var psi=new ProcessStartInfo(CodexPath()){
            WorkingDirectory=Studio.Root,UseShellExecute=false,CreateNoWindow=true,
            RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,
            StandardInputEncoding=new UTF8Encoding(false),StandardOutputEncoding=Encoding.UTF8
        };
        psi.ArgumentList.Add("app-server");psi.ArgumentList.Add("--stdio");
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(25));
        using var p=Process.Start(psi)??throw new InvalidOperationException();
        p.BeginErrorReadLine();
        async Task<JsonElement> Request(int id,string method,object args){
            await p.StandardInput.WriteLineAsync(JsonSerializer.Serialize(new{id,method,@params=args}));
            while(await p.StandardOutput.ReadLineAsync(timeout.Token) is {} line){
                using var message=JsonDocument.Parse(line);
                var root=message.RootElement;
                if(!root.TryGetProperty("id",out var value)||value.ToString()!=id.ToString())continue;
                if(!root.TryGetProperty("result",out var result))throw new UnauthorizedAccessException();
                return result.Clone();
            }
            throw new EndOfStreamException();
        }
        try{
            p.StandardInput.AutoFlush=true;
            await Request(1,"initialize",new{clientInfo=new{name="flow-deck",title="Flow Deck",version="1.1.0"},capabilities=new{experimentalApi=false}});
            await p.StandardInput.WriteLineAsync("{\"method\":\"initialized\"}");
            var result=await Request(2,"account/rateLimits/read",new{excludeResetCreditDetails=true});
            var limits=result.GetProperty("rateLimits");
            if(result.TryGetProperty("rateLimitsByLimitId",out var ids)&&ids.ValueKind==JsonValueKind.Object&&ids.TryGetProperty("codex",out var selected))limits=selected;
            var quotas=new List<Quota>();
            foreach(string name in new[]{"primary","secondary"}){
                if(!limits.TryGetProperty(name,out var q)||q.ValueKind!=JsonValueKind.Object)continue;
                int minutes=q.GetProperty("windowDurationMins").GetInt32();
                if(minutes is 300 or 10080)quotas.Add(Limit(minutes,q.GetProperty("usedPercent").GetInt32(),q.GetProperty("resetsAt").GetInt64()));
            }
            return quotas.OrderBy(q=>q.period).ToArray();
        }finally{
            try{p.StandardInput.Close();}catch(IOException){}
            if(!p.WaitForExit(1000))try{p.Kill(true);p.WaitForExit(2000);}catch(InvalidOperationException){}
        }
    }
}
