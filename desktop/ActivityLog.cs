namespace FlowDeck;

internal sealed record WorkEvent(string agent,string project,string state,long at,long since);
internal sealed record Reading(long at,long usage);
internal sealed class ActivityLog {
    public List<WorkEvent> Events {get;set;}=[];
    public Dictionary<string,Reading> Last {get;set;}=[];
    public Dictionary<string,long> Counts {get;set;}=[];
    public Dictionary<string,string> Status {get;set;}=[];
    public static string FileName=>Path.Combine(Studio.Root,"activity.json");
    public static ActivityLog Load(){
        try{return JsonSerializer.Deserialize<ActivityLog>(File.ReadAllText(FileName))??new();}catch{return new();}
    }
    public void Sample(JobInfo[] jobs,bool persist=true){
        bool changed=false;
        long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        foreach(var j in jobs){
            var key=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(j.InternalId)));
            var prior=Last.GetValueOrDefault(key);
            if(prior!=null&&prior.at==j.at&&prior.usage==j.Counter&&Status.GetValueOrDefault(key)==j.state)continue;
            if(prior!=null&&j.at<prior.at)continue;
            changed=true;
            if(Status.GetValueOrDefault(key)!=j.state||prior==null||j.since>prior.at){
                if(j.since>0&&(prior==null||j.since>prior.at)&&j.state!="작업 중")Events.Add(new(j.agent,j.project,"시작",j.since,j.since));
                Events.Add(new(j.agent,j.project,j.state,j.state=="응답 지연"?now:j.at,j.since));
            }
            long diff=prior==null?0:j.unit=="응답"?(j.at>prior.at?j.Counter:0):Math.Max(0,j.Counter-prior.usage);
            if(diff>0){
                string date=DateTimeOffset.FromUnixTimeSeconds(j.at).LocalDateTime.ToString("yyyy-MM-dd");
                string name=j.agent+"|"+date;Counts[name]=Counts.GetValueOrDefault(name)+diff;
            }
            Last[key]=new(j.at,j.Counter>0?j.Counter:prior?.usage??0);Status[key]=j.state;
        }
        if(!changed)return;
        Events=Events.OrderByDescending(x=>x.at).Take(300).ToList();
        foreach(var key in Last.OrderByDescending(k=>k.Value.at).Skip(500).Select(k=>k.Key).ToArray()){Last.Remove(key);Status.Remove(key);}
        string cutoff=DateTime.Today.AddDays(-90).ToString("yyyy-MM-dd");
        foreach(var key in Counts.Keys.Where(k=>string.CompareOrdinal(k.Split('|').Last(),cutoff)<0).ToArray())Counts.Remove(key);
        if(persist)try{FlowDeckStore.WriteAtomic(FileName,JsonSerializer.Serialize(this));}catch(IOException){}
    }
    public long Estimate(JobInfo job){
        if(job.state!="작업 중"||job.since<=0)return 0;
        var times=Events.Where(e=>e.agent==job.agent&&e.project==job.project&&e.state=="완료"&&e.since>0&&e.at-e.since is >0 and <=86400)
            .Select(e=>e.at-e.since).Order().ToArray();
        if(times.Length<3)return 0;
        var at=job.since+times[times.Length/2];
        return at>DateTimeOffset.UtcNow.ToUnixTimeSeconds()?at:0;
    }
    public object Snapshot(JobInfo[]? jobs=null)=>new{events=Events.ToArray(),
        estimates=(jobs??[]).Where(j=>j.state=="작업 중").ToDictionary(j=>j.key,Estimate),counts=Counts.Select(k=>new{agent=k.Key.Split('|')[0],day=k.Key.Split('|')[1],tokens=k.Value}).ToArray()};
}
