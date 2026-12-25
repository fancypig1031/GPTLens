using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Text;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Collections.Generic;
namespace Lens {
    partial class Tests {
        // Test-only writes are confined to a newly created fixture beside LensTests.
        [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_open_v2(byte[] path,out IntPtr db,int flags,IntPtr vfs);
        [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_exec(IntPtr db,byte[] sql,IntPtr callback,IntPtr arg,IntPtr err);
        [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_close(IntPtr db);
        static void FixtureSql(string directory,string name,string sql){
            if(!Path.GetFileName(directory).StartsWith("fixture-")||
               Path.GetDirectoryName(directory)!=AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar)||
               !new[]{"logs_2.sqlite","logs_3.sqlite","thread_history_1.sqlite"}.Contains(name))throw new Exception("fixture path");
            IntPtr db=IntPtr.Zero;
            try{
                if(sqlite3_open_v2(Encoding.UTF8.GetBytes(Path.Combine(directory,name)+"\0"),out db,6,IntPtr.Zero)!=0)throw new Exception("fixture open");
                if(sqlite3_exec(db,Encoding.UTF8.GetBytes("PRAGMA busy_timeout=1500;"+sql+"\0"),IntPtr.Zero,IntPtr.Zero,IntPtr.Zero)!=0)
                    throw new Exception("fixture SQL");
            }finally{if(db!=IntPtr.Zero)sqlite3_close(db);}
        }
        static void RealtimeTests(){
            string dir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"fixture-"+Guid.NewGuid().ToString("N"));
            string root=Path.Combine(dir,"sessions");
            Directory.CreateDirectory(root);
            string thread=Guid.NewGuid().ToString(),turn=Guid.NewGuid().ToString(),second=Guid.NewGuid().ToString();
            string filename=Path.Combine(root,"rollout-2026-12-25T12-00-00-"+thread+".jsonl");
            string schema="CREATE TABLE logs(id INTEGER PRIMARY KEY, thread_id TEXT,feedback_log_body TEXT,target TEXT);";
            FixtureSql(dir,"logs_2.sqlite",schema);
            Func<int,string,string,string,string> log=(id,t,item,model)=>"INSERT INTO logs VALUES("+id+",'"+thread+"','turn_id="+t+
              " thread.id="+thread+" model="+model+" item_type=\"message\" item_id=\""+item+"\"','codex_core::stream_events_utils');";
            Func<string,string,string> conversation=(t,item)=>
                Event("event_msg",new{type="task_started",turn_id=t})+Event("turn_context",new{turn_id=t,model="gpt-5"})+
                Event("event_msg",new{type="user_message",message="PRIVATE_QUESTION"})+
                Event("event_msg",new{type="item_completed",item=new{type="AgentMessage",id=item,phase="final_answer",content=new[]{new{text="PRIVATE_BODY"}}}})+
                Event("event_msg",new{type="task_complete",turn_id=t,last_agent_message="PRIVATE_BODY"});
            string old=System.Text.RegularExpressions.Regex.Replace(conversation(turn,"msg_1"),@"""timestamp"":""[^""]+""",
                @"""timestamp"":"""+DateTime.UtcNow.AddHours(-3).ToString("o")+@"""");
            File.WriteAllText(filename,Event("session_meta",new{id=thread,thread_source="user"})+old);
            var results=new List<Report>();
            var source=new LogSource(root,x=>results.Add(x));
            source.Poll();
            Verify(results.Count==1&&results[0].IdentityScore==0&&results[0].Stats.Finished,"fixture config only");
            FixtureSql(dir,"logs_2.sqlite",log(50,turn,"msg_other","gpt-5-mini"));
            source.Poll();
            Verify(results.Count==1,"no update on unrelated event");
            FixtureSql(dir,"logs_2.sqlite",log(51,turn,"msg_1","gpt-5"));
            source.Poll();source.Poll();
            Verify(results.Count==2&&results.Last().Identity.ExactTrace&&results.Last().At<DateTime.Now.AddHours(-2),"late event after hours");
            File.AppendAllText(filename,conversation(second,""));
            FixtureSql(dir,"thread_history_1.sqlite","CREATE TABLE thread_turns(thread_id TEXT,turn_id TEXT,status TEXT,final_agent_item_id TEXT);"+
                "INSERT INTO thread_turns VALUES('"+thread+"','"+second+"','completed','msg_2');");
            FixtureSql(dir,"logs_2.sqlite","DELETE FROM logs;"+log(1,second,"msg_2","gpt-5"));
            source.Poll();
            Verify(results.Count==3&&results.Last().Identity.ExactTrace&&results.Last().TraceKey==TraceIndex.MatchKey(thread,second,"msg_2"),"index reset and restored final ID");
            File.AppendAllText(filename,Event("event_msg",new{type="model_fallback",turn_id=turn,from_model="gpt-5",to_model="gpt-5-mini"}));
            source.Poll();
            Verify(results.Count==4&&results.Last().Id.EndsWith(turn)&&results.Last().Fallback&&!results.Last().Live,"late route to original turn");
            Verify(!results[2].Fallback&&results[2].Identity.RouteKind=="","route isolation");
            var snapshot=source.Receipts.Export();
            string saved=Encoding.UTF8.GetString(snapshot);
            Verify(source.Receipts.Count==2&&!saved.Contains(thread)&&!saved.Contains(turn)&&!saved.Contains("msg_")&&!saved.Contains("PRIVATE"),"receipt privacy");
            FixtureSql(dir,"logs_2.sqlite","DELETE FROM logs;");
            var replay=new List<Report>();
            var restored=new LogSource(root,r=>replay.Add(r));
            restored.Receipts.Import(snapshot);restored.Poll();
            Verify(replay.Count==2&&replay.All(r=>r.Restored&&r.Identity.ExactTrace),"event log expired");
            restored.Receipts.Clear();
            Verify(restored.Receipts.Count==0,"clear local cache");
            FixtureSql(dir,"logs_3.sqlite",schema+log(1,second,"msg_2","gpt-5-mini"));
            File.SetLastWriteTimeUtc(Path.Combine(dir,"logs_3.sqlite"),DateTime.UtcNow.AddSeconds(2));
            source.Poll();
            Verify(results.Last().Id.EndsWith(second)&&!results.Last().Identity.ExactTrace&&!results.Last().Restored&&
                results.Last().Detail.Contains("冲突")&&source.Receipts.Count==1,"version change invalidates contradictory receipt");
            var third=Guid.NewGuid().ToString();
            var seen=new ManualResetEventSlim();
            var seenModel=new ManualResetEventSlim();
            var stop=new CancellationTokenSource();
            var events=new LogSource(root,r=>{if(r.Id.EndsWith(third)&&!r.Live){seen.Set();if(r.Identity.ExactTrace)seenModel.Set();}});
            var worker=new Thread(()=>events.Run(stop.Token)){IsBackground=true,Priority=ThreadPriority.BelowNormal};
            worker.Start();
            try{
                Verify(SpinWait.SpinUntil(()=>events.Status.StartsWith("已连接"),4000),"watcher ready");
                var elapsed=Stopwatch.StartNew();
                File.AppendAllText(filename,conversation(third,"msg_3"));
                Verify(seen.Wait(4500),"event-driven session update");
                long ms=elapsed.ElapsedMilliseconds;elapsed.Restart();
                FixtureSql(dir,"logs_3.sqlite",log(2,third,"msg_3","gpt-5"));
                Verify(seenModel.Wait(4500),"event-driven index update");
                Console.WriteLine("Synthetic watcher ms: session "+ms+" | late index "+elapsed.ElapsedMilliseconds);
            }finally{stop.Cancel();worker.Join(2500);}
            Verify(!worker.IsAlive,"stoppable watcher");
            seen.Dispose();seenModel.Dispose();stop.Dispose();
            // A late key must have a unique final item. Two different matches
            // for the same thread and turn are never resolved by recency.
            string fourth=Guid.NewGuid().ToString();
            var index=new TraceIndex(dir);
            var unknown=new Report{Id=thread+"/"+fourth,Stats=new Metrics{Finished=true}};
            FixtureSql(dir,"thread_history_1.sqlite","INSERT INTO thread_turns VALUES('"+thread+"','"+fourth+"','completed','msg_4');"+
                "INSERT INTO thread_turns VALUES('"+thread+"','"+fourth+"','completed','msg_5');");
            index.RecoverKeys(new[]{unknown});
            Verify(index.FinalKey(unknown)=="","ambiguous identity ignored");
            var terminal=new List<Report>();
            var tr=new TurnReader(thread,o=>terminal.Add(Analysis.Evaluate(o)));
            tr.Read(Event("event_msg",new{type="task_started",turn_id=fourth}));
            tr.Read(Event("event_msg",new{type="task_complete",turn_id=fourth,last_agent_message="ok",final_agent_item_id="msg_4",
                model="gpt-5",model_slug="gpt-5-mini",routing=new{from_model="gpt-5",to_model="gpt-5-mini",is_fallback=true}}));
            Verify(terminal.Single().Model=="gpt-5-mini"&&terminal.Single().Fallback&&!terminal.Single().Identity.Conflict&&
                terminal.Single().TraceKey==TraceIndex.MatchKey(thread,fourth,"msg_4"),"terminal route without trusting envelope model");
            var invalid=new ReceiptStore(null);
            invalid.Put("raw-id","gpt-5","","",false,DateTime.Now);
            invalid.Put(terminal.Single().TraceKey,"gpt-5","","",false,DateTime.Now.AddDays(-91));
            Verify(invalid.Count==0,"bad key and expired events excluded");
        }
        static void MergeTests(){
            var view=new LensApp(true);
            string id=new string('c',24);
            var data=new Dictionary<string,object>{{"id",id},{"thread",new string('b',24)},{"check","metadata"}};
            Verify(WebSource.Decode(data)==null,"reject empty metadata reply");
            data["metadata"]=new Dictionary<string,object>{{"model_id","gpt-5"}};
            view.Accept(WebSource.Decode(data));
            Verify(view.reports.Count==1&&view.reports[0].MetadataOnly&&view.baseline.Total==0,"early metadata only");
            data.Remove("metadata");data["check"]="sum_ok";data["chars"]=3;data["slug"]="gpt-5";
            view.Accept(WebSource.Decode(data));
            Verify(view.reports.Count==1&&view.reports[0].Identity.ResponseField&&!view.reports[0].MetadataOnly&&view.reports[0].Pass==1&&view.baseline.Total==1,"full response joined");
            data.Remove("slug");data["check"]="metadata";
            data["metadata"]=new Dictionary<string,object>{{"routing",new Dictionary<string,object>{{"is_fallback",true},{"to_model","gpt-5-mini"}}}};
            view.Accept(WebSource.Decode(data));
            var result=view.reports.Single();
            Verify(result.Pass==1&&result.Stats.Chars==3&&result.Fallback&&result.Identity.Conflict&&view.baseline.Total==0,"late routing enriches checks");
            Verify(view.Coverage().Contains("响应字段 1")&&view.Coverage().Contains("明确路由 1"),"coverage counts distinct messages");
            var sink=new LensApp(true);
            var receiver=new WebSource(sink.Accept);
            Func<string,int> request=origin=>{
                var payload=new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(data);
                var bytes=Encoding.UTF8.GetBytes("POST /v1/report HTTP/1.1\r\nContent-Type: application/json\r\nHost: 127.0.0.1:38761\r\n"+
                    "X-Lens: 1\r\nOrigin: "+origin+"\r\nContent-Length: "+Encoding.UTF8.GetByteCount(payload)+"\r\n\r\n"+payload);
                return receiver.ReadRequest(new MemoryStream(bytes));
            };
            data["kind"]="reply";data["check"]="sum_ok";data["selected"]="gpt-5";data["slug"]="gpt-5-mini";data.Remove("metadata");
            Verify(request("https://chatgpt.com")==403&&sink.reports.Count==0,"reject non-extension request");
            receiver.Enabled=false;
            Verify(request(WebSource.Origin)==202&&sink.reports.Count==0,"ignore when paused");
            receiver.Enabled=true;
            Verify(request(WebSource.Origin)==204&&sink.reports.Single().Detail.StartsWith("疑似降档"),"loopback report");
            data.Remove("slug");data["check"]="metadata";data["metadata"]=new Dictionary<string,object>{{"actual_model","gpt-5"}};
            Verify(request(WebSource.Origin)==204&&sink.reports.Single().Pass==1&&!sink.reports.Single().Detail.StartsWith("疑似降档")&&
                sink.reports.Single().Identity.Conflict,"late correction retains content but removes stale variant warning");
        }
    }
}
