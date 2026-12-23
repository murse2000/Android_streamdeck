using System.Collections.Concurrent;
namespace FlowDeck;

internal record JobInfo(string agent,string project,string state,long at,long since,long tokens,string unit,
    [property:System.Text.Json.Serialization.JsonIgnore]string InternalId){
    [System.Text.Json.Serialization.JsonIgnore]public long Counter {get;init;}
    static readonly byte[] sessionKey=System.Security.Cryptography.RandomNumberGenerator.GetBytes(32);
    public string key {get;}=Convert.ToHexString(System.Security.Cryptography.HMACSHA256.HashData(sessionKey,Encoding.UTF8.GetBytes(InternalId)))[..32];
}
internal static class AgentStatus {
    static readonly string Home=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    static bool Running(string app){
        var list=Process.GetProcessesByName(app);
        foreach(var p in list)p.Dispose();return list.Length>0;
    }
    static string Folder(string path)=>Path.GetFileName(path.TrimEnd('/','\\')) is {Length:>0} n?n[..Math.Min(n.Length,42)]:"로컬";
    static long Now=>DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    static string State(string s,long at,bool running)=>s is "작업 중" or "승인 대기"&&!running?"상태 미확인":s=="작업 중"&&Now-at>900?"응답 지연":s;
    static JsonElement Field(JsonElement e,string name)=>e.ValueKind==JsonValueKind.Object&&e.TryGetProperty(name,out var v)?v:default;
    static string Text(JsonElement e,string name)=>Field(e,name) is {ValueKind:JsonValueKind.String} v?v.GetString()??"":"";
    static long Number(JsonElement e,string name)=>Field(e,name) is {ValueKind:JsonValueKind.Number} v&&v.TryGetInt64(out long n)?n:0;
    static readonly ConcurrentDictionary<string,(long len,JobInfo? job)> cache=new();
    static JobInfo? FileJob(FileInfo f,bool claude){
        if(cache.TryGetValue(f.FullName,out var last)&&last.len==f.Length)return last.job;
        using var file=new FileStream(f.FullName,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
        long length=file.Length;
        string folder="",state="",unit=claude?"응답":"세션";
        long at=0,since=0,tokens=0,baseline=0;
        string turn="";
        int size=(int)Math.Min(length,2097152);
        using var lease=System.Buffers.MemoryPool<byte>.Shared.Rent(Math.Max(size,1));
        var bytes=lease.Memory[..size];
        try{
        if(!claude){
            var head=bytes[..Math.Min(size,262144)];file.ReadExactly(head.Span);
            int end=head.Span.IndexOf((byte)10);
            if(end>0)try{using var first=JsonDocument.Parse(head[..end]);folder=Text(Field(first.RootElement,"payload"),"cwd");}catch(JsonException){}
        }
        file.Position=length-size;file.ReadExactly(bytes.Span);
        ReadOnlyMemory<byte> remaining=bytes;
        while(!remaining.IsEmpty){
            int end=remaining.Span.IndexOf((byte)10);
            var line=end<0?remaining:remaining[..end];
            remaining=end<0?default:remaining[(end+1)..];
            if(line.Length is 0 or >131072||!claude&&line.Span.IndexOf("\"event_msg\""u8)<0)continue;
            try{
                using var d=JsonDocument.Parse(line);var root=d.RootElement;
                if(!DateTimeOffset.TryParse(Text(root,"timestamp"),out var stamp))continue;
                long t=stamp.ToUnixTimeSeconds();string kind=Text(root,"type");
                if(claude){
                    if(Text(root,"cwd")!="")folder=Text(root,"cwd");
                    var msg=Field(root,"message");
                    if(kind=="user"){if(state!="작업 중")since=t;state="작업 중";}
                    else if(kind=="assistant"){
                        var usage=Field(msg,"usage");tokens=Number(usage,"input_tokens")+Number(usage,"output_tokens");
                        state=Text(msg,"stop_reason") is "end_turn" or "stop_sequence"?"완료":"작업 중";
                    }else if(kind=="permission_request")state="승인 대기";
                    else if(kind=="error")state="오류";else continue;
                }else{
                    if(kind!="event_msg")continue;
                    var p=Field(root,"payload");kind=Text(p,"type");
                    if(kind=="token_count"){
                        var info=Field(p,"info");long total=Number(Field(info,"total_token_usage"),"total_tokens");
                        if(total>0)tokens=total;continue;
                    }
                    switch(kind){
                        case "task_started":case "turn_started":since=t;state="작업 중";baseline=tokens;turn=Text(p,"turn_id");break;
                        case "item_completed":case "agent_message":case "exec_command_end":
                            if(state!="작업 중"&&state!="승인 대기"&&turn!=Text(p,"turn_id")){since=0;baseline=0;}
                            state="작업 중";break;
                        case "exec_approval_request":case "apply_patch_approval_request":case "request_permissions":state="승인 대기";break;
                        case "task_complete":case "turn_complete":
                            state="완료";if(Number(p,"duration_ms")>0)since=t-Number(p,"duration_ms")/1000;break;
                        case "turn_aborted":state="중단";break;
                        case "error":state="오류";break;
                        default:continue;
                    }
                }
                at=t;
            }catch(JsonException){}
        }
        }finally{bytes.Span.Clear();}
        var counter=tokens;
        if(!claude&&baseline>0&&tokens==baseline)tokens=0;
        if(!claude&&baseline>0&&tokens>baseline){tokens-=baseline;unit="작업";}
        if(since==0&&last.job?.state=="작업 중"&&state=="작업 중")since=last.job.since;
        var job=at==0?null:new JobInfo(claude?"Claude Code":"Codex",Folder(folder),state,at,since,tokens,unit,f.FullName){Counter=counter};
        if(cache.Count>64)cache.Clear();cache[f.FullName]=(length,job);return job;
    }
    static void Logs(bool claude,List<JobInfo> result){
        string root=claude?Path.Combine(Home,".claude","projects"):Path.Combine(Environment.GetEnvironmentVariable("CODEX_HOME")??Path.Combine(Home,".codex"),"sessions");
        if(!Directory.Exists(root))return;
        bool running=Running(claude?"claude":"codex");
        var files=new DirectoryInfo(root).EnumerateFiles("*.jsonl",new EnumerationOptions{RecurseSubdirectories=true,IgnoreInaccessible=true,MaxRecursionDepth=3,AttributesToSkip=FileAttributes.ReparsePoint})
            .Where(f=>!claude||f.Directory?.Parent?.FullName==root).OrderByDescending(f=>f.LastWriteTimeUtc).Take(10);
        foreach(var f in files)try{if(FileJob(f,claude) is {} j)result.Add(j with{state=State(j.state,j.at,running)});}catch{}
    }
    const string Sql="winsqlite3.dll";
    [DllImport(Sql)]static extern int sqlite3_open_v2([MarshalAs(UnmanagedType.LPUTF8Str)]string path,out nint db,int flags,nint vfs);
    [DllImport(Sql)]static extern int sqlite3_prepare_v2(nint db,[MarshalAs(UnmanagedType.LPUTF8Str)]string query,int n,out nint stmt,nint tail);
    [DllImport(Sql)]static extern int sqlite3_step(nint stmt);
    [DllImport(Sql)]static extern long sqlite3_column_int64(nint stmt,int i);
    [DllImport(Sql)]static extern nint sqlite3_column_text(nint stmt,int i);
    [DllImport(Sql)]static extern int sqlite3_finalize(nint stmt);
    [DllImport(Sql)]static extern int sqlite3_close(nint db);

    static void OpenCode(List<JobInfo> jobs){
        var path=Path.Combine(Home,".local","share","opencode","opencode.db");
        if(!File.Exists(path))return;
        var running=Running("opencode");
        int rc=sqlite3_open_v2(path,out var db,1,0);
        try{
            if(rc!=0)return;
            const string query="""
                SELECT s.id,s.directory,m.time_updated,json_extract(m.data,'$.role'),json_extract(m.data,'$.finish'),
                json_extract(m.data,'$.error.name'),s.tokens_input+s.tokens_output,
                (SELECT MAX(time_created) FROM message WHERE session_id=s.id AND json_extract(data,'$.role')='user')
                FROM (SELECT * FROM session WHERE time_archived IS NULL ORDER BY time_updated DESC LIMIT 10) s
                JOIN message m ON m.id=(SELECT id FROM message WHERE session_id=s.id ORDER BY time_created DESC LIMIT 1)
                """;
            if(sqlite3_prepare_v2(db,query,-1,out var stmt,0)!=0)return;
            try{
                string Col(int i)=>Marshal.PtrToStringUTF8(sqlite3_column_text(stmt,i))??"";
                while(sqlite3_step(stmt)==100){
                    long t=sqlite3_column_int64(stmt,2)/1000;
                    string s=Col(5)!=""?"오류":Col(3)=="user"||Col(4) is "" or "tool-calls"?"작업 중":"완료";
                    jobs.Add(new("OpenCode",Folder(Col(1)),State(s,t,running),t,sqlite3_column_int64(stmt,7)/1000,sqlite3_column_int64(stmt,6),"세션",Col(0)){Counter=sqlite3_column_int64(stmt,6)});
                }
            }finally{sqlite3_finalize(stmt);}
        }finally{if(db!=0)sqlite3_close(db);}
    }
    public static JobInfo[] Jobs(){
        List<JobInfo> jobs=[];
        try{Logs(false,jobs);}catch{}try{Logs(true,jobs);}catch{}try{OpenCode(jobs);}catch{}
        return jobs.OrderByDescending(j=>j.state=="승인 대기"?3:j.state=="작업 중"?2:0).ThenByDescending(j=>j.at).ToArray();
    }
    public static string Read()=>Summary(Jobs());
    public static string Summary(JobInfo[] jobs)=>string.Join("\n",new[]{"Codex","Claude Code","OpenCode"}.Select(name=>{
        var list=jobs.Where(j=>j.agent==name).ToArray();var job=list.FirstOrDefault();
        int n=list.Count(j=>j.state is "작업 중" or "승인 대기");
        return name+"     "+(job==null?"기록 없음":job.state+(n>1?" × "+n:"")+"  ·  "+DateTimeOffset.FromUnixTimeSeconds(job.at).ToLocalTime().ToString(Now-job.at>86400?"MM/dd HH:mm":"HH:mm"));
    }));
}
