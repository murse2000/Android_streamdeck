using System.Collections.Concurrent;
namespace FlowDeck;
internal sealed partial class Bridge {
    readonly ConcurrentDictionary<string,bool> lights=new();
    readonly ConcurrentDictionary<string,long> timers=new();
    CancellationTokenSource? sequence;
    long revision;
    public void CancelSequence(){
        try{Volatile.Read(ref sequence)?.Cancel();}catch(ObjectDisposedException){}
    }
    void StartSequence(Commands cmd,Pad pad,CancellationToken session,Action done){
        var source=CancellationTokenSource.CreateLinkedTokenSource(session);
        if(Interlocked.CompareExchange(ref sequence,source,null)!=null){source.Dispose();throw new Exception("매크로 실행 중 · 중지 후 다시 실행하세요.");}
        _=Task.Run(async ()=>{
            try{
                await Flow.Run(pad.Value,s=>Flow.Match(DesktopWindows.List(),s),
                    (op,arg)=>cmd.Run(op,arg,source.Token,true),msg=>Trace(pad.Name+" · "+msg),source.Token);
                source.Token.ThrowIfCancellationRequested();done();dash.Messages.Enqueue(pad.Name+" 완료");
            }catch(OperationCanceledException){Trace("매크로 중지");}catch(Exception e){Trace("매크로 실패 · "+e.Message);dash.Messages.Enqueue("매크로 실패 · "+e.Message);}
            finally{Interlocked.CompareExchange(ref sequence,null,source);source.Dispose();}
        });
    }
    static int Duration(Pad p)=>p.Kind=="timer"&&int.TryParse(p.Value,out var n)?Math.Clamp(n,1,86400):60;
    Dictionary<string,int> Clocks(Pad[] keys){
        Dictionary<string,int> result=new();
        foreach(var (id,end) in timers){
            int seconds=(int)Math.Max(0,(end-Environment.TickCount64+999)/1000);
            if(seconds==0&&((ICollection<KeyValuePair<string,long>>)timers).Remove(new(id,end))){
                dash.Messages.Enqueue((Ui(()=>Lookup(id)?.Name)??"타이머")+" 종료");
            }
            if(keys.Any(k=>k.Id==id))result[id]=seconds;
        }
        return result;
    }
    bool Edit(string action,string raw){
        if(Locked||raw.Length>2048)throw new Exception("편집할 수 없습니다.");
        using var doc=JsonDocument.Parse(raw);
        var m=doc.RootElement;
        string Str(string name)=>m.GetProperty(name).GetString()??"";
        var page=Current();
        if(Str("page")!=page.Id||m.GetProperty("revision").GetInt64()!=revision)throw new Exception("배치가 변경되었습니다. 다시 열어 주세요.");
        var id=Str("id");
        var next=PageSizes.Clone(page);
        if(action=="place"){
            if(!next.Place(id,m.GetProperty("x").GetDouble(),m.GetProperty("y").GetDouble()))throw new Exception("이동 불가");
        }else{
            var name=Str("name").Trim();var tone=Str("tone");var icon=Str("icon");
            int side=m.GetProperty("side").GetInt32(),align=m.GetProperty("align").GetInt32();
            if(name.Length is <1 or >30||name.Any(char.IsControl)||side is <0 or >2||align is <0 or >2||
                tone is not ("blue" or "mint" or "slate" or "amber" or "rose" or "violet")||
                !System.Text.RegularExpressions.Regex.IsMatch(icon,@"^[a-zA-Z0-9_-]{1,32}$"))throw new Exception("버튼 설정을 확인하세요.");
            var i=next.Keys.FindIndex(t=>t.Id==id);
            var k=i>=0?next.Keys[i]:id==""?new Pad(name,Str("kind"),Str("value")):throw new Exception("버튼이 변경되었습니다.");
            if(i<0){
                bool allowed=k.Kind switch{
                    "transport"=>k.Value is "toggle" or "next" or "prev" or "mute" or "up" or "down",
                    "key"=>k.Value is "Ctrl+C" or "Ctrl+V" or "Ctrl+S" or "Ctrl+Z",
                    "mic" or "volume" or "media" or "timer" or "cancel" or "agents" or "stats" or "mixer"=>k.Value=="",
                    _=>false};
                if(!allowed)throw new Exception("PC에서 등록해야 하는 동작입니다.");
            }
            if(k.Kind=="timer")k=k with{Value=Math.Clamp(m.GetProperty("seconds").GetInt32(),1,86400).ToString()};
            k=k with{Name=name,Tone=tone,Side=side,Align=align,Icon=icon,Image=k.Icon==icon?k.Image:""};
            if(i>=0)next.Keys[i]=k;
            else if(next.Add(k)==null)throw new Exception("빈칸이 없습니다.");
        }
        var old=page.Keys;page.Keys=next.Keys;
        try{data.Save();}catch{page.Keys=old;throw;}
        Apply();Moved?.Invoke();return true;
    }
}
