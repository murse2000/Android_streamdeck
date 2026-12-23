using System.Windows;
using System.Windows.Controls;
namespace FlowDeck;
internal sealed partial class Bridge {
    readonly Dictionary<string,(long at,int left,long reset)> samples=[];
    string[] Forecast(){
        List<string> lines=[];long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        foreach(var service in Usage.Snapshot)foreach(var q in service.limits){
            if(q.remaining is not int left||left<=0)continue;
            string name=service.name+" "+q.period;
            if(!samples.TryGetValue(name,out var s)||s.reset!=q.resetAt||s.left<left||now-s.at>21600){samples[name]=(now,left,q.resetAt);continue;}
            if(s.left==left||now-s.at<60)continue;
            long seconds=left*(now-s.at)/(s.left-left);
            if(now+seconds<q.resetAt)lines.Add(name+" · "+DateTimeOffset.FromUnixTimeSeconds(now+seconds).LocalDateTime.ToString("MM/dd HH:mm")+" 소진 예상");
        }
        return lines.ToArray();
    }
    static bool CanCycle(Pad t)=>t.Kind is "key" or "launch" or "transport" or "macro" or "timer" or "text" or "url" or "path" or "mic" or "profile";
    public static bool Eligible(Pad t)=>CanCycle(t);
    object? Dynamic(Pad k){
        var folder=k.Kind=="folder"?data.Pages.FirstOrDefault(p=>p.Id==k.Value):null;
        var choices=k.Kind=="cycle"?(k.Cycle??[]).Select(Lookup).OfType<Pad>().Where(CanCycle).Take(8):null;
        var preview=DesignPreview?.Id==k.Id?DesignPreview:k;
        return new{radius=preview.Radius,shade=preview.Shade,speed=preview.Speed,guard=k.Guard,onIcon=k.OnIcon,badge=k.Badge,folder=folder?.Keys.Take(4).Select(t=>t.Icon).ToArray(),count=folder?.Keys.Count,
            choices=choices?.Select(t=>new{id=t.Id,name=t.Name,icon=t.Icon}).ToArray()};
    }
    async Task<string> FocusAgent(string value,CancellationToken ct){
        var a=value.Split('|',3);
        if(Locked||a.Length<2||!Ui(()=>Current().Keys.Any(k=>!k.Guard&&k.Id==a[0]&&k.Kind=="agents")))throw new Exception("에이전트 카드 확인");
        var app=a[1] switch{"Codex"=>"codex","OpenCode"=>"opencode","Claude Code"=>"claude",_=>throw new Exception("앱 확인")};
        var windows=DesktopWindows.List().Where(w=>string.Equals(Path.GetFileNameWithoutExtension(w.Slot.File),app,StringComparison.OrdinalIgnoreCase)).ToArray();
        string project=a.Length==3?a[2]:"";
        var choices=windows.Length<=1?windows:windows.Where(w=>project!=""&&w.Title.Contains(project,StringComparison.OrdinalIgnoreCase)).ToArray();
        if(choices.Length!=1)throw new Exception("전용 앱 창을 하나로 특정할 수 없습니다.");
        await DesktopWindows.Control(choices[0],"open",ct);
        return "";
    }
}
internal sealed partial class Shell {
    void DynamicPage(){
        var p=new Page{Name="다이내믹",Style=new(Theme:2,Gap:11,Glass:20)};
        for(int n=2;data.Pages.Any(x=>x.Name==p.Name);n++)p.Name="다이내믹 "+n;
        var folder=data.Pages.FirstOrDefault(x=>x.Folder);
        p.Add(new Pad("AI 에이전트","agents","","star",W:3,H:2,Tone:"violet",Badge:"jobs"));
        p.Add(new Pad("다이얼","dial","","volume",W:2,H:2,Tone:"blue"));
        if(folder!=null)p.Add(new Pad(folder.Name,"folder",folder.Id,"folder",Tone:"amber",Badge:"folder"));
        else p.Add(new Pad("마이크","mic","","mic",Tone:"rose",OnIcon:"music"));
        p.Add(new Pad("잠금 예시","timer","30","timer",Guard:true));
        p.Add(new Pad("화면 밝기","light","","star",W:2,Tone:"amber"));
        var targets=new[]{p.Add(new Pad("1분","timer","60","timer",OnIcon:"play",Tone:"mint"))!,
            p.Add(new Pad("5분","timer","300","timer",OnIcon:"play",Tone:"mint"))!};
        p.Add(new Pad("타이머 선택","cycle","","timer",W:2,Cycle:targets.Select(t=>t.Id).ToArray()));
        page=p;data.Pages.Add(p);data.Active=p.Id;chosen=p.Keys[^1].Id;Commit();Refresh();server.Apply(p.Id);
    }
    void DynamicSettings(Pad k){
        Label(props,k.Name);
        var guard=new CheckBox{Content="실행 잠금",IsChecked=k.Guard,Margin=new Thickness(3,10,3,5)};
        guard.Click+=(_,_)=>Batch(t=>t with{Guard=guard.IsChecked==true});
        props.Children.Add(guard);
        Label(props,"숫자 배지");
        string[] modes=["","folder","jobs","alerts","running"];
        var badge=Pick(["없음","폴더 버튼 수","AI 작업 수","승인 대기 · 오류","실행 중인 앱 수"],Array.IndexOf(modes,k.Badge));
        props.Children.Add(badge);badge.SelectionChanged+=(_,_)=>Batch(t=>t with{Badge=modes[badge.SelectedIndex]});
        Label(props,"활성 상태 아이콘");
        string[] icons=["","play","star","timer","mic","music","code","volume","shot","cancel"];
        var active=Pick(["기본","재생","별","타이머","마이크","음악","코드","볼륨","화면","중지"],Array.IndexOf(icons,k.OnIcon));
        props.Children.Add(active);active.SelectionChanged+=(_,_)=>Batch(t=>t with{OnIcon=icons[active.SelectedIndex]});
    }
    void CycleOptions(Pad k){
        var choices=data.Pages.SelectMany(p=>p.Keys.Where(Bridge.Eligible).Select(t=>(t.Id,label:p.Name+" · "+t.Name))).ToArray();
        var ids=(k.Cycle??[]).Where(id=>choices.Any(c=>c.Id==id)).ToList();
        Label(props,"좌우로 넘길 버튼 · 최대 8개");
        if(choices.Length==0){Label(props,"먼저 실행 버튼을 등록하세요.");return;}
        var select=Pick(choices.Select(c=>c.label),0);props.Children.Add(select);
        props.Children.Add(Btn("선택한 버튼 추가",()=>{
            var id=choices[select.SelectedIndex].Id;
            if(ids.Count<8&&!ids.Contains(id))Replace(Current! with{Cycle=[..ids,id]});
        }));
        foreach(var id in ids)props.Children.Add(Btn("×  "+choices.First(c=>c.Id==id).label,()=>Replace(Current! with{Cycle=ids.Where(s=>s!=id).ToArray()})));
    }
}
