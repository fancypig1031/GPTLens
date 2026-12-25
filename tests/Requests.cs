using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Diagnostics;
using System.Collections.Generic;
using System.Threading;
using System.Web.Script.Serialization;
namespace Lens {
    partial class Tests {
        static string Attempt(string session,string turn,string model,string status="completed",string agent=null){
            return new JavaScriptSerializer().Serialize(new {
                hook_event_name="PostModelRequest",session_id=session,turn_id=turn,agent_id=agent,model=model,status=status,
                cwd="SECRET_PATH",transcript_path="SECRET_LOG",error="SECRET_ERROR",token_usage=new{input_tokens=123,output_tokens=456}
            });
        }
        static void RotationSeries(bool offline){
            string dir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"fixture-"+Guid.NewGuid().ToString("N"));
            string folder=Path.Combine(dir,"sessions");
            Directory.CreateDirectory(folder);
            var thread=Guid.NewGuid().ToString();
            string file=Path.Combine(folder,"rollout-2026-12-25T20-01-02-"+thread+".jsonl");
            File.WriteAllText(file,Event("session_meta",new{id=thread,thread_source="user"}));
            FixtureSql(dir,"logs_2.sqlite","CREATE TABLE logs(id INTEGER PRIMARY KEY,thread_id TEXT,feedback_log_body TEXT,target TEXT);");
            string cache=offline?null:Path.Combine(dir,"events.dat");
            var seen=new Dictionary<string,Report>();
            var source=new LogSource(folder,r=>seen[r.Id]=r,cache);
            var coverage=new LiveCoverage(DateTime.Now.AddSeconds(-1));
            source.Poll();
            for(int block=0;block<4;block++){
                var text=new StringBuilder();
                var sql=new StringBuilder("BEGIN;DELETE FROM logs;");
                for(int i=0;i<30;i++){
                    int seq=block*30+i+1;
                    string turn=Guid.NewGuid().ToString(),item="msg_"+seq;
                    string name=seq%2==0?"gpt-5":"gpt-5-mini";
                    text.Append(Event("event_msg",new{type="task_started",turn_id=turn}));
                    text.Append(Event("turn_context",new{turn_id=turn,model="gpt-5"}));
                    text.Append(Event("event_msg",new{type="task_complete",turn_id=turn,last_agent_message="fixture",final_agent_item_id=item}));
                    sql.Append("INSERT INTO logs VALUES("+seq+",'"+thread+"','turn_id="+turn+" model="+name+
                        " item_type=\"message\" item_id=\""+item+"\"','codex_core::stream_events_utils');");
                }
                if(block%2==0){
                    File.AppendAllText(file,text.ToString());source.Poll();
                    FixtureSql(dir,"logs_2.sqlite",sql.ToString()+"COMMIT;");source.Poll();
                }else{
                    FixtureSql(dir,"logs_2.sqlite",sql.ToString()+"COMMIT;");source.Poll();
                    File.AppendAllText(file,text.ToString());source.Poll();
                }
            }
            foreach(var r in seen.Values)coverage.See(r);
            Verify(coverage.Count==120&&seen.Values.All(x=>x.Identity.ExactTrace&&!x.Identity.ResponseField),"120 event matches with only 30 retained and either arrival order");
            Verify(seen.Values.Count(r=>r.Model=="gpt-5-mini")==60,"per-message model preserved");
            var without=new List<Report>();
            new LogSource(folder,r=>without.Add(r)).Poll();
            Verify(without.Count==120&&without.Count(r=>r.Identity.ExactTrace)==30,"late start sees 30 events");
            var replay=new List<Report>();
            var reopened=new LogSource(folder,r=>replay.Add(r),cache);
            if(offline)reopened.Receipts.Import(source.Receipts.Export());
            reopened.Poll();
            Verify(replay.Count==120&&replay.Count(r=>r.Restored)==90&&replay.All(r=>r.Identity.ExactTrace&&r.Model==seen[r.Id].Model),"90 recovered receipts");
            Console.WriteLine("Synthetic rotation: 30/120 available at end, 120/120 matched live, 90 restored after restart; response fields 0");
        }
        static void RequestTests(bool offline){
            BindingTests();
            RotationSeries(offline);
            LiveRequests();
            string baseDir=AppDomain.CurrentDomain.BaseDirectory;
            string dir=Path.Combine(baseDir,"fixture-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            var setup=new HookSetup(dir,baseDir);
            string hooks=Path.Combine(dir,"hooks.json");
            string original="{\n \"hooks\" : { \"Stop\": [{\"hooks\":[{\"type\":\"command\",\"command\":\"sample\"}]}]}\n}";
            File.WriteAllText(hooks,original);
            Verify(!setup.Installed(),"hooks absent by default");
            setup.Set(true);string added=File.ReadAllText(hooks);
            Verify(added.Contains("PostModelRequest")&&added.Contains("GPTLens.Capture.exe")&&added.Contains("\"async\":true")&&setup.Installed(),"installed in test folder");
            Verify(Directory.GetFiles(dir,"*.bak").Length==1&&File.ReadAllText(Directory.GetFiles(dir,"*.bak")[0])==original,"hook backup");
            setup.Set(true);Verify(File.ReadAllText(hooks)==added,"idempotent hook setup");
            setup.Set(false);Verify(!setup.Installed()&&File.ReadAllText(hooks)==original,"preserve original hooks");
            string other="{\"hooks\":{\"PostModelRequest\":[{\"hooks\":[{\"type\":\"command\",\"command\":\"other [ ]\"}]}]}}";
            Verify(setup.Change(setup.Change(other,true),false)==other,"other PostModelRequest hooks preserved");
            var quoted=new HookSetup(dir,Path.Combine(dir,"含 空格"));
            Verify(quoted.Change(quoted.Change(other,true),false)==other,"quoted path roundtrip");
            File.WriteAllText(hooks,"{bad");
            bool rejected=false;try{setup.Set(true);}catch(InvalidDataException){rejected=true;}
            Verify(rejected&&File.ReadAllText(hooks)=="{bad","reject malformed file");
            string th=Guid.NewGuid().ToString(),tid=Guid.NewGuid().ToString();
            string key=RequestJournal.Key(th,tid),raw=Attempt(th,tid,"gpt-5");
            Verify(key==TraceIndex.TurnKey(th,tid),"same exact hashed turn key");
            string journalDir=Path.Combine(dir,"requests");
            // This unencrypted in-memory codec is used only for checking the allowlist
            // inside the test folder. The installed helper always uses CurrentUser DPAPI.
            var journal=new RequestJournal(journalDir,bytes=>bytes,bytes=>bytes);
            Verify(!journal.Write(raw.Replace("PostModelRequest","PreModelRequest"))&&!journal.Write("garbage"),"wrong event skipped");
            Verify(!journal.Write(Attempt(th,tid,"untrusted data"))&&!journal.Write(Attempt(th,tid,"gpt-5","completed",Guid.NewGuid().ToString())),"reject arbitrary field and child agent");
            Verify(!journal.Write(Attempt("abc",tid,"gpt-5"))&&!journal.Write(Attempt(th,"bad","gpt-5")),"reject missing keys");
            Verify(journal.Write(Attempt(th,tid,"gpt-5-mini","failed"))&&journal.Write(Attempt(th,tid,"gpt-5-mini","cancelled")),"status recorded");
            Verify(journal.Read(key).Models.Length==0,"errors never count as models");
            Verify(journal.Write(raw)&&journal.Write(raw),"duplicate model attempts");
            var first=journal.Read(key);
            Verify(first.Single=="gpt-5"&&first.Completed==2&&first.Failed==1&&first.Cancelled==1,"successful attempts only");
            string text=File.ReadAllText(Directory.GetFiles(journalDir,"*.rec").Single());
            Verify(!text.Contains(th)&&!text.Contains(tid)&&!text.Contains("SECRET")&&!text.Contains("token")&&!text.Contains("mini"),"journal allowlist");
            journal.Pause(true);Verify(!journal.Write(raw)&&journal.Read(key).Completed==2,"pause request journal");
            journal.Pause(false);
            string sessions=Path.Combine(dir,"sessions");Directory.CreateDirectory(sessions);
            string log=Path.Combine(sessions,"rollout-2026-12-25T10-00-00-"+th+".jsonl");
            File.WriteAllText(log,Event("session_meta",new{id=th,thread_source="user"})+
                Event("event_msg",new{type="task_started",turn_id=tid})+Event("turn_context",new{turn_id=tid,model="gpt-5"})+
                Event("event_msg",new{type="task_complete",turn_id=tid,last_agent_message="sample"}));
            var list=new List<Report>();
            var source=new LogSource(sessions,r=>list.Add(r),null,journal);
            source.Poll();source.Poll();
            var one=list.Single();
            Verify(one.HasRequest&&one.Badge=="请求型号"&&one.IdentityScore==0&&!one.Identity.ResponseField&&one.Model=="","never convert successful request to actual ID");
            var b=new Baseline();
            b.Review(one);
            Verify(one.Result.Verdict=="暂无法判断"&&one.Result.Risk<0,"activity alone cannot prove normal quality");
            var diff=one.WithEvent("gpt-5-mini");
            b.Review(diff);
            Verify(diff.RequestDiff&&diff.Result.Verdict=="需核对型号","conflicting event needs review");
            var alone=diff.Copy();alone.Requests=null;b.Review(alone);
            Verify(diff.IdentityScore<alone.IdentityScore&&diff.Result.Reliability==alone.Result.Reliability,"request conflict affects identity only");
            var same=one.WithEvent("gpt-5");var noRequest=same.Copy();noRequest.Requests=null;
            Verify(same.IdentityScore==noRequest.IdentityScore&&same.Comparison.Contains("与已记录调用相符"),"avoid double-counting a client label");
            var earlier=noRequest.Copy();earlier.At=one.At.AddSeconds(-2);
            var later=one.Copy();later.At=one.At.AddSeconds(2);later.Requests=null;
            var coverage=LiveCoverage.SinceFirstReceipt(new[]{later,earlier,same});
            Verify(coverage.Contains("消息级型号 1 / 2")&&coverage.Contains("有成功调用 1 / 2"),"post-hook view includes missing callbacks, excludes older history");
            var partial=one.Copy();partial.Stats.Calls=5;b.Review(partial);
            Verify(partial.SomeRequests&&partial.Badge=="部分请求有记录","incomplete hook coverage");
            var live=new LiveCoverage(one.At.AddSeconds(-1));
            live.See(one);live.See(one);
            Verify(live.Count==1&&live.CountRequests==1&&live.Summary().Contains("响应字段 0"),"new turn coverage separated");
            var old=new LiveCoverage(one.At.AddSeconds(1));old.See(one);
            Verify(old.Count==0,"history ignored");
            journal.Write(Attempt(th,tid,"gpt-5-mini"));source.Poll();
            var multi=list.Last();live.See(multi);
            Verify(list.Count==2&&multi.Mixed&&multi.Requests.Single==""&&multi.Badge=="多个请求型号"&&live.Count==1,"ambiguous callbacks update same row");
            b.Review(multi);Verify(multi.Result.Verdict=="需核对型号","mixed request UI");
            Verify(journal.Prune(true)==1&&journal.Read(key)==null,"remove only receipts");
            source.Poll();Verify(!list.Last().HasRequest,"stale hook evidence removed");
            using(var ready=new ManualResetEventSlim())
            using(var gotRequest=new ManualResetEventSlim())
            using(var stop=new CancellationTokenSource()){
                var monitor=new LogSource(sessions,r=>{
                    if(r.HasRequest&&r.Requests.Single=="gpt-5")gotRequest.Set();else ready.Set();
                },null,journal);
                var worker=new Thread(()=>monitor.Run(stop.Token)){IsBackground=true,Priority=ThreadPriority.BelowNormal};
                worker.Start();
                try{
                    Verify(ready.Wait(4500),"late request fixture ready");
                    var delay=Stopwatch.StartNew();
                    Verify(journal.Write(raw)&&gotRequest.Wait(4500),"late request watcher");
                    Console.WriteLine("Synthetic request update: "+delay.ElapsedMilliseconds+" ms");
                }finally{stop.Cancel();worker.Join(2500);}
                Verify(!worker.IsAlive,"request watcher stopped");
            }
            if(!offline){
                var info=new ProcessStartInfo(Path.Combine(baseDir,"CaptureFixture.exe"),"--post-model-request"){
                    WorkingDirectory=baseDir,UseShellExecute=false,RedirectStandardInput=true,RedirectStandardError=true,
                    CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden};
                using(var p=Process.Start(info)){
                    p.StandardInput.Write(raw);p.StandardInput.Close();
                    Verify(p.WaitForExit(6000)&&p.ExitCode==0,"redirected capture fixture");
                }
                var secure=new RequestJournal(Path.Combine(baseDir,"isolated-journal"));
                var stored=secure.Read(key);
                Verify(stored!=null&&stored.Single=="gpt-5"&&stored.Completed==1,"end-to-end DPAPI capture");
                var data=File.ReadAllBytes(Path.Combine(secure.DirectoryName,key+".rec"));
                Verify(!Encoding.UTF8.GetString(data).Contains("gpt-5"),"no plaintext model");
                Console.WriteLine("PASS redirected helper, protected local journal and encrypted readback");
            }
        }
        static void LiveRequests(){
            string dir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"fixture-"+Guid.NewGuid().ToString("N"));
            string sessions=Path.Combine(dir,"sessions");
            Directory.CreateDirectory(sessions);
            var journal=new RequestJournal(Path.Combine(dir,"request-records"),b=>b,b=>b);
            var seen=new List<Report>();
            var counts=new LiveCoverage(DateTime.Now.AddSeconds(-1));
            var baseline=new Baseline();
            var source=new LogSource(sessions,r=>{baseline.Review(r);counts.See(r);seen.Add(r);},null,journal);
            string th=Guid.NewGuid().ToString(),tid=Guid.NewGuid().ToString(),next=Guid.NewGuid().ToString();
            string path=Path.Combine(sessions,"rollout-2026-12-25T10-00-00-"+th+".jsonl");
            File.WriteAllText(path,Event("session_meta",new{id=th,thread_source="user"})+
                Event("event_msg",new{type="task_started",turn_id=tid})+Event("turn_context",new{turn_id=tid,model="gpt-5"}));
            source.Poll();
            Verify(seen.Single().Live&&!seen.Single().HasRequest&&seen.Single().LiveStatus=="","pending before hook");
            journal.Write(Attempt(th,next,"gpt-5-mini"));source.Poll();
            Verify(seen.Count==1,"unrelated turn not matched");
            journal.Write(Attempt(th,tid,"gpt-5","failed"));source.Poll();
            Verify(seen.Last().Live&&!seen.Last().HasRequest&&seen.Last().LiveStatus.Contains("暂无成功"),"failed callback is not a model");
            journal.Write(Attempt(th,tid,"gpt-5"));source.Poll();source.Poll();
            var live=seen.Last();
            Verify(seen.Count==3&&live.Live&&live.HasRequest&&live.Requests.Single=="gpt-5"&&live.Model==""&&live.IdentityScore==0,"in-flight receipt not promoted to final");
            Verify(counts.Count==0&&baseline.Total==0&&live.Result.Risk<0&&counts.ReceiptStatus(live).Contains("生成中"),"no in-flight scoring or baseline");
            Verify(!live.LiveStatus.Contains("gpt")&&live.LiveStatus.Contains("1 次"),"compact card keeps model in details");
            journal.Write(Attempt(th,tid,"gpt-5-mini"));source.Poll();
            Verify(seen.Last().Mixed&&seen.Last().LiveStatus.Contains("多个型号")&&seen.Last().Requests.Completed==2,"mixed updates while generating");
            var onRestart=new List<Report>();
            new LogSource(sessions,r=>onRestart.Add(r),null,journal).Poll();
            Verify(onRestart.Single().Mixed&&onRestart.Single().Live,"restart during active turn");
            FixtureSql(dir,"logs_2.sqlite","CREATE TABLE logs(id INTEGER PRIMARY KEY,thread_id TEXT,feedback_log_body TEXT,target TEXT);"+
                "INSERT INTO logs VALUES(1,'"+th+"','turn_id="+tid+" model=gpt-5 item_type=\"message\" item_id=\"msg_active\"','codex_core::stream_events_utils');");
            source.Poll();
            Verify(seen.Count==4&&seen.Last().TraceKey==""&&!seen.Last().Identity.ExactTrace,"no intermediate message mistaken for final");
            File.AppendAllText(path,Event("event_msg",new{type="task_complete",turn_id=tid,last_agent_message="sample",final_agent_item_id="msg_active"}));
            source.Poll();source.Poll();
            var final=seen.Last();
            Verify(seen.Count==5&&final.Identity.ExactTrace&&final.Mixed&&!final.Live&&final.Model=="gpt-5","final ID matched independently of mixed receipts");
            Verify(counts.CountRequests==1&&counts.Count==1&&baseline.Total==1&&counts.ReceiptStatus(final).Contains("已匹配最终消息"),"one final, one baseline entry");
            File.AppendAllText(path,Event("event_msg",new{type="task_started",turn_id=next})+
                Event("turn_context",new{turn_id=next,model="gpt-5"}));
            source.Poll();
            Verify(seen.Last().Live&&seen.Last().Requests.Single=="gpt-5-mini","matching receipt predates session log");
            File.AppendAllText(path,Event("event_msg",new{type="model_reroute",turn_id=next,from_model="gpt-5",to_model="gpt-5-mini",reason="model_fallback"}));
            source.Poll();
            Verify(seen.Last().Live&&seen.Last().Fallback&&seen.Last().LiveStatus.Contains("明确回退")&&seen.Last().Result.Risk<0,"live route with deferred risk");
            File.AppendAllText(path,Event("event_msg",new{type="turn_aborted",turn_id=next}));source.Poll();
            int n=seen.Count;
            journal.Write(Attempt(th,next,"gpt-5","cancelled"));source.Poll();
            Verify(seen.Count==n&&seen.Last().Partial&&counts.Count==1&&baseline.Total==1,"no resurrection after abort");
        }
    }
}
