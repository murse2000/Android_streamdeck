namespace FlowDeck;

internal static class Flow {
    internal static bool Match(LiveWindow[] windows,string arg){
        var name=arg.TrimStart('!',' ');
        return arg.StartsWith('!')!=windows.Any(w=>string.Equals(Path.GetFileName(w.Slot.File),name,StringComparison.OrdinalIgnoreCase)||
            string.Equals(w.Slot.File,name,StringComparison.OrdinalIgnoreCase)||(!name.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)&&w.Title.Contains(name,StringComparison.OrdinalIgnoreCase)));
    }
    internal record Step(string Op,string Arg,int Jump=-1);
    internal static Step[] Parse(string source){
        var lines=source.Split('\n',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
        if(lines.Length is <1 or >64)throw new Exception("1~64단계를 지정하세요.");
        var list=new List<Step>();var blocks=new Stack<int>();
        foreach(var line in lines){
            int i=list.Count;var a=line.Split(' ',2,StringSplitOptions.TrimEntries);
            var s=new Step(a[0],a.ElementAtOrDefault(1)??"");list.Add(s);
            Exception Error()=>new Exception($"{i+1}단계 · 구문을 확인하세요.");
            switch(s.Op){
                case "if":case "repeat":
                    if(blocks.Count>=6||s.Op=="repeat"&&(!int.TryParse(s.Arg,out int times)||times is <1 or >50))throw Error();
                    blocks.Push(i);break;
                case "else":
                    if(s.Arg!=""||!blocks.TryPop(out int start)||list[start].Op!="if")throw Error();
                    list[start]=list[start] with{Jump=i+1};blocks.Push(i);break;
                case "end":
                    if(s.Arg!=""||!blocks.TryPop(out var n))throw Error();
                    list[n]=list[n] with{Jump=i+1};
                    if(list[n].Op=="repeat")list[i]=s with{Jump=n};break;
                case "breakif":if(!blocks.Any(x=>list[x].Op=="repeat"))throw Error();break;
                case "waitwindow":case "launch":case "url":case "path":case "text":case "prompt":case "click":case "caps":
                case "key":case "transport":case "mic":case "volume":case "window":case "ssh":case "adb":
                case "folder":case "profile":case "settings":case "wait":break;
                default:throw Error();
            }
            if((s.Op is "waitwindow" or "if" or "breakif")&&s.Arg.TrimStart('!',' ').Length==0)throw Error();
        }
        if(blocks.Count>0)throw new Exception($"{blocks.Peek()+1}단계 · end가 필요합니다.");
        return list.ToArray();
    }
    public static async Task Run(string script,Func<string,bool> match,Func<string,string,Task> run,Action<string> log,CancellationToken ct){
        var steps=Parse(script);var loops=new Stack<(int index,int left)>();int budget=512;
        for(int i=0;i<steps.Length;){
            ct.ThrowIfCancellationRequested();
            var s=steps[i];int n=i++;string title=$"{i}/{steps.Length} · {s.Op}";
            try{
                if(--budget<0)throw new Exception("실행 한도 512단계 초과");
                switch(s.Op){
                    case "if":if(!match(s.Arg)){i=s.Jump;title+=" · 거짓";}else title+=" · 참";break;
                    case "else":i=s.Jump;break;
                    case "repeat":loops.Push((n,int.Parse(s.Arg)));break;
                    case "end" when s.Jump>=0:
                        var loop=loops.Pop();if(loop.left>1){loops.Push((loop.index,loop.left-1));i=loop.index+1;}break;
                    case "end":break;
                    case "breakif":if(match(s.Arg)){i=steps[loops.Pop().index].Jump;title+=" · 반복 종료";}break;
                    case "waitwindow":
                        var watch=Stopwatch.StartNew();
                        while(!match(s.Arg)){
                            if(watch.Elapsed.TotalSeconds>=30)throw new Exception("창 대기 시간 초과");
                            await Task.Delay(250,ct);
                        }break;
                    default:await run(s.Op,s.Arg);break;
                }
                log(title+" · 성공");
            }catch(OperationCanceledException){log(title+" · 취소");throw;}
            catch(Exception e){log(title+" · 실패");throw new Exception(title+" · "+e.Message);}
        }
    }
}
