using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;
using System.Text.RegularExpressions;

namespace Lens {
    // Bounded, memory-only, newest-first work. A content revision, pause,
    // confirmed deletion or a change to rule-only mode invalidates late work.
    internal sealed class LocalMonitor : IDisposable {
        readonly object gate=new object();
        readonly AutoResetEvent wake=new AutoResetEvent(false);
        readonly List<LocalWork> queue=new List<LocalWork>();
        readonly Dictionary<string,LocalReading> completed=new Dictionary<string,LocalReading>();
        readonly Dictionary<string,string> latest=new Dictionary<string,string>();
        readonly Dictionary<string,WebJoin> web=new Dictionary<string,WebJoin>();
        readonly ModelPack pack;
        readonly string pref;
        readonly Action<string,string,LocalReading> deliver;
        readonly Func<MachineState> machine;
        readonly Thread thread;
        readonly int idleMs;
        readonly bool strictLocal;
        readonly string testExe,testDir;
        readonly long historyCutoff=DateTime.UtcNow.AddMinutes(-5).Ticks;
        LocalChild child;
        LocalWork current;
        volatile LocalMode mode;
        volatile bool stopped,paused,unsupported;
        volatile int running,available;
        volatile string info="",preferenceError="";
        int failedTier,revision;
        CancellationTokenSource loading;
        DateTime lastUse;
        internal LocalMode Mode{get{return mode;}}
        internal int Waiting{get{lock(gate)return queue.Count;}}
        internal int Active{get{return running;}}
        internal int Ready{get{return available;}}
        internal string Status {get{
            string note=preferenceError!=""?preferenceError:paused?"监测已暂停":info;
            int n=Waiting;
            return note+(n>0?" · 排队 "+n+" 条":"");
        }}
        internal LocalMonitor(string root,Action<string,string,LocalReading> callback,Func<MachineState> sample=null,
                int timeout=75000,string exe=null,string workDir=null,bool offline=false){
            strictLocal=offline;
            pack=new ModelPack(root);
            pref=Path.Combine(root,"local-mode-v1.txt");deliver=callback;machine=sample??MachineState.Read;
            idleMs=timeout;testExe=exe;testDir=workDir;
            mode=ReadMode(pref);
            unsupported=machine().Target(LocalMode.Auto)==0;
            thread=new Thread(Run){IsBackground=true,Priority=ThreadPriority.BelowNormal,Name="GPT Lens local analysis"};
        }
        internal static LocalMode ReadMode(string file){
            try{
                if(!File.Exists(file))return LocalMode.Auto;
                if(new FileInfo(file).Length>16)return LocalMode.Rules;
                switch(File.ReadAllText(file).Trim()){
                    case "auto":return LocalMode.Auto;
                    case "light":return LocalMode.Light;
                    case "full":return LocalMode.Full;
                    default:return LocalMode.Rules;
                }
            }catch{return LocalMode.Rules;}
        }
        internal void Start(){thread.Start();}
        internal void SetMode(LocalMode value){
            if(value<LocalMode.Auto||value>LocalMode.Full)return;
            try{
                string tmp=pref+"."+Guid.NewGuid().ToString("N")+".tmp";
                Directory.CreateDirectory(Path.GetDirectoryName(pref));
                try{
                    File.WriteAllText(tmp,value.ToString().ToLowerInvariant());
                    if(File.Exists(pref))File.Replace(tmp,pref,null,true);else File.Move(tmp,pref);
                }finally{if(File.Exists(tmp))File.Delete(tmp);}
                preferenceError="";
            }catch{preferenceError="偏好未保存，本次有效";}
            lock(gate){
                mode=value;failedTier=0;available=0;Reset(value==LocalMode.Rules);
                info=value==LocalMode.Rules?"基础规则 · 不启动模型":"正在检查本地组件";
            }
        }
        internal void Pause(bool state){lock(gate){paused=state;Reset(state);}}
        internal void Clear(){lock(gate){Reset(true);}}
        internal void Forget(string key){
            lock(gate){
                string stamp;
                if(latest.TryGetValue(key,out stamp))completed.Remove(stamp);
                queue.RemoveAll(w=>w.Key==key);latest.Remove(key);
                foreach(var k in web.Where(kv=>kv.Value.Key==key).Select(kv=>kv.Key).ToArray())web.Remove(k);
            }
        }
        void Reset(bool erase){
            revision++;
            if(erase){queue.Clear();latest.Clear();web.Clear();completed.Clear();}
            // Aborting a pending TLS request may wait for system I/O.
            // The revision check takes effect immediately on the UI thread.
            var pending=loading;
            if(pending!=null)ThreadPool.QueueUserWorkItem(_=>{
                try{pending.Cancel();}catch(ObjectDisposedException){}catch(AggregateException){}
            });
            wake.Set();
        }
        internal void Retry(){lock(gate){failedTier=0;available=0;Reset(false);}}
        internal void Capture(Report r,Observation o){
            if(stopped||paused||unsupported||mode==LocalMode.Rules||r.At.ToUniversalTime()<DateTime.UtcNow.AddDays(-7))return;
            try{
                var job=LocalWork.Make(r,o);
                if(job==null)return;
                // Wait until this revision has passed the UI's deletion
                // check. The archive itself stays on the dispatcher thread.
                job.AwaitingAcceptance=true;
                r.LocalStamp=job.Stamp;
                Add(job);
            }catch(RegexMatchTimeoutException){}catch(ArgumentException){}
        }
        void Track(string key,string stamp){
            if(latest.Count>=1024){
                var keep=new HashSet<string>(queue.Select(j=>j.Key));
                if(current!=null)keep.Add(current.Key);
                foreach(var item in web.Values)keep.Add(item.Key);
                foreach(var k in latest.Keys.Where(k=>!keep.Contains(k)).Take(512).ToList())latest.Remove(k);
            }
            latest[key]=stamp;
            queue.RemoveAll(j=>j.Key==key&&j.Stamp!=stamp);
        }
        internal void Add(LocalWork work){
            lock(gate){
                if(stopped||paused||unsupported||mode==LocalMode.Rules)return;
                Track(work.Key,work.Stamp);
                if(completed.ContainsKey(work.Stamp)||current!=null&&current.Stamp==work.Stamp||
                    queue.Any(j=>j.Stamp==work.Stamp))return;
                queue.RemoveAll(j=>j.Key==work.Key);
                queue.Add(work);
                queue.Sort((a,b)=>b.Ticks.CompareTo(a.Ticks));
                // Limit only the startup backlog. Live turns from a busy
                // project may still queue while the user is playing.
                var old=queue.Where(j=>j.Group==work.Group&&j.Ticks<historyCutoff).Skip(5).ToList();
                foreach(var job in old)queue.Remove(job);
                if(queue.Count>96)queue.RemoveRange(96,queue.Count-96);
                if(!work.AwaitingAcceptance)wake.Set();
            }
        }
        // The extension sends a transient digest, never the conversation.
        // If the already supported visible-page reader sees the very same
        // question AND answer it can supply them to the local worker.
        sealed class WebJoin{
            internal string Key,Stamp,Group;
            internal long Ticks;
            internal DateTime Expires;
            internal bool Ambiguous;
        }
        static readonly Regex Clean=LocalText.Re(@"\s");
        internal static string PairKey(string q,string a){
            if(q.Length>8192||a.Length>12000)return "";
            var left=Clean.Replace(q,"");var right=Clean.Replace(a,"");
            return left.Length<3||right.Length<10?"":Data.Hash("local-v1|"+left.Length.ToString(System.Globalization.CultureInfo.InvariantCulture)+"|"+left+"|"+right);
        }
        void PruneLinks(){
            var now=DateTime.UtcNow;
            foreach(var key in web.Where(kv=>kv.Value.Expires<=now).Select(kv=>kv.Key).ToList())web.Remove(key);
        }
        internal bool NeedScreen(){
            if(stopped||paused||unsupported||mode==LocalMode.Rules)return false;
            lock(gate){PruneLinks();if(!web.Values.Any(x=>!x.Ambiguous))return false;}
            return machine().Available(mode)>0;
        }
        internal void MatchVisible(Observation o){
            if(o.Live||o.Partial||o.Source!="网页")return;
            var id=PairKey(o.Prompt,o.Answer);
            if(id=="")return;
            lock(gate){
                WebJoin w;
                if(!web.TryGetValue(id,out w)||w.Ambiguous||w.Expires<DateTime.UtcNow)return;
                web.Remove(id);
                Add(new LocalWork{Key=w.Key,Group=w.Group,Stamp=w.Stamp,Ticks=w.Ticks,Enqueued=DateTime.UtcNow,
                    Prompt=o.Prompt,Answer=o.Answer,Inherited=o.Stats.LocalRules});
            }
        }
        internal void Attach(Report r){
            if(stopped||paused||unsupported||mode==LocalMode.Rules||!ProjectArchive.Completed(r)||r.MetadataOnly)return;
            lock(gate){
                if(r.WebLink!=""&&r.Source=="网页"){
                    var key=r.RecordKey;
                    r.LocalStamp=Data.Hash(key+"|"+r.WebLink);
                    Track(key,r.LocalStamp);
                    PruneLinks();
                    foreach(var token in web.Where(t=>t.Value.Key==key&&t.Key!=r.WebLink).Select(t=>t.Key).ToArray())web.Remove(token);
                    WebJoin prior;
                    if(web.TryGetValue(r.WebLink,out prior)&&prior.Key!=key)prior.Ambiguous=true;
                    else if(web.Count<32&&!completed.ContainsKey(r.LocalStamp))
                        web[r.WebLink]=new WebJoin{Key=key,Stamp=r.LocalStamp,Group=r.SessionKey,Ticks=r.At.ToUniversalTime().Ticks,
                            Expires=DateTime.UtcNow.AddSeconds(15)};
                }
                LocalReading result;
                if(r.LocalStamp!=""&&completed.TryGetValue(r.LocalStamp,out result))r.Stats.Language=result;
                else if(r.LocalStamp!=""){
                    var job=queue.FirstOrDefault(j=>j.Stamp==r.LocalStamp&&j.Key==r.RecordKey);
                    if(job!=null&&job.AwaitingAcceptance){job.AwaitingAcceptance=false;wake.Set();}
                }
            }
        }
        void Release(){
            var owned=child;child=null;running=0;
            if(owned!=null)owned.Dispose();
        }
        bool Invalid(int rev){return stopped||paused||rev!=Thread.VolatileRead(ref revision);}
        bool Blocked(int rev,int tier){return Invalid(rev)||machine().Available(mode)<tier;}
        bool Load(int tier,int rev){
            using(var cancel=new CancellationTokenSource()){
                lock(gate){if(Invalid(rev))return false;loading=cancel;}
                try{
                    info="校验本地组件";
                    using(var timer=new Timer(state=>{
                        try{if(Blocked(rev,tier))cancel.Cancel();}catch(ObjectDisposedException){}catch(AggregateException){}
                    },null,1200,1200)){
                        if(strictLocal){
                            if(pack.Check(tier==2)<tier)throw new InvalidDataException("offline");
                        }else pack.Prepare(tier==2,s=>info=s,cancel.Token);
                    }
                    lock(gate){
                        if(Invalid(rev)||cancel.IsCancellationRequested)return false;
                        available=tier;
                    }
                    return true;
                }catch{
                    lock(gate){if(!Invalid(rev)&&!cancel.IsCancellationRequested)failedTier=tier;}
                    return false;
                }finally{lock(gate){loading=null;}}
            }
        }
        int Effective(int limit){
            lock(gate)return failedTier==0?limit:Math.Min(limit,failedTier-1);
        }
        static string TierName(int level){return level==2?"语义与推断":level==1?"语义":"基础规则";}
        internal static string Recommendation(MachineState device,LocalMode choice){
            int target=device.Target(choice);
            if(choice==LocalMode.Rules)return "基础规则 · 不启动模型";
            if(device.Blocked)return "此平台使用基础规则";
            if(target==0)return "内存较小 · 使用基础规则";
            if(device.FullScreen)return "游戏或全屏 · 已暂缓分析";
            if(device.Available(choice)==0)return "内存保护 · 已暂缓分析";
            return TierName(device.Available(choice));
        }
        int Next(){
            int rev=Thread.VolatileRead(ref revision);
            if(paused||mode==LocalMode.Rules){
                Release();info=paused?"监测已暂停":"基础规则 · 不启动模型";return 4000;
            }
            var hw=machine();
            unsupported=hw.Target(LocalMode.Auto)==0;
            lock(gate){
                var now=DateTime.UtcNow;
                queue.RemoveAll(w=>w.Enqueued<now.AddHours(-6)||w.AwaitingAcceptance&&w.Enqueued<now.AddMinutes(-2));
                PruneLinks();
            }
            int requested=hw.Available(mode);
            if(hw.Target(mode)==0){lock(gate){queue.Clear();web.Clear();}}
            if(requested==0){Release();info=Recommendation(hw,mode);return 2200;}
            int target=Effective(requested);
            if(running>target)Release();
            if(available<target){
                if(!Load(available+1,rev))return 400;
                return 0;
            }
            bool error=target<requested;
            if(target==0){
                Release();info="组件不可用 · 基础规则运行中";
                lock(gate){queue.Clear();web.Clear();}
                return 5000;
            }
            string name=TierName(target);
            string suffix=error?" · 完整组件不可用":requested<hw.Target(mode)?" · 内存保护":"";
            LocalWork job=null;
            lock(gate){
                if(!Invalid(rev))job=queue.FirstOrDefault(w=>!w.AwaitingAcceptance);
                if(job!=null){queue.Remove(job);current=job;}
            }
            if(job==null){
                if(child!=null&&(DateTime.UtcNow-lastUse).TotalMilliseconds>=idleMs)Release();
                info=name+(child!=null?" · 等待回复":" · 按需加载")+suffix;
                return child==null?3000:Math.Min(1000,idleMs);
            }
            bool again=false;
            try{
                if(child==null||running!=target){
                    Release();info="加载"+name;
                    child=new LocalChild(target,()=>Blocked(rev,target),testExe,testDir);running=target;
                }
                info=name+" · 核对中"+suffix;
                var result=child.Review(job,()=>Blocked(rev,target));
                if(Blocked(rev,target)){again=true;Release();return 250;}
                lastUse=DateTime.UtcNow;
                lock(gate){
                    string stamp;
                    if(!Invalid(rev)&&latest.TryGetValue(job.Key,out stamp)&&stamp==job.Stamp&&result!=null){
                        if(completed.Count>=512)completed.Clear();
                        completed[job.Stamp]=result;
                        deliver(job.Key,job.Stamp,result);
                    }
                }
            }catch(OperationCanceledException){again=true;Release();}
             catch{
                Release();
                lock(gate){if(!Invalid(rev))failedTier=target;}
                again=true;info="本地分析未启动 · 使用基础规则";
            }finally{
                lock(gate){
                    current=null;
                    string stamp;
                    if(again&&!paused&&!stopped&&mode!=LocalMode.Rules&&latest.TryGetValue(job.Key,out stamp)&&stamp==job.Stamp)
                        Add(job);
                }
            }
            return 100;
        }
        void Run(){
            try{
                while(!stopped){
                    int delay=2000;
                    try{delay=Next();}catch{Release();info="本地核验已回退到基础规则";delay=5000;}
                    if(delay>0&&!stopped)wake.WaitOne(delay);
                }
            }finally{Release();}
        }
        public void Dispose(){
            lock(gate){if(stopped)return;stopped=true;Reset(true);}
            if(!thread.IsAlive||thread.Join(1800))wake.Dispose();
        }
    }
}
