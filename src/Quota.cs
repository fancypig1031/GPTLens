using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Lens {
    internal sealed class QuotaWindow {
        public int Minutes;
        public double Used;
        public DateTime Reset;
        public QuotaTrend Trend=new QuotaTrend();
        public double Left {get{return 100-Used;}}
        public string Label {get{return Minutes==10080?"周":Minutes==1440?"日":Minutes%60==0?Minutes/60+" 小时":Minutes+" 分钟";}}
        public string Short {get{return Minutes==10080?"周":Minutes==1440?"日":Minutes%60==0?Minutes/60+"h":Minutes+"m";}}
        public bool SamePeriod(QuotaWindow b){
            return b!=null&&Minutes==b.Minutes&&Math.Abs((Reset-b.Reset).TotalSeconds)<=90;
        }
        public QuotaWindow Copy(){
            return new QuotaWindow{Minutes=Minutes,Used=Used,Reset=Reset};
        }
    }

    // A single account observation. Primary and secondary are simultaneous
    // limits, not two balances to add up. Only the general Codex bucket applies.
    internal sealed class QuotaState {
        public DateTime At;
        public string Plan="";
        public QuotaWindow[] Windows=new QuotaWindow[0];
        public bool Direct;
        public int Resets=-1;
        public DateTime ResetCreditExpiry;
        public QuotaWindow Window(int minutes){
            foreach(var w in Windows)if(w.Minutes==minutes)return w;
            return null;
        }
        public QuotaWindow Tightest(DateTime now){
            return Windows.Where(w=>w.Reset>now).OrderBy(w=>w.Left).ThenBy(w=>w.Minutes).FirstOrDefault();
        }
        public QuotaWindow Focus(DateTime now){
            return Windows.FirstOrDefault(w=>w.Reset>now&&w.Trend.Warning)??
                Windows.FirstOrDefault(w=>w.Reset>now&&w.Minutes==10080)??Tightest(now);
        }
        static DateTime Unix(long seconds){
            return seconds<1||seconds>253402300799L?DateTime.MinValue:
                new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc).AddSeconds(seconds).ToLocalTime();
        }
        static QuotaWindow ReadWindow(Dictionary<string,object> json,bool rpc,DateTime at){
            if(json==null)return null;
            var raw=json.Get(rpc?"usedPercent":"used_percent");
            if(!(raw is int||raw is long||raw is decimal||raw is double))return null;
            double used=Convert.ToDouble(raw,CultureInfo.InvariantCulture);
            long mins=Metrics.Num(json,rpc?"windowDurationMins":"window_minutes");
            var reset=Unix(Metrics.Num(json,rpc?"resetsAt":"resets_at"));
            if(!(used>=0&&used<=100)||mins<1||mins>60*24*366||reset==DateTime.MinValue||
                (reset-at).TotalMinutes>mins+5)return null;
            return new QuotaWindow{Used=used,Minutes=(int)mins,Reset=reset};
        }
        internal static QuotaState Parse(Dictionary<string,object> limits,DateTime at,bool rpc=false,bool keyed=false){
            if(limits==null)return null;
            var id=limits.Str(rpc?"limitId":"limit_id");
            if(id!="codex"&&!(keyed&&id==""))return null;
            var plan=limits.Str(rpc?"planType":"plan_type").ToLowerInvariant();
            if(!Regex.IsMatch(plan,@"\A[a-z0-9_-]{1,32}\z"))plan="";
            var windows=new List<QuotaWindow>(2);
            foreach(var key in new[]{"primary","secondary"}){
                var w=ReadWindow(limits.Obj(key),rpc,at);
                if(w!=null&&!windows.Any(x=>x.Minutes==w.Minutes))windows.Add(w);
            }
            return windows.Count==0?null:new QuotaState{At=at,Plan=plan,Windows=windows.ToArray(),Direct=rpc};
        }
        internal static QuotaState FromAccount(Dictionary<string,object> result,DateTime at){
            var byId=result.Obj("rateLimitsByLimitId");
            var state=byId!=null&&byId.Count>0?Parse(byId.Obj("codex"),at,true,true):Parse(result.Obj("rateLimits"),at,true);
            if(state==null)return null;
            var credits=result.Obj("rateLimitResetCredits");
            long n=Metrics.Num(credits,"availableCount");
            if(n>=0&&n<=100000)state.Resets=(int)n;
            var rows=credits.Get("credits") as object[];
            if(rows!=null&&state.Resets==1){
                var active=rows.OfType<Dictionary<string,object>>().Where(x=>x.Str("status")=="available").ToArray();
                if(active.Length==1)state.ResetCreditExpiry=Unix(Metrics.Num(active[0],"expiresAt"));
            }
            return state;
        }
    }

    internal sealed class QuotaPoint {
        public QuotaState State;
        public string Key,Model,Tier,ReceiptKey;
        public long Input,Cache,Raw;
        public double Work;
    }

    // Confined to the existing log worker. The UI only sees completed snapshots.
    // A replay, a copied file and concurrent projects must not add percentages.
    internal sealed class QuotaMonitor {
        const int MaxPoints=60000;
        readonly HashSet<string> keys=new HashSet<string>(StringComparer.Ordinal);
        readonly HashSet<string> receipts=new HashSet<string>(StringComparer.Ordinal);
        readonly List<QuotaPoint> points=new List<QuotaPoint>();
        readonly Queue<QuotaState> independent=new Queue<QuotaState>();
        bool dirty,unordered;
        DateTime lastTrim;
        public volatile QuotaState Latest;
        public int Count {get{return points.Count;}}
        // An account refresh can witness a debit before the next desktop
        // request. Remember this boundary on the log worker so the next
        // request cannot be charged for it. Never manufacture token counts.
        public void RememberDebit(QuotaState direct){
            var current=Latest;
            if(direct==null||!direct.Direct||current==null||direct.At<=current.At||
                current.Plan==""||current.Plan!=direct.Plan||direct.Windows.Length!=current.Windows.Length||
                !direct.Windows.All(w=>w.SamePeriod(current.Window(w.Minutes))&&w.Used>=current.Window(w.Minutes).Used)||
                !direct.Windows.Any(w=>w.Used>current.Window(w.Minutes).Used))return;
            lock(independent)independent.Enqueue(direct);
        }
        public void Observe(string session,DateTime at,Dictionary<string,object> limits,string model,string tier,
                            Dictionary<string,object> usage,long total,long previous,QuotaReceipt receipt=null){
            var now=DateTime.Now;
            if(at<now.AddDays(-90)||at>now.AddMinutes(2))return;
            var state=QuotaState.Parse(limits,at);
            if(state==null)return;
            string key=session+"|"+at.Ticks+"|"+total;
            if(!keys.Add(key))return;
            long input=Metrics.Num(usage,"input_tokens"),cache=Metrics.Num(usage,"cached_input_tokens"),
                output=Metrics.Num(usage,"output_tokens");
            string receiptKey=null;
            double work;
            // The event may be a zero-work compaction snapshot right after a
            // real request. Prefer that request's itemized usage exactly once.
            if(receipt!=null&&receipt.Matches(at,input,cache,output,total,previous)){
                if(receipts.Add(receipt.Key)){
                    receiptKey=receipt.Key;
                    input=receipt.Input;cache=receipt.Cache;output=receipt.Output;
                    model=receipt.Model;
                    work=QuotaTrend.Work(model,input,cache,output);
                }else work=0;
            }else{
                work=total<0||total<previous?-1:total==previous?0:QuotaTrend.Work(model,input,cache,output);
                if(work>0&&previous>=0&&total-previous!=input+output)work=-1;
                if(receipt!=null&&work>0)work=-1; // divergent records cannot be summed
            }
            if(points.Count>0&&points[points.Count-1].State.At>=at)unordered=true;
            points.Add(new QuotaPoint{Key=key,State=state,Model=model,Tier=tier,Work=work,ReceiptKey=receiptKey,
                Input=work>0?input:0,Cache=work>0?cache:0,Raw=work>0?input+output:0});
            dirty=true;
            if(points.Count>=MaxPoints+5000)Trim(now);
        }
        void Sort(){
            if(!unordered)return;
            points.Sort((a,b)=>a.State.At!=b.State.At?a.State.At.CompareTo(b.State.At):String.CompareOrdinal(a.Key,b.Key));
            unordered=false;
        }
        void Trim(DateTime now){
            Sort();
            var start=now.AddDays(-90);
            int drop=Math.Max(0,points.Count-MaxPoints);
            while(drop<points.Count&&points[drop].State.At<start)drop++;
            for(int i=0;i<drop;i++){
                keys.Remove(points[i].Key);
                if(points[i].ReceiptKey!=null)receipts.Remove(points[i].ReceiptKey);
            }
            if(drop>0)points.RemoveRange(0,drop);
            lastTrim=now;
        }
        public void Publish(DateTime now){
            lock(independent)while(independent.Count!=0){
                var marker=independent.Dequeue();
                string k="account|"+marker.At.Ticks;
                if(!keys.Add(k))continue;
                points.Add(new QuotaPoint{Key=k,State=marker,Work=0,Model="",Tier=""});
                dirty=true;unordered=true;
            }
            if(!dirty&&now<lastTrim.AddHours(1))return;
            if(points.Count>MaxPoints||now>=lastTrim.AddHours(1))Trim(now);
            dirty=false;
            if(points.Count==0){Latest=null;return;}
            Sort();
            var end=points[points.Count-1].State;
            var current=new QuotaState{At=end.At,Plan=end.Plan,Direct=end.Direct,Windows=end.Windows.Select(w=>w.Copy()).ToArray()};
            if(end.Plan!="")foreach(var w in current.Windows)w.Trend=QuotaTrend.Compare(points,w);
            Latest=current;
        }

        // A direct read is never a token observation. Only reuse a comparison
        // when we can match the same plan and reset boundary with a recent log.
        public static QuotaState Merge(QuotaState local,QuotaState direct){
            if(direct==null||local!=null&&local.At>direct.At)return local;
            var view=new QuotaState{Direct=true,At=direct.At,Plan=direct.Plan,Resets=direct.Resets,
                ResetCreditExpiry=direct.ResetCreditExpiry,Windows=direct.Windows.Select(w=>w.Copy()).ToArray()};
            if(local!=null&&local.Plan!=""&&local.Plan==view.Plan&&local.Windows.Length==view.Windows.Length){
                foreach(var window in view.Windows){
                    var before=local.Window(window.Minutes);
                    if(!window.SamePeriod(before)||window.Used<before.Used)continue;
                    if((view.At-local.At).TotalMinutes<=15&&window.Used==before.Used)window.Trend=before.Trend;
                    else window.Trend=before.Trend.BalanceOnly(window.Used>before.Used||before.Trend.Gap);
                }
            }
            return view;
        }
    }
}
