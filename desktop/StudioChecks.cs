namespace FlowDeck;

internal sealed partial class Bridge {
    // Only called from the isolated --qa editor check. All commands below are timers or waits.
    internal static async Task VerifyStudio(){
        if(!Environment.GetCommandLineArgs().Contains("--qa"))throw new InvalidOperationException();
        var snapshot=File.ReadAllText(Studio.DataFile);
        var p=new Page{Style=new(Free:true,Theme:2,Motion:true)};
        var studio=new Studio{Pages=[p],Active=p.Id};
        var b=new Bridge(studio);
        var timer=p.Add(new Pad("clock","timer","10"))!;
        var stop=p.Add(new Pad("cancel","cancel",""))!;
        var macro=p.Add(new Pad("macro","macro","wait 30000",Extra:new(Left:timer.Id,Link:timer.Id)))!;
        var self=p.Add(new Pad("app","launch",Environment.ProcessPath!))!;
        var branch=p.Add(new Pad("conditional","macro","wait 10",Extra:new(When:self.Id,Then:timer.Id)))!;
        var cmd=new Commands(studio,_=>{});
        Task<string> Press(string id,string action="run")=>b.Execute(cmd,action,id,CancellationToken.None);
        void Check(bool ok,string name){if(!ok)throw new InvalidDataException(name);}
        try{
            await Press(macro.Id,"left");
            Check(b.Clocks([timer]).ContainsKey(timer.Id)&&b.lights[timer.Id],"swipe, timer or link");
            await Press(branch.Id);
            Check(!b.Clocks([timer]).ContainsKey(timer.Id),"conditional action");
            await Press(macro.Id);
            Check(b.sequence!=null,"macro not started");
            await Press(stop.Id);
            for(int i=0;i<20&&b.sequence!=null;i++)await Task.Delay(25);
            Check(b.sequence==null&&b.lights[timer.Id],"macro cancellation");
            var cycle=p.Add(new Pad("multi","cycle","",Cycle:[timer.Id]))!;
            await Press(cycle.Id+":"+timer.Id,"cycle");Check(b.Clocks([timer]).ContainsKey(timer.Id),"cycle");
            bool denied=false;
            try{await Press(cycle.Id+":"+macro.Id,"cycle");}catch{denied=true;}
            Check(denied,"cycle allowlist");
            var locked=p.Add(new Pad("blocked","timer","10",Guard:true))!;
            denied=false;
            try{await Press(locked.Id);}catch{denied=true;}
            Check(denied,"guard");
            using var request=new StreamRequest();
            request.Report((Environment.TickCount64-600).ToString());Check(request.Slow,"adapt down");
            for(int j=0;j<7;j++)request.Report(Environment.TickCount64.ToString());
            Check(!request.Slow,"adapt up");
            string EditRequest(string kind)=>JsonSerializer.Serialize(new{page=p.Id,id="",b.revision,name="mobile",kind,value="",icon="key",tone="slate",side=1,align=2,seconds=15});
            var first=EditRequest("timer");
            b.Edit("edit",first);
            Check(p.Keys[^1].Value=="15"&&p.Keys[^1].Side==1,"mobile creation");
            bool Reject(string raw){try{b.Edit("edit",raw);return false;}catch{return true;}}
            Check(Reject(first)&&Reject(EditRequest("launch")),"stale or unapproved edit");
            var key=p.Keys[^1];
            b.Edit("place",JsonSerializer.Serialize(new{page=p.Id,id=key.Id,b.revision,x=1.27,y=1.6}));
            var wire=JsonSerializer.SerializeToElement(b.Board());
            Check(wire.GetProperty("style").GetProperty("free").GetBoolean()&&p.Keys[^1].Fx==1.27,"canvas protocol");
            Check(!wire.GetRawText().Contains("wait 30000"),"macro privacy");
            var job=new JobInfo("Codex","project","완료",1,0,100,"작업","private-id");
            Check(!JsonSerializer.Serialize(job).Contains("private-id"),"agent privacy");
            var screen=p.Add(new Pad("screen","screen",""))!;
            var source=new MiniSource("screen","test");
            b.Share(screen,source);b.Revoke();Check(b.Source(screen)==null,"revoke");
            bool blocked=false;
            try{source.Touch(-1,0,false);}catch{blocked=true;}
            Check(blocked,"pointer");
        }finally{b.CancelSequence();FlowDeckStore.WriteAtomic(Studio.DataFile,snapshot);}
    }
}
