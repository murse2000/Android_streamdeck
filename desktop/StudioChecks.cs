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
            var ran=new List<string>();
            await Flow.Run("waitwindow test\nrepeat 4\nif test\ntext yes\nelse\ntext no\nend\nbreakif stop\nend",s=>s=="test"||ran.Count>=2,
                (op,arg)=>{ran.Add(arg);return Task.CompletedTask;},_=>{},CancellationToken.None);
            Check(ran.SequenceEqual(new[]{"yes","yes"}),"repeat break");
            await Flow.Run("if missing\ntext skip\nelse\ntext fallback\nend",_=>false,(op,arg)=>{ran.Add(arg);return Task.CompletedTask;},_=>{},CancellationToken.None);
            Check(ran.Count==3&&ran.Last()=="fallback","else branch");
            foreach(var bad in new[]{"repeat 90\nend","breakif abc","else","if x","end","repeat 2\nelse\nend"}){
                bool fail=false;try{Flow.Parse(bad);}catch{fail=true;}Check(fail,"invalid flow");
            }
            var nowLocal=new DateTime(2026,12,21,9,5,0);
            var trigger=new AutoRule("x","hash","월수","09:05","");
            Check(trigger.Due(nowLocal)&&!trigger.Due(nowLocal.AddDays(1))&&!trigger.Due(nowLocal.AddMinutes(1)),"trigger");
            var nonce=Guid.NewGuid();Check(b.Remember(nonce,1)&&!b.Remember(nonce,1)&&b.Remember(nonce,2)&&b.Remember(Guid.NewGuid(),1),"idempotence");
            var api=new Integration("HTTP API","https://example.org","{}","","");api.Validate();
            bool invalid=false;try{(api with{Target="file:///C:/test"}).Validate();}catch{invalid=true;}Check(invalid,"plugin validation");
            using(var mock=new System.Net.Sockets.TcpListener(IPAddress.Loopback,0)){
                mock.Start();
                using var deadline=new CancellationTokenSource(5000);
                var ct=deadline.Token;
                var local=api with{Target="http://127.0.0.1:"+((IPEndPoint)mock.LocalEndpoint).Port+"/sample",Token="qa"};
                var requestTask=local.Invoke(studio,ct);
                using var peer=await mock.AcceptTcpClientAsync(ct);
                using var stream=peer.GetStream();
                using var reader=new StreamReader(stream);
                string headers="";
                while(await reader.ReadLineAsync(ct) is {Length:>0} line)headers+=line+"\n";
                Check(headers.StartsWith("POST /sample ")&&headers.Contains("Bearer qa"),"local API action");
                var payload=new char[2];await reader.ReadBlockAsync(payload.AsMemory(),ct);
                Check(new string(payload)=="{}","API body");
                await stream.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 204 No Content\r\nConnection: close\r\n\r\n"),ct);
                Check((await requestTask).EndsWith("204"),"HTTP response");
            }
            Check(SecretStore.Unprotect(SecretStore.Protect("test"))=="test","local binding");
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
            for(int j=0;j<3;j++)request.Report((Environment.TickCount64-220).ToString());
            Check(request.Moderate&&!request.Slow,"adapt medium");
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
            var journal=new ActivityLog();
            long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var active=job with{at=now-20,since=now-25,state="작업 중",Counter=500};
            journal.Sample([active],false);
            journal.Sample([active with{at=now-10,state="승인 대기",Counter=560}],false);
            journal.Sample([active with{at=now,state="완료",Counter=800}],false);
            journal.Sample([active with{at=now,state="완료",Counter=800}],false);
            Check(journal.Counts.Values.Sum()==300&&journal.Events.Count==3,"timeline");
            Check(journal.Estimate(active)==0,"insufficient history");
            journal.Events.Add(new("Codex","project","완료",now-300,now-420));
            journal.Events.Add(new("Codex","project","완료",now-500,now-680));
            Check(journal.Estimate(active)==active.since+120,"median estimate");
            studio.Checkpoint(true);
            Check(DeckBackup.Parse(File.ReadAllText(new DirectoryInfo(Studio.BackupRoot).GetFiles("auto-v3.0.0-*").MaxBy(f=>f.LastWriteTimeUtc)!.FullName)).Pages.Count>0,"snapshot");
            var screen=p.Add(new Pad("screen","screen",""))!;
            var source=new MiniSource("screen","test");
            b.Share(screen,source);b.Revoke();Check(b.Source(screen)==null,"revoke");
            bool blocked=false;
            try{source.Touch(-1,0,false);}catch{blocked=true;}
            Check(blocked,"pointer");
        }finally{b.CancelSequence();FlowDeckStore.WriteAtomic(Studio.DataFile,snapshot);}
    }
}
