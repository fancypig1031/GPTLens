using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Text;
using System.Threading;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Lens {
    // The desktop work view can expose a heading for every progress update.
    // Match normalized fragments in memory only, so they are not counted as chats.
    internal static class WorkIndex {
        static readonly HashSet<string> known=new HashSet<string>();
        static readonly Queue<string> order=new Queue<string>();
        static string Normal(string s){
            return Regex.Replace(s.Substring(0,Math.Min(s.Length,800)),@"[^\p{L}\p{Nd}]","").ToLowerInvariant();
        }
        internal static void Add(string value,bool prompt){
            string s=Normal(value);
            if(s.Length<18)return;
            string key=(prompt?"Q":"A")+Data.Hash(s.Substring(0,18));
            lock(known){
                if(known.Add(key))order.Enqueue(key);
                while(order.Count>1200)known.Remove(order.Dequeue());
            }
        }
        static bool Found(string value,bool prompt){
            string s=Normal(value);
            for(int i=0;i<=Math.Min(48,s.Length-18);i++){
                string key=(prompt?"Q":"A")+Data.Hash(s.Substring(i,18));
                lock(known){if(known.Contains(key))return true;}
            }
            return false;
        }
        public static bool Matched(IEnumerable<Observation> rows){
            return rows.Reverse().Take(8).Any(o=>Found(o.Answer,false)||Found(o.Prompt,true));
        }
    }
    // Incremental UTF-8 reader. Skip tools, reasoning, attachments and oversized lines.
    internal sealed partial class TurnReader {
        partial void CheckReplacements(SourceLedger ledger,DateTime at);
        readonly string session;
        readonly ContextBook book=new ContextBook();
        readonly QuestionTrail trail=new QuestionTrail();
        SourceLedger sources=new SourceLedger();
        readonly LocalDirectives.Memory directions=new LocalDirectives.Memory();
        readonly Action<Observation> emit;
        readonly Action<string,string,string,bool> onRoute;
        readonly QuotaMonitor quota;
        QuotaReceipt pendingUsage;
        string tier="";
        string turn="", config="", prompt="", reply="", effort="",itemId="",project="";
        string inputText="";
        bool ambiguousInput;
        bool done=false;
        Identity identity=new Identity();
        DateTime started,pulse;
        Metrics stats=new Metrics();
        long lastTotal=-1;
        public TurnReader(string session,Action<Observation> emit,Action<string,string,string,bool> onRoute=null,QuotaMonitor quota=null){
            this.session=session;this.emit=emit;this.onRoute=onRoute;this.quota=quota;
        }
        static string Content(Dictionary<string,object> a){
            var values=a.Get("content") as object[];
            if(values==null)return a.Str("content");
            return String.Join("\n",values.OfType<Dictionary<string,object>>().Select(x=>x.Str("text"))).Trim();
        }
        void Begin(string id,DateTime at){
            stats=new Metrics();sources=new SourceLedger();
            pendingUsage=null;inputText="";ambiguousInput=false;
            turn=id;config=prompt=reply=effort=itemId=project=tier="";done=false;started=pulse=at;identity=new Identity();
        }
        void Publish(DateTime at,bool live,bool partial=false){
            if(turn=="")return;
            stats.Mode=effort;
            if(stats.Finished&&!live&&!partial){
                var request=prompt!=""?prompt:ambiguousInput?"":inputText;
                stats.Context=trail.Read(turn,at,stats.Workspace,request,stats.Compressed);
                stats.Terms=book.Read(turn,at,request,reply,stats.Compressed);
                stats.LocalRules=directions.Read(turn,at,request,stats.Compressed);
            }
            ExcerptPair[] pairs=null;
            if(stats.Finished&&!live&&!partial){
                pairs=sources.Match(reply,prompt!=""?prompt:ambiguousInput?"":inputText,stats);
                CheckReplacements(sources,at);
                sources=new SourceLedger();
            }
            emit(new Observation{Cited=pairs,Stats=stats.Copy(),Source="Codex",Id=session+"/"+turn,Thread=session,At=at,Pulse=pulse,Live=live,Partial=partial,
                Identity=identity.Copy(),TraceKey=TraceIndex.MatchKey(session,turn,itemId),
                ProjectRoot=stats.RootHint,ProjectTimes=stats.Finished&&!live&&!partial,Started=started,
                Project=project,Selection=config,Strength=1,Prompt=prompt!=""?prompt:ambiguousInput?"":inputText,Answer=live?"":reply,
                Evidence="turn_context.model",Fallback=identity.Fallback,Note=effort!=""?"模式 "+effort:""});
        }
        static string Token(string s){return Regex.IsMatch(s,@"^[\w-]{1,35}$")?s:"";}
        // Retain only the last directory component in RAM. Paths never go
        // into user-facing labels, receipts or the personal baseline.
        internal static string ProjectName(string cwd){
            string path=(cwd??"").Trim().TrimEnd('/','\\');
            int sep=path.LastIndexOfAny(new[]{'/','\\'});
            if(sep<0||path.Length>32767)return "";
            string leaf=Regex.Replace(path.Substring(sep+1),@"[\p{Cc}\p{Cf}]","").Trim();
            if(leaf=="."||leaf==".."||leaf.Contains(":"))return "";
            return leaf.Length>64?leaf.Substring(0,63)+"…":leaf;
        }
        public void Read(string line) {
            if(line.Length<20)return;
            string header=line.Substring(0,Math.Min(240,line.Length));
            if(!header.Contains("\"event_msg\"")&&!header.Contains("\"turn_context\"")&&!header.Contains("\"response_item\"")&&
                !(quota!=null&&header.Contains("\"token_usage_record\"")))return;
            if(header.Contains("\"response_item\"")&&!header.Contains("\"message\""))return;
            if(header.Contains("\"item_completed\"")){
                string lead=line.Substring(0,Math.Min(550,line.Length));
                if(!lead.Contains("Message\"")&&!lead.Contains("\"FileChange\"")&&!lead.Contains("\"ContextCompaction\"")&&
                    (!lead.Contains("\"CommandExecution\"")||line.Length>262144)&&
                    (!lead.Contains("\"ImageView\"")||line.Length>8192)&&
                    (!lead.Contains("\"McpToolCall\"")||line.Length>524288||!lead.Contains("search_service.web_run")||!line.Contains("wordlim:")))return;
            }
            var obj=Data.Parse(line);var p=obj.Obj("payload");if(p==null)return;
            DateTime at;
            if(!DateTime.TryParse(obj.Str("timestamp"),CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal|DateTimeStyles.AdjustToUniversal,out at))return;
            at=at.ToLocalTime();
            var kind=obj.Str("type");var type=p.Str("type");string id=p.Str("turn_id");
            if(kind=="token_usage_record"){
                if(quota!=null)pendingUsage=QuotaReceipt.Parse(p,session,turn,at);
                return;
            }
            if(kind=="event_msg"&&type=="task_started"){Begin(id,at);return;}
            if(kind=="event_msg"&&type=="token_count"){
                var info=p.Obj("info");var usage=info.Obj("last_token_usage");
                long total=Metrics.Num(info.Obj("total_token_usage"),"total_tokens");
                // Quota snapshots may advance independently of the token counter.
                if(quota!=null)quota.Observe(session,at,p.Obj("rate_limits"),identity.RouteKind==""?config:"",tier,usage,total,lastTotal,
                    identity.RouteKind==""?pendingUsage:null);
                pendingUsage=null;
                if(total>=0&&total==lastTotal)return;
                lastTotal=total;
                if(!done&&turn!=""&&usage!=null){
                    stats.Add(usage);
                    // Real token activity keeps a long task visible even with
                    // hooks disabled. A replay must retain its original time.
                    if(quota!=null&&total>0&&(at-pulse).TotalSeconds>=20&&at>DateTime.Now.AddMinutes(-2)){
                        pulse=at;Publish(started,true);
                    }
                }
                return;
            }
            if(kind=="turn_context"){
                if(id==""&&turn=="")id=at.Ticks.ToString();
                if(id!=""&&turn!=id)Begin(id,at);
                config=Data.CleanModel(p.Str("model"));effort=Token(p.Str("effort"));
                tier=Token(p.Str("service_tier"));
                if(p.Str("cwd")!=""){
                    string cwd=p.Str("cwd").Trim().TrimEnd('/','\\').Replace('\\','/');
                    project=ProjectName(p.Str("cwd"));
                    if(cwd.Length>=2&&cwd[1]==':')cwd=cwd.ToUpperInvariant();
                    stats.Workspace=Data.Hash(cwd);stats.RootHint=cwd;
                }
                if(!done)Publish(started,true);
                return;
            }
            if(id!=""&&turn==""&&kind=="event_msg")Begin(id,at);
            if(kind=="event_msg"&&(type=="model_reroute"||type=="model_rerouted"||type=="model_fallback")){
                string from=p.Str("from_model")!=""?p.Str("from_model"):p.Str("from");
                string to=p.Str("to_model")!=""?p.Str("to_model"):p.Str("to");
                bool fallback=type=="model_fallback"||Identity.IsFallback(p.Str("reason"));
                if(Identity.Model(from)==""&&Identity.Model(to)==""&&!fallback)return;
                if(id!=""&&onRoute!=null)onRoute(id,from,to,fallback);
                if(done||(id!=""&&id!=turn))return;
                identity.Route(from,to,fallback);
                Publish(at,true);return;
            }
            if(id!=""&&turn!=""&&id!=turn){
                if(type=="task_complete"||type=="turn_aborted")Begin(id,at);
                else return;
            }
            var item=p.Obj("item");
            if(kind=="event_msg"&&type=="item_completed"&&!done&&turn!=""){
                if(item.Str("type")=="ContextCompaction"){stats.Compressed=true;return;}
                if(item.Str("type")=="CommandExecution"){stats.CheckCommand(item);return;}
                if(item.Str("type")=="FileChange"){stats.FileChange(item);return;}
                if(item.Str("type")=="McpToolCall"||item.Str("type")=="ImageView"){sources.Observe(item,stats.RootHint);return;}
            }
            if(kind=="event_msg"&&type=="item_completed"&&item.Str("type")=="AgentMessage"&&item.Str("phase")=="final_answer"){
                itemId=item.Str("id");identity.Fields(item,"最终消息");identity.Fields(item.Obj("metadata"),"消息元数据");
                identity.Fields(p,"消息完成事件",false);
                long start=Metrics.Num(p,"started_at_ms"),end=Metrics.Num(p,"completed_at_ms");
                stats.Visible=Metrics.Num(p,"content_token_count");
                if(start>0&&end>start)stats.Generation=end-start;
            }
            if(kind=="event_msg"&&type=="item_completed"&&item.Str("type")=="UserMessage"){prompt=Content(item);WorkIndex.Add(prompt,true);return;}
            if(kind=="event_msg"&&type=="user_message"){prompt=p.Str("message");WorkIndex.Add(prompt,true);return;}
            if(kind=="response_item"&&type=="message"&&p.Str("role")=="user"){
                // Some builds emit only a user input_text record. Accept one
                // unambiguous plain message inside the current open turn.
                if(done||turn==""||prompt!=""||ambiguousInput||line.Length>131072)return;
                string link=p.Obj("internal_chat_message_metadata_passthrough").Str("turn_id");
                if(link!=""&&link!=turn)return;
                var parts=p.Get("content") as object[];
                if(parts==null)return;
                var text=String.Join("\n",parts.OfType<Dictionary<string,object>>().Where(v=>v.Str("type")=="input_text")
                    .Select(v=>v.Str("text"))).Trim();
                if(text==""||text.Length>64000||text.StartsWith("<")||
                    Regex.IsMatch(text,@"^(?:#\s*AGENTS\.md|#\s*Instructions for|You are (?:ChatGPT|Codex)|(?:Developer|System) message:)",RegexOptions.IgnoreCase))return;
                if(inputText!=""&&inputText!=text){inputText="";ambiguousInput=true;return;}
                inputText=text;return;
            }
            if(kind=="response_item"&&p.Str("role")=="assistant")WorkIndex.Add(Content(p),false);
            if(kind=="event_msg"&&type=="item_completed"&&item.Str("type")=="AgentMessage")WorkIndex.Add(Content(item),false);
            if(kind=="event_msg"&&type=="agent_message"&&p.Str("phase")!="commentary"){
                reply=p.Str("message");
                if(p.Str("phase")=="final_answer"){
                    identity.Fields(p,"最终回复事件");identity.Fields(p.Obj("metadata"),"消息元数据");
                    if(p.Str("id")!="")itemId=p.Str("id");
                }
            }
            if(kind=="event_msg"&&type=="item_completed"&&item.Str("type")=="AgentMessage"&&item.Str("phase")=="final_answer")
                reply=Content(item);
            if(kind=="response_item"&&p.Str("role")=="assistant"&&p.Str("phase")=="final_answer"){
                string msg=Content(p);if(msg!="")reply=msg;
                var metadata=p.Obj("internal_chat_message_metadata_passthrough");
                if(metadata.Str("turn_id")!=""&&metadata.Str("turn_id")!=turn){
                    Begin(metadata.Str("turn_id"),at);reply=msg;
                }
                if(turn=="")BeginUnknown(p,at,msg);
                if(p.Str("id")!=""&&(itemId==""||p.Str("id").StartsWith("msg_")))itemId=p.Str("id");
                identity.Fields(p,"response_item");identity.Fields(metadata,"消息元数据");identity.Fields(p.Obj("metadata"),"metadata");
                if(!done&&reply!="")Publish(at,false);
            }
            if(kind=="event_msg"&&(type=="task_complete"||type=="turn_aborted")){
                identity.Fields(p.Obj("response"),"完成事件");identity.Fields(p.Obj("metadata"),"完成元数据");
                identity.Fields(p,"轮次完成事件",false);
                if(itemId==""&&p.Str("final_agent_item_id")!="")itemId=p.Str("final_agent_item_id");
                stats.Duration=Metrics.Num(p,"duration_ms");stats.First=Metrics.Num(p,"time_to_first_token_ms");
                stats.Finished=true;
                if(p.Str("last_agent_message")!="")reply=p.Str("last_agent_message");
                done=true;
                Publish(at,false,type=="turn_aborted"||p.Get("error")!=null||reply=="");
                reply=prompt=inputText="";
            }
        }
        void BeginUnknown(Dictionary<string,object> p, DateTime at,string msg){
            turn=p.Obj("internal_chat_message_metadata_passthrough").Str("turn_id");
            if(turn=="")turn=at.Ticks.ToString();
            reply=msg;
        }
    }

    internal sealed class Tail {
        public long Offset;
        public bool Skip;
        public TurnReader Reader;
        public readonly MemoryStream Buffer=new MemoryStream();
        public void Read(Stream stream,long end){
            var bytes=new byte[65536];stream.Position=Offset;
            while(Offset<end){
                int n=stream.Read(bytes,0,(int)Math.Min(end-Offset,bytes.Length));if(n==0)break;
                int from=0;
                for(int i=0;i<=n;i++){
                    if(i!=n&&bytes[i]!=10)continue;
                    if(Buffer.Length+i-from>2097152){Skip=true;Buffer.SetLength(0);}
                    if(!Skip&&i>from)Buffer.Write(bytes,from,i-from);
                    if(i<n){
                        if(!Skip&&Buffer.Length>0){
                            byte[] data=Buffer.GetBuffer();
                            string head=Encoding.UTF8.GetString(data,0,(int)Math.Min(440,Buffer.Length));
                            if(head.Contains("\"turn_context\"")||head.Contains("\"event_msg\"")||head.Contains("\"token_usage_record\"")||
                                (head.Contains("\"response_item\"")&&head.Contains("\"message\"")&&(head.Contains("\"assistant\"")||head.Contains("\"user\""))))
                                Reader.Read(Buffer.Length<=440?head:Encoding.UTF8.GetString(data,0,(int)Buffer.Length));
                        }
                        Buffer.SetLength(0);Skip=false;
                    }
                    from=i+1;
                }
                Offset+=n;
            }
        }
    }
    internal sealed class LogSource {
        internal Action<Report,Observation> CollectLocal;
        public readonly QuotaMonitor Quota=new QuotaMonitor();
        readonly string root;
        readonly Action<Report> output;
        readonly Dictionary<string,Tail> tails=new Dictionary<string,Tail>(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<string> excluded=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string,Report> batch=new Dictionary<string,Report>();
        readonly Dictionary<string,Report> recent=new Dictionary<string,Report>();
        readonly Dictionary<string,string> versions=new Dictionary<string,string>();
        readonly ReceiptStore receipts;
        readonly RequestJournal journal;
        readonly Dictionary<string,long> requestUpdates=new Dictionary<string,long>();
        readonly HashSet<string> requestChanges=new HashSet<string>();
        readonly AutoResetEvent signal=new AutoResetEvent(false);
        readonly HashSet<string> changed=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        volatile bool full=true,traceDirty=true,historyDirty=true,clear;
        DateTime lastSweep=DateTime.MinValue,lastIndex=DateTime.MinValue,lastRecovery=DateTime.MinValue;
        int revision=-1;
        readonly TraceIndex traces;
        public string TraceStatus {get{return traces.State+(receipts.Status==""?"":" · "+receipts.Status);}}
        public void ResetReceipts(){clear=true;signal.Set();}
        public volatile string Status="查找会话…";
        public volatile bool Enabled=true;
        bool initial=true;
        public LogSource(string dir,Action<Report> callback,string cache=null,RequestJournal requestLog=null){
            root=dir;output=callback;traces=new TraceIndex(Path.GetDirectoryName(dir));receipts=new ReceiptStore(cache);
            journal=requestLog;
        }
        internal ReceiptStore Receipts {get{return receipts;}}
        public static bool IsUser(string s){
            var header=s.Split('\n')[0];
            int k=header.IndexOf("\"base_instructions\"");
            if(k>=0)header=header.Substring(0,k);
            return header.Contains("\"session_meta\"")&&!Regex.IsMatch(header,@"""parent_thread_id""\s*:\s*""")&&
                !Regex.IsMatch(header,@"""(?:thread_source|source)""\s*:\s*(?:""(?:guardian_review|subagent|memory_consolidation)""|\{\s*""subagent"")");
        }
        void Scan(FileInfo file){
            var path=file.FullName;Tail tail;
            if(excluded.Contains(path))return;
            bool known=tails.TryGetValue(path,out tail);
            if(known&&tail.Offset==file.Length)return;
            using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
                long end=stream.Length;
                if(!known||tail.Offset>end){
                    byte[] buf=new byte[8192];int n=stream.Read(buf,0,buf.Length);
                    if(n<100)return;
                    if(!IsUser(Encoding.UTF8.GetString(buf,0,n))){excluded.Add(path);return;}
                    string key=Path.GetFileNameWithoutExtension(path);
                    Guid sessionId;
                    string session=key.Length>=36&&Guid.TryParseExact(key.Substring(key.Length-36),"D",out sessionId)?sessionId.ToString("D"):Data.Hash(path);
                    tail=new Tail{Reader=new TurnReader(session,o=>{
                        Report rep=Analysis.Evaluate(o);
                        if(CollectLocal!=null)CollectLocal(rep,o);
                        batch[rep.Id]=rep;
                    },(id,from,to,fallback)=>traces.RecordRoute(session,id,from,to,fallback),Quota)};
                    tails[path]=tail;
                }
                tail.Read(stream,end);
                if(tail.Buffer.Length==0&&tail.Buffer.Capacity>65536)tail.Buffer.Capacity=65536;
            }
        }
        public void Poll(){historyDirty=true;ScanNow(true,true);}
        void ScanNow(bool sweep,bool index){
            if(!Directory.Exists(root)){Status="等待会话目录";return;}
            DateTime now=DateTime.Now;
            string[] dirty;
            lock(changed){dirty=changed.ToArray();changed.Clear();}
            var files=sweep?new DirectoryInfo(root).EnumerateFiles("rollout-*.jsonl",SearchOption.AllDirectories)
                .Where(f=>f.LastWriteTime>=now.AddDays(-90)||tails.ContainsKey(f.FullName))
                .OrderByDescending(f=>f.LastWriteTime).ToArray():dirty.Select(path=>new FileInfo(path)).Where(f=>f.Exists).ToArray();
            int errors=0;
            foreach(var f in files){
                if(initial)Status="建立个人基线 · "+tails.Count+" 个会话";
                try{Scan(f);}catch(IOException){errors++;}catch(UnauthorizedAccessException){errors++;}
            }
            Quota.Publish(now);
            if(sweep)lastSweep=now;
            if(index||initial||batch.Values.Any(r=>!r.Live)){
                traces.Refresh();lastIndex=now;
            }
            var results=batch.Values.Where(r=>r.At>now.AddDays(-90)&&(!initial||!r.Live||r.At>now.AddHours(-24))).OrderBy(r=>r.At).ToList();
            // A callback can arrive before turn_context, during generation or
            // after task_complete. Keep one slot for the entire turn. Never
            // revive an aborted turn when its asynchronous callback arrives.
            foreach(var r in results){
                if(r.Partial){recent.Remove(r.Id);versions.Remove(r.Id);continue;}
                if(journal!=null)r.RequestKey=Data.Hash(r.Id.ToLowerInvariant());
                recent[r.Id]=r;
            }
            if(recent.Count>4096)foreach(var r in recent.Values.OrderBy(x=>x.At).Take(recent.Count-4096).ToArray()){
                recent.Remove(r.Id);versions.Remove(r.Id);
            }
            if(initial||(now-lastRecovery).TotalSeconds>30||(historyDirty&&(now-lastRecovery).TotalMilliseconds>=400)){
                historyDirty=false;
                traces.RecoverKeys(recent.Values);lastRecovery=now;
            }else if(results.Count>0)traces.RecoverKeys(results);
            var dirtyRequests=NewRequests(sweep);
            if(revision!=traces.Revision||dirtyRequests.Count!=0){
                foreach(var r in recent.Values.Where(x=>!batch.ContainsKey(x.Id)&&(traces.Changed(x)||dirtyRequests.Contains(x.RequestKey))).ToArray())Deliver(r,false);
                revision=traces.Revision;
                traces.Acknowledge();
            }
            foreach(var r in results)Deliver(r,true);
            receipts.Flush();
            batch.Clear();
            initial=false;
            Status=errors>0?"部分文件不可读":tails.Count==0?"等待新会话":"已连接 · "+tails.Count+" 个会话";
        }
        HashSet<string> NewRequests(bool sweep){
            HashSet<string> keys;
            lock(requestChanges){keys=new HashSet<string>(requestChanges);requestChanges.Clear();}
            if(!sweep||journal==null||!Directory.Exists(journal.DirectoryName))return keys;
            try{
                var stamps=new Dictionary<string,long>();
                foreach(var f in new DirectoryInfo(journal.DirectoryName).EnumerateFiles("*.rec")){
                    string k=Path.GetFileNameWithoutExtension(f.Name);
                    if(!Regex.IsMatch(k,@"\A[A-F0-9]{24}\z"))continue;
                    long previous;
                    if(!requestUpdates.TryGetValue(k,out previous)||previous!=f.LastWriteTimeUtc.Ticks)keys.Add(k);
                    stamps[k]=f.LastWriteTimeUtc.Ticks;
                }
                foreach(var k in requestUpdates.Keys)if(!stamps.ContainsKey(k))keys.Add(k);
                requestUpdates.Clear();foreach(var p in stamps)requestUpdates[p.Key]=p.Value;
            }catch{journal.Status="无法读取请求目录";}
            return keys;
        }
        void Deliver(Report raw,bool changedContent){
            if(raw.Partial){output(raw.Copy());return;}
            var key=raw.Live?"":traces.FinalKey(raw);
            var cached=receipts.Read(key);
            string model=traces.Lookup(key);
            bool ambiguous=traces.Ambiguous(key);
            var route=traces.RouteFor(raw.Id);
            bool restored=false;
            if(ambiguous){receipts.Forget(key);cached=null;}
            if(cached!=null){
                if(model==""){model=cached.EventModel;restored=model!="";}
                if(route==null&&(cached.To!=""||cached.Fallback)){
                    route=new Identity();route.Route(cached.From,cached.To,cached.Fallback);restored=true;
                }
            }
            var requests=journal==null?null:journal.Read(raw.RequestKey);
            int messages=0;
            string progress=raw.Live&&route==null&&raw.Identity.Best==null&&(requests==null||requests.Completed==0)
                ?traces.InProgress(raw.Id,out messages):"";
            string v=key+"|"+model+"|"+(route==null?"":route.RouteText)+"|"+ambiguous+"|"+restored+"|"+
                (requests==null?"":requests.Stamp)+"|"+progress+"|"+messages;
            string prev;
            if(!changedContent&&versions.TryGetValue(raw.Id,out prev)&&v==prev)return;
            versions[raw.Id]=v;
            var r=raw.Copy();r.TraceKey=key;r.Restored=restored;r.Requests=requests;
            r.ProgressModel=progress;r.ProgressMessages=messages;
            if(model!="")r.Identity.Add("event","最终消息事件 model",model,Identity.EventRank);
            if(route!=null)r.Identity.Route(route.From,route.To,route.Fallback);
            r.Identity.Resolve(r);
            if(ambiguous)r.Detail+="\n同一消息存在冲突事件，已排除该来源。";
            if(!raw.Live&&!ambiguous&&key!=""&&r.Stats.Finished)
                receipts.Put(key,model,r.Identity.From,r.Identity.To,r.Fallback,r.At);
            output(r);
        }
        FileSystemWatcher Watch(string path,string filter,bool sessions){
            if(!Directory.Exists(path))return null;
            try{
                var watcher=new FileSystemWatcher(path,filter){
                    IncludeSubdirectories=sessions,
                    NotifyFilter=NotifyFilters.FileName|NotifyFilters.Size|NotifyFilters.LastWrite,
                    InternalBufferSize=32768
                };
                FileSystemEventHandler onChange=(sender,e)=>{
                    if(sessions){lock(changed){changed.Add(e.FullPath);}}
                    else if(filter=="*.rec"){
                        lock(requestChanges){requestChanges.Add(Path.GetFileNameWithoutExtension(e.Name));}
                    }
                    else if(e.FullPath.EndsWith(".sqlite")||e.FullPath.EndsWith(".sqlite-wal")){
                        if(filter.StartsWith("thread_history"))historyDirty=true;else traceDirty=true;
                    }
                    else return;
                    signal.Set();
                };
                watcher.Created+=onChange;watcher.Changed+=onChange;
                if(filter=="*.rec")watcher.Deleted+=onChange;
                watcher.Renamed+=(s,e)=>onChange(s,e);
                watcher.Error+=(s,e)=>{full=true;traceDirty=true;signal.Set();};
                watcher.EnableRaisingEvents=true;
                return watcher;
            }catch{return null;}
        }
        public void Run(){Run(CancellationToken.None);}
        internal void Run(CancellationToken stop){
            if(journal!=null)try{Directory.CreateDirectory(journal.DirectoryName);}catch{journal.Status="请求目录不可用";}
            using(var json=Watch(root,"rollout-*.jsonl",true))
            using(var db=Watch(Path.GetDirectoryName(root),"logs_*.sqlite*",false))
            using(var history=Watch(Path.GetDirectoryName(root),"thread_history_*.sqlite*",false))
            using(var requests=journal==null?null:Watch(journal.DirectoryName,"*.rec",false))
            using(stop.Register(()=>signal.Set())){
                while(!stop.IsCancellationRequested){
                    if(clear){clear=false;receipts.Clear();}
                    if(Enabled){
                        try{
                            DateTime now=DateTime.Now;
                            bool sweep=full||initial||(now-lastSweep).TotalSeconds>(json==null?2:12);
                            bool index=traceDirty||(now-lastIndex).TotalSeconds>(db==null?2:8);
                            full=false;traceDirty=false;
                            ScanNow(sweep,index);
                        }catch{Status="读取失败，正在重试";full=true;}
                    }else{Status="已暂停";full=true;}
                    signal.WaitOne(1200);
                    if(!stop.IsCancellationRequested)Thread.Sleep(140);
                }
            }
        }
    }
}
