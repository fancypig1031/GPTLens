using System;
using System.Collections.Generic;
using System.Linq;

namespace Lens {
    // This is an efficiency comparison, not a measurement of the plan's
    // undisclosed cap. Work is expressed in uncached-input equivalents, using
    // only ratios from OpenAI's standard rate card. Never add reasoning twice.
    internal sealed class QuotaTrend {
        public const int RecentCount=3,MinimumHistory=4;
        public int PriorCount,CurrentCount;
        public double Prior,PriorRaw,Current,Deviation;
        public bool Warning,Unstable,LowYield,Gap,PeerLow,Joint,BelowReference;
        public DateTime RecentFrom,RecentTo;
        public string ReviewId="";
        public double RecentUpper;
        public QuotaEstimate Estimate=new QuotaEstimate();
        public string Model="";
        public bool Ready {get{return PriorCount>=MinimumHistory&&CurrentCount>=RecentCount&&Prior>0;}}
        public double Change {get{return Ready?(Current/Prior-1)*100:0;}}
        public string Status {get{
            if(Warning)return "疑似缩水";
            if(Gap)return "共享消耗待核";
            if(LowYield||PeerLow)return "本机用量偏低，待核对";
            if(BelowReference)return "低于同档参考，待核对";
            if(!Ready)return Estimate.Single?"已估算，积累对照中":"样本积累中";
            return Unstable||Estimate.Wide?"波动较大":"未见缩水迹象";
        }}
        // Published snapshots are shared with the log worker. UI conclusions
        // are independent copies and do not alter the original observations.
        public QuotaTrend Review(PeerReport peers,string exclusive){
            var result=(QuotaTrend)MemberwiseClone();
            bool knownSpeed=Estimate.Tier=="standard"||Estimate.Tier=="default";
            bool strong=peers!=null&&peers.Reliable&&RecentUpper>0&&CurrentCount==RecentCount&&
                !Gap&&Estimate.Model=="gpt-6.3-astra"&&knownSpeed;
            result.PeerLow=strong&&RecentUpper<peers.Current*.65;
            result.BelowReference=peers!=null&&peers.Included>=3&&(knownSpeed||Estimate.Tier=="")&&
                Estimate.Model=="gpt-6.3-astra"&&Estimate.Single&&Estimate.EquivalentPoint<peers.Mid*.7;
            result.Joint=strong&&LowYield&&peers.Falling;
            result.Warning=result.Joint||(!Gap&&(LowYield||result.PeerLow)&&ReviewId!=""&&exclusive==ReviewId);
            if(result.Warning)result.Estimate=Estimate.Rebase(RecentFrom,RecentTo);
            return result;
        }
        public QuotaTrend BalanceOnly(bool gap){
            return new QuotaTrend{Estimate=Estimate,Model=Model,Gap=gap};
        }

        internal static double Work(string model,Dictionary<string,object> usage){
            return Work(model,Metrics.Num(usage,"input_tokens"),Metrics.Num(usage,"cached_input_tokens"),
                Metrics.Num(usage,"output_tokens"));
        }
        internal static double Work(string model,long input,long cached,long output){
            double factor,outputWeight=5;
            switch(model){
                case "gpt-6.3-astra":case "gpt-6.2-astra":case "gpt-6.2-sol":
                case "gpt-6.1-sol":case "gpt-6.1-terra":factor=.05;break;
                case "gpt-6-astra":case "gpt-6-sol":case "gpt-6-luna":factor=.1;break;
                case "gpt-5.6-sol":case "gpt-5.6-terra":case "gpt-5.6-luna":
                    factor=.1;outputWeight=6;break;
                case "gpt-5.3-codex":case "gpt-5.2":
                    factor=.1;outputWeight=8;break;
                default:return -1;
            }
            if(input<0||cached<0||cached>input||output<0||input+output==0)return -1;
            return input-cached+cached*factor+output*outputWeight;
        }

        public static QuotaTrend Compare(List<QuotaPoint> rows,QuotaWindow target){
            var t=new QuotaTrend();
            if(rows.Count==0)return t;
            var latest=rows[rows.Count-1];
            if(latest.State.Plan=="")return t;
            int start=rows.Count-1;
            while(start>0&&rows[start-1].State.Plan==latest.State.Plan&&
                rows[start-1].State.Windows.Length==latest.State.Windows.Length&&
                rows[start-1].State.Window(target.Minutes)!=null)start--;
            var priorPeriods=new List<QuotaStep>();
            var meter=new StepMeter();
            QuotaWindow period=null;
            DateTime last=DateTime.MinValue,highAt=DateTime.MinValue;
            double high=0;
            int run=0,periodStart=start;
            QuotaPoint lastWork=null;
            for(int i=start;i<rows.Count;i++){
                var row=rows[i];var w=row.State.Window(target.Minutes);
                if(w==null)continue;
                var at=row.State.At;
                if(row.Work!=0)lastWork=row;
                bool newPeriod=!w.SamePeriod(period);
                bool echo=w.Used<high&&high-w.Used<=1&&(at-highAt).TotalSeconds<=90;
                bool rollback=w.Used<high&&!echo;
                bool idle=(at-last).TotalMinutes>10;
                bool missing=w.Used>high&&(idle||row.Work<=0);
                if(newPeriod||idle||missing||rollback||w.Reset<=at){
                    bool reset=newPeriod||rollback&&high-w.Used>1;
                    if(reset){
                        // A genuine reset can supply history. Unexplained early
                        // refills or a possible account switch cannot.
                        if(newPeriod&&period!=null&&(period.Reset-at).TotalSeconds<=90)
                            priorPeriods.AddRange(meter.Points);
                        else priorPeriods.Clear();
                        period=w;periodStart=i;meter.Reset();
                    }else meter.Break(missing);
                    run++;high=reset?w.Used:Math.Max(high,w.Used);highAt=last=at;
                    continue;
                }
                last=at;
                int before=meter.Interrupted;
                meter.Add(row,w.Used,w.Used>high,run);
                if(meter.Interrupted>before)run++;
                if(w.Used>high){high=w.Used;highAt=at;}
            }
            t.Gap=meter.PendingGap;
            if(lastWork==null||lastWork.Work<0)return t;
            var est=t.Estimate;
            t.Model=est.Model=lastWork.Model;est.Tier=lastWork.Tier;
            for(int i=periodStart;i<rows.Count;i++){
                var p=rows[i];
                if(p.Work<=0||p.Model!=est.Model||p.Tier!=est.Tier)continue;
                est.RecordedRaw+=p.Raw;est.RecordedEquivalent+=p.Work;est.RecordedCalls++;
            }
            Func<QuotaStep,bool> match=p=>p.Model==est.Model&&p.Tier==est.Tier;
            // Every observation uses the same per-percentage-point rate.
            // A large change does not get extra votes in the trend test.
            var recent=meter.Points.AsEnumerable().Reverse().TakeWhile(p=>p.Run==run&&match(p)).Take(RecentCount).ToArray();
            var older=priorPeriods.Where(match).Reverse().Take(80).ToArray();
            var history=older.Length>=MinimumHistory?older:older.Concat(meter.Points.Where(match).Except(recent)).Take(40).ToArray();
            t.PriorCount=history.Length;
            t.Prior=Baseline.Median(history.Select(p=>p.Rate));
            t.PriorRaw=Baseline.Median(history.Select(p=>p.RawRate));
            t.Deviation=t.Prior>0?Baseline.Median(history.Select(p=>Math.Abs(p.Rate-t.Prior)))/t.Prior:1;
            est.Measure(meter,t.PriorCount>=MinimumHistory&&t.Deviation<=.18?t.Prior:0);
            if(t.Gap||high>=100||recent.Length==0)return t;
            t.CurrentCount=recent.Length;
            t.Current=Baseline.Median(recent.Select(p=>p.Rate));
            t.RecentUpper=recent.Max(p=>p.Rate);
            t.RecentFrom=recent.Last().From;t.RecentTo=recent.First().To;
            t.ReviewId=Data.Hash(latest.State.Plan+"|"+target.Minutes+"|"+lastWork.Model+"|"+lastWork.Tier+
                "|"+t.RecentFrom.Ticks+"|"+t.RecentTo.Ticks+"|"+t.Current+"|"+t.RecentUpper);
            if(!t.Ready)return t;
            double threshold=Math.Max(.30,3*1.4826*t.Deviation);
            t.LowYield=t.Deviation<=.18&&recent.All(p=>p.Rate<=t.Prior*(1-threshold));
            t.Unstable=!t.LowYield&&(t.Deviation>.18||t.Change<=-20||recent.Any(p=>p.Rate<=t.Prior*.7));
            return t;
        }
    }
}
