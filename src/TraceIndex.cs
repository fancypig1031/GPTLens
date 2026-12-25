using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace Lens {
    // Read existing stream-event metadata only. No credentials, database writes,
    // process attachment, network access, or nearest-timestamp guessing.
    internal sealed class TraceIndex {
        [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_open_v2(byte[] path,out IntPtr db,int flags,IntPtr vfs);
        [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_prepare_v2(IntPtr db,byte[] sql,int length,out IntPtr statement,IntPtr tail);
        [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_step(IntPtr stmt);
        [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]static extern IntPtr sqlite3_column_text16(IntPtr stmt,int col);
        [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]static extern long sqlite3_column_int64(IntPtr stmt,int col);
        [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_finalize(IntPtr stmt);
        [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_close(IntPtr db);
        readonly Dictionary<string,string> matches=new Dictionary<string,string>();
        readonly Queue<string> order=new Queue<string>();
        readonly Dictionary<string,string> owners=new Dictionary<string,string>();
        readonly Dictionary<string,HashSet<string>> messagesByTurn=new Dictionary<string,HashSet<string>>();
        readonly Dictionary<string,Identity> routes=new Dictionary<string,Identity>();
        readonly Dictionary<string,string> finalIds=new Dictionary<string,string>();
        readonly HashSet<string> affectedMessages=new HashSet<string>();
        readonly HashSet<string> affectedTurns=new HashSet<string>();
        readonly string home;
        sealed class Cursor {public long Last,Created;}
        readonly Dictionary<string,Cursor> cursors=new Dictionary<string,Cursor>(StringComparer.OrdinalIgnoreCase);
        public int Revision {get;private set;}
        public bool Changed(Report r){
            return (r.TraceKey!=""&&affectedMessages.Contains(r.TraceKey))||
                (affectedTurns.Count>0&&affectedTurns.Contains(Data.Hash(r.Id.ToLowerInvariant())))||
                (r.TraceKey==""&&affectedMessages.Contains(FinalKey(r)));
        }
        public void Acknowledge(){affectedMessages.Clear();affectedTurns.Clear();}
        public string State="未读取事件日志";
        public TraceIndex(string home){this.home=home;}
        static string[] Databases(string home,string name){
            if(!Directory.Exists(home))return new string[0];
            return Directory.EnumerateFiles(home,name+"_*.sqlite").Where(p=>Regex.IsMatch(Path.GetFileName(p),"^"+name+@"_[0-9]+\.sqlite$"))
                .OrderByDescending(p=>File.GetLastWriteTimeUtc(p)).Take(4).ToArray();
        }
        public static string TurnKey(string thread,string turn){
            Guid a,b;
            return Guid.TryParseExact(thread,"D",out a)&&Guid.TryParseExact(turn,"D",out b)?Data.Hash(a.ToString("D")+"/"+b.ToString("D")):"";
        }
        public Identity RouteFor(string id){
            Identity result;return routes.TryGetValue(Data.Hash(id.ToLowerInvariant()),out result)?result.Copy():null;
        }
        public void RecordRoute(string thread,string id,string from,string to,bool fallback){
            string key=TurnKey(thread,id);if(key=="")return;
            if(Identity.Model(from)==""&&Identity.Model(to)==""&&!fallback)return;
            Identity route;
            if(!routes.TryGetValue(key,out route))routes[key]=route=new Identity();
            string previous=route.RouteText;
            route.Route(from,to,fallback);
            if(previous!=route.RouteText){affectedTurns.Add(key);Revision++;}
        }
        public static string MatchKey(string thread,string turn,string item){
            Guid t,u;
            if(!Guid.TryParseExact(thread,"D",out t)||!Guid.TryParseExact(turn,"D",out u)||
                !Regex.IsMatch(item??"",@"\A(?:msg_|item)[a-zA-Z0-9_-]{1,150}\z"))return "";
            return Data.Hash(t.ToString("D")+"|"+u.ToString("D")+"|"+item);
        }
        static string[] Values(string text,string key){
            return Regex.Matches(text,@"(?:^|[\s{:,])(?:"+key+@")=""?([\w.-]{1,160})(?=""|[\s}\],:]|$)").Cast<Match>()
                .Select(m=>m.Groups[1].Value).Distinct().ToArray();
        }
        public void Observe(string thread,string line){
            if(line==null||line.Length>8192)return;
            var turns=Values(line,@"turn[._]id");
            if(turns.Length!=1)return;
            string turn=TurnKey(thread,turns[0]);if(turn=="")return;
            var threadTags=Values(line,@"thread[._]id");
            if(threadTags.Any(x=>!String.Equals(x,thread,StringComparison.OrdinalIgnoreCase)))return;
            if(Regex.IsMatch(line,@"\bmodel_(?:rerouted?|fallback)\b",RegexOptions.IgnoreCase)){
                var from=Values(line,"from_model");var to=Values(line,"to_model");
                if(from.Length<=1&&to.Length==1&&Identity.Model(to[0])!=""){
                    RecordRoute(thread,turns[0],from.FirstOrDefault(),to[0],line.Contains("model_fallback")||Values(line,"reason").Any(Identity.IsFallback));
                }
            }
            var types=Values(line,"item_type");if(types.Length!=1||types[0]!="message")return;
            var items=Values(line,"item_id");
            var models=Values(line,"model").Select(Identity.Model).Where(s=>s!="").Distinct().ToArray();
            if(items.Length!=1||models.Length!=1)return;
            string key=MatchKey(thread,turns[0],items[0]);if(key=="")return;
            string old;
            if(matches.TryGetValue(key,out old)){
                if(old!=""&&old!=models[0]){matches[key]="";affectedMessages.Add(key);affectedTurns.Add(turn);Revision++;}
                return;
            }
            matches[key]=models[0];order.Enqueue(key);affectedMessages.Add(key);Revision++;
            HashSet<string> messages;
            if(!messagesByTurn.TryGetValue(turn,out messages))messagesByTurn[turn]=messages=new HashSet<string>();
            messages.Add(key);owners[key]=turn;affectedTurns.Add(turn);
            while(order.Count>12000){
                string removed=order.Dequeue(),owner=owners[removed];
                matches.Remove(removed);affectedMessages.Add(removed);owners.Remove(removed);
                messagesByTurn[owner].Remove(removed);affectedTurns.Add(owner);
                if(messagesByTurn[owner].Count==0)messagesByTurn.Remove(owner);
            }
        }
        // Provisional display only. Count unique message items, never raw
        // repeated log lines or tools. A disagreement prevents attribution.
        internal string InProgress(string id,out int count){
            count=0;
            HashSet<string> keys;
            if(!messagesByTurn.TryGetValue(Data.Hash(id.ToLowerInvariant()),out keys))return "";
            string name="";
            foreach(var key in keys){
                string current=Lookup(key);
                if(current==""||(name!=""&&!String.Equals(name,current,StringComparison.OrdinalIgnoreCase)))return "";
                name=current;
            }
            count=keys.Count;return name;
        }
        public void ObserveNotification(string sourceThread,string line){
            // Only a complete structured notification is trusted. Text that
            // merely mentions a route (for example in a user prompt) is ignored.
            if(String.IsNullOrEmpty(line)||line.Length>8192)return;
            var notice=Data.Parse(line);
            if(notice.Str("method")!="model/rerouted")return;
            var p=notice.Obj("params");
            string thread=p.Str("threadId"),turn=p.Str("turnId");
            if(sourceThread!=""&&!String.Equals(sourceThread,thread,StringComparison.OrdinalIgnoreCase))return;
            if(TurnKey(thread,turn)==""||Identity.Model(p.Str("toModel"))=="")return;
            RecordRoute(thread,turn,p.Str("fromModel"),p.Str("toModel"),Identity.IsFallback(p.Str("reason")));
        }
        public bool Ambiguous(string key){return key!=""&&matches.ContainsKey(key)&&matches[key]=="";}
        public string Lookup(string key){
            string model;return key!=""&&matches.TryGetValue(key,out model)?model:"";
        }
        static byte[] Z(string text){return Encoding.UTF8.GetBytes(text+"\0");}
        static string Column(IntPtr stmt,int n){return Marshal.PtrToStringUni(sqlite3_column_text16(stmt,n))??"";}
        static bool Query(string file,string sql,Action<IntPtr> process){
            IntPtr db=IntPtr.Zero,stmt=IntPtr.Zero;
            try{
                if(file==""||!File.Exists(file)||sqlite3_open_v2(Z(file),out db,1,IntPtr.Zero)!=0)return false;
                if(sqlite3_prepare_v2(db,Z(sql),-1,out stmt,IntPtr.Zero)!=0)return false;
                int rc;while((rc=sqlite3_step(stmt))==100)process(stmt);
                return rc==101;
            }catch(Exception){return false;}
            finally{if(stmt!=IntPtr.Zero)sqlite3_finalize(stmt);if(db!=IntPtr.Zero)sqlite3_close(db);}
        }
        // An absent item ID can be restored only from the completed turn's explicit
        // final_agent_item_id. Select IDs only. No message body or prompt is read.
        public void RecoverKeys(IEnumerable<Report> reports){
            var missing=reports.Where(r=>r.TraceKey==""&&!r.Live&&!r.Partial&&r.Stats.Finished)
                .Select(r=>r.Id.Split('/')).Where(p=>p.Length==2&&TurnKey(p[0],p[1])!=""&&!finalIds.ContainsKey(TurnKey(p[0],p[1]))).ToArray();
            if(missing.Length==0)return;
            var databases=Databases(home,"thread_history");if(databases.Length==0)return;
            for(int start=0;start<missing.Length;start+=96){
                // Format canonical GUIDs after validation. Batch lookups to avoid opening
                // one database per old turn when an older client omitted all item IDs.
                var batch=missing.Skip(start).Take(96).Select(p=>"('"+new Guid(p[0]).ToString("D")+"','"+new Guid(p[1]).ToString("D")+"')").Distinct();
                string sql="WITH wanted(th,tu) AS (VALUES "+String.Join(",",batch)+") "+
                    "SELECT thread_id,turn_id,final_agent_item_id FROM wanted JOIN thread_turns ON thread_id=th AND turn_id=tu "+
                    "WHERE status='completed' AND final_agent_item_id IS NOT NULL";
                var ids=new Dictionary<string,string>();
                foreach(var db in databases){
                    var rows=new List<string[]>();
                    if(!Query(db,sql,s=>rows.Add(new[]{Column(s,0),Column(s,1),Column(s,2)})))continue;
                    foreach(var row in rows){
                        string key=TurnKey(row[0],row[1]),match=MatchKey(row[0],row[1],row[2]),prev;
                        if(key!="")ids[key]=ids.TryGetValue(key,out prev)&&prev!=match?"":match;
                    }
                }
                foreach(var pair in ids)if(pair.Value!=""){finalIds[pair.Key]=pair.Value;affectedTurns.Add(pair.Key);Revision++;}
            }
        }
        public string FinalKey(Report report){
            if(report.TraceKey!="")return report.TraceKey;
            string match;return finalIds.TryGetValue(Data.Hash(report.Id.ToLowerInvariant()),out match)?match:"";
        }
        public void Refresh(){
            var files=Databases(home,"logs");
            if(files.Length==0){State="未找到事件索引";return;}
            int ok=0;
            foreach(string path in files.Reverse())if(ReadIndex(path))ok++;
            State=ok==0?"事件索引暂不可用":ok<files.Length?"部分索引可用，稍后重试":"只读事件索引可用";
        }
        bool ReadIndex(string path){
            long stamp=File.GetCreationTimeUtc(path).Ticks;
            Cursor cursor;
            if(!cursors.TryGetValue(path,out cursor)||cursor.Created!=stamp)cursors[path]=cursor=new Cursor{Created=stamp};
            long last=cursor.Last;
            long high=0;
            if(!Query(path,"SELECT IFNULL(MAX(id),0) FROM logs",s=>high=sqlite3_column_int64(s,0))){
                return false;
            }
            if(high<last)cursor.Last=last=0;
            if(high==last)return true;
            string sql="SELECT id,thread_id,substr(feedback_log_body,1,8193),target FROM logs WHERE id > "+
                last.ToString(System.Globalization.CultureInfo.InvariantCulture)+" AND id <= "+high.ToString(System.Globalization.CultureInfo.InvariantCulture)+
                " AND ((target='codex_core::stream_events_utils' AND instr(feedback_log_body,'item_type=')>0 AND instr(feedback_log_body,'message')>0)"+
                " OR (target='codex_app_server::outgoing_message' AND instr(feedback_log_body,'model/rerouted')>0)"+
                " OR (target IN ('codex_core::stream_events_utils','codex_core::session','codex_core::session::turn','codex_core::client')"+
                " AND (instr(feedback_log_body,'model_reroute')>0 OR instr(feedback_log_body,'model_fallback')>0))) ORDER BY id";
            if(!Query(path,sql,s=>{
                if(Column(s,3)=="codex_app_server::outgoing_message")ObserveNotification(Column(s,1),Column(s,2));
                else Observe(Column(s,1),Column(s,2));
            }))return false;
            cursor.Last=high;
            return true;
        }
    }
}
