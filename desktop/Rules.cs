using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Security.Cryptography;
namespace FlowDeck;

public record AutoRule(string Id,string Hash,string Days,string Time,string Window){
    public static string Fingerprint(string value)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    public bool Due(DateTime now)=>Days.Contains("일월화수목금토"[(int)now.DayOfWeek])&&now.ToString("HH:mm",System.Globalization.CultureInfo.InvariantCulture)==Time;
}
internal sealed partial class Bridge {
    readonly Dictionary<Guid,long> received=new();
    internal bool Remember(Guid session,long id){
        lock(received){
            if(id<=received.GetValueOrDefault(session))return false;
            if(received.Count>=64&&!received.ContainsKey(session))received.Remove(received.Keys.First());
            received[session]=id;return true;
        }
    }
    readonly Queue<string> journal=new();
    public volatile string Route="대기";
    public volatile int Ping;
    public int Duplicates;
    void Trace(string line){lock(journal){journal.Enqueue(DateTime.Now.ToString("HH:mm:ss")+"   "+line);while(journal.Count>200)journal.Dequeue();}}
    public string[] Recent(){lock(journal)return journal.Reverse().ToArray();}
    public void Scheduled(Pad k){
        if(Locked||k.Guard||k.Kind!="macro")return;
        try{StartSequence(new Commands(data,Select),k,CancellationToken.None,()=>Trace(k.Name+" · 완료"));Trace(k.Name+" · 자동 실행");}
        catch(Exception e){Trace(e.Message);}
    }
}
internal sealed partial class Shell {
    readonly Dictionary<AutoRule,bool> appeared=new();
    bool scanning;
    async Task ScanRules(){
        if(scanning||data.Rules.Count==0)return;
        if(server.Locked){appeared.Clear();return;}
        scanning=true;
        try{
            var windows=data.Rules.Any(r=>r.Window!="")?await Task.Run(DesktopWindows.List):Array.Empty<LiveWindow>();
            if(server.Locked)return;
            var now=DateTime.Now;
            foreach(var rule in data.Rules){
                var k=data.Pages.SelectMany(x=>x.Keys).FirstOrDefault(t=>t.Id==rule.Id);
                if(k==null||k.Guard||k.Kind!="macro"||rule.Hash!=AutoRule.Fingerprint(k.Value))continue;
                if(rule.Window!=""){
                    bool seen=Flow.Match(windows,rule.Window);
                    bool run=seen&&appeared.TryGetValue(rule,out var prior)&&!prior;
                    appeared[rule]=seen;if(!run)continue;
                }else{
                    if(!rule.Due(now))continue;
                    string stamp=now.ToString("yyyyMMddHHmm");
                    if(data.LastRun.GetValueOrDefault(rule.Id)==stamp)continue;
                    data.LastRun[rule.Id]=stamp;data.Save();
                }
                server.Scheduled(k);
            }
        }catch(Exception e){Note("자동화 확인 · "+e.Message);}finally{scanning=false;}
    }
    void RulesPanel(){
        var w=Popup("자동 실행",570,550);var box=new StackPanel{Margin=new Thickness(20)};w.Content=Scroll(box);
        var all=data.Pages.SelectMany(p=>p.Keys.Where(k=>k.Kind=="macro").Select(k=>(title:p.Name+" · "+k.Name,k))).ToArray();
        Label(box,"매크로를 편집하면 기존 예약이 멈춥니다. 다시 등록하세요.");
        var pick=Pick(all.Select(a=>a.title),Math.Max(0,Array.FindIndex(all,a=>a.k.Id==chosen)));
        if(all.Length>0)box.Children.Add(pick);else Label(box,"먼저 매크로 버튼을 추가하세요.");
        var mode=Pick(["요일과 시간","창이 나타날 때"],0);box.Children.Add(mode);
        var time=Field("09:00");var days=Field("월화수목금");var win=Field("notepad.exe");
        var dayPanel=new StackPanel();Label(dayPanel,"24시간 표기   ·   실행 요일");dayPanel.Children.Add(time);dayPanel.Children.Add(days);
        var windowPanel=new StackPanel{Visibility=Visibility.Collapsed};Label(windowPanel,"프로그램.exe 또는 창 제목 일부");windowPanel.Children.Add(win);
        box.Children.Add(dayPanel);box.Children.Add(windowPanel);
        mode.SelectionChanged+=(_,_)=>{dayPanel.Visibility=mode.SelectedIndex==0?Visibility.Visible:Visibility.Collapsed;windowPanel.Visibility=mode.SelectedIndex==1?Visibility.Visible:Visibility.Collapsed;};
        var records=new StackPanel();
        void Draw(){
            records.Children.Clear();foreach(var r in data.Rules){
                var entry=all.FirstOrDefault(a=>a.k.Id==r.Id);
                var label=(entry.k==null||entry.k.Guard||AutoRule.Fingerprint(entry.k.Value)!=r.Hash?"[정지] ":"")+(entry.title??"삭제된 버튼");
                var title=Txt(label+"   ·   "+(r.Window!=""?r.Window:r.Days+" "+r.Time));title.Width=370;
                records.Children.Add(Row(title,Btn("삭제",()=>{data.Rules.Remove(r);appeared.Remove(r);data.Save();Draw();})));
            }
        }
        if(all.Length>0)box.Children.Add(Btn("이 버튼의 자동 실행 등록 · 교체",()=>{
            if(pick.SelectedIndex<0)return;
            var k=all[pick.SelectedIndex].k;bool byTime=mode.SelectedIndex==0;
            if(k.Guard|| (byTime? !TimeOnly.TryParseExact(time.Text,"HH:mm",System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None,out _)||days.Text==""||days.Text.Any(c=>!"월화수목금토일".Contains(c)):string.IsNullOrWhiteSpace(win.Text)||win.Text.Trim().StartsWith('!'))){MessageBox.Show(w,"버튼 잠금과 실행 조건을 확인하세요.");return;}
            try{Flow.Parse(k.Value);}catch(Exception ex){MessageBox.Show(w,ex.Message);return;}
            if(MessageBox.Show(w,"태블릿 연결 없이도 현재 창에 입력될 수 있습니다. 이 매크로를 등록할까요?\n"+k.Value,"자동 실행",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
            var rule=new AutoRule(k.Id,AutoRule.Fingerprint(k.Value),byTime?days.Text:"",byTime?time.Text:"",byTime?"":win.Text.Trim());
            data.Rules.RemoveAll(r=>r.Id==k.Id);data.Rules.Add(rule);appeared.Remove(rule);data.Save();Draw();
        },true));
        box.Children.Add(records);Draw();w.ShowDialog();
    }
    void Health(){
        var w=Popup("연결 진단 · 실행 기록",660,535);var g=GridOf("*","48,42,*,50");w.Content=g;g.Margin=new Thickness(16);
        var title=Txt("",17,Ink,true);var stat=Txt("",13,Sub);var list=new ListBox{Foreground=Ink,Background=White,BorderBrush=Line,Padding=new Thickness(6)};
        Put(g,title);Put(g,stat,0,1);Put(g,list,0,2);Put(g,Row(Btn("매크로 중지",server.CancelSequence),Btn("닫기",w.Close)),0,3);
        string[] last=[];
        void Draw(){
            title.Text=server.Status+"   ·   "+(server.Status=="연결됨"?server.Route+"   "+(server.Ping>0?server.Ping+" ms 왕복":"측정 중"):"연결을 기다리는 중");
            using var process=Process.GetCurrentProcess();
            stat.Text=$"중복 차단 {server.Duplicates}건     메모리 {process.WorkingSet64/1048576} MB     최근 200건 · 앱 종료 시 삭제";
            var rows=server.Recent();if(!last.SequenceEqual(rows)){list.ItemsSource=rows;last=rows;}
        }
        var t=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};t.Tick+=(_,_)=>Draw();w.Closed+=(_,_)=>t.Stop();Draw();t.Start();w.Show();
    }
}
