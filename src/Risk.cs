using System;
using System.Collections.Generic;
using System.Linq;

namespace Lens {
    // Evidence scores, not probabilities. Correlated signals share a group and
    // loss within that group cannot be counted multiple times.
    internal static class Risk {
        static double Clamp(double x){return Math.Max(0,Math.Min(1,x));}
        static double Merge(params double[] xs){return 1-xs.Aggregate(1.0,(p,x)=>p*(1-Clamp(x)));}
        static int Points(double n){return (int)Math.Round(Clamp(n)*100);}
        static double Proximity(double a,double b,double offset){return (Math.Min(a,b)+offset)/(Math.Max(a,b)+offset);}
        static double Similarity(Sample x,Sample y){
            double p=Proximity(x.Ask,y.Ask,36);
            double n=Proximity(x.Calls,y.Calls,1);
            return Math.Sqrt(p*n)*(x.Kind==y.Kind?1:.55);
        }
        static double HistoryConfidence(Sample x,List<Sample> peers){
            if(peers.Count==0)return 0;
            double effective=peers.Sum(y=>Similarity(x,y)*Math.Pow(.5,(x.Time-y.Time)/(30.0*TimeSpan.TicksPerDay)));
            double[] observed=peers.Select(y=>y.Output>=0?y.Output:y.Size).Where(v=>v>0).ToArray();
            if(observed.Length==0)return 0;
            double mid=Baseline.Median(observed);
            double dispersion=Baseline.Median(observed.Select(v=>Math.Abs(v-mid)))/mid;
            return (1-Math.Exp(-effective/7))/(1+dispersion);
        }
        static double Deficit(double v,IEnumerable<double> series,double floor){
            double[] a=series.Where(t=>t>=0).ToArray();
            double mid=Baseline.Median(a);
            if(v<0||a.Length<5||mid<floor||v>=mid)return 0;
            double rank=(a.Count(t=>t<v)+.5*a.Count(t=>t==v))/a.Length;
            return Clamp(1-v/mid)*Clamp(1-rank/.4);
        }
        internal static double Share(Sample sample){
            return sample.Output>0&&sample.Reason>=0&&sample.Reason<=sample.Output?sample.Reason/sample.Output:-1;
        }
        static double Outlier(double value,IEnumerable<double> series){
            var values=series.Where(v=>v>0).ToArray();
            if(value<=0||values.Length<5)return 0;
            double mid=Baseline.Median(values);
            double mad=Baseline.Median(values.Select(v=>Math.Abs(v-mid)));
            return Clamp((Math.Abs(value-mid)/Math.Max(.15*mid,1.4826*mad)-2.5)/3);
        }
        internal static void Calculate(Report r,Sample x,Decision d,List<Sample> checks){
            if(r.Live||r.Partial)return;
            var peers=d.Peers;
            var history=HistoryConfidence(x,peers);
            double coverage=new[]{x.Reason,x.Output,x.First,x.Speed,x.Visible}.Count(v=>v>=0)/5.0;
            bool verified=r.Pass+r.Fail>0;
            bool invalid=r.Status=="疑似重复"||r.Status=="需复核";
            // A provider can report the same ID for two different behaviors.
            // Only independently observable results contribute to this score.
            // Several subchecks in one reply share errors, so discount them.
            double depth=verified?Math.Sqrt(r.Pass+r.Fail):0;
            double direct=r.FormatOnly?.12:verified?1-Math.Exp(-depth/2):0;
            if(x.Series=="rule/language"||x.Series=="rule/limit")direct*=.5;
            double command=r.Stats.CheckExit<0?0:r.Stats.CheckType=="测试"?.28:
                r.Stats.CheckType=="构建"?.18:r.Stats.CheckType=="静态检查"?.14:.10;
            double independent=Math.Max(Math.Max(direct,command),invalid?.12:0);
            var recent=checks.Where(v=>v.Key!=x.Key&&v.Series==x.Series&&x.Outcome>=0).Take(9).ToList();
            double effective=recent.Sum(v=>Math.Pow(.5,(x.Time-v.Time)/(7.0*TimeSpan.TicksPerDay)));
            double consistency=recent.Count==0?0:recent.Take(2).Average(v=>1-Math.Abs(v.Outcome-x.Outcome)/5.0);
            double priorPart=(1-Math.Exp(-effective/4))*(.3+.7*consistency)*(command>0&&direct==0?.25:.82);
            double historyPart=peers.Count<5?0:.28*history*coverage;
            var parts=new List<string>();
            if(independent>0)parts.Add(direct>0?"本条核验":command>0?"命令结果":"文本异常");
            if(priorPart>0)parts.Add(recent.Count+" 次同类核验");
            if(historyPart>0)parts.Add(peers.Count+" 条同类用量（弱）");
            d.Reliability=Points(Merge(independent,priorPart,historyPart));
            d.SupportText=parts.Count==0?"缺少独立能力证据":String.Join(" · ",parts);
            var reasons=new List<string>();
            double error=r.Fail==0?0:r.FormatOnly?.31:x.Test>=0?.20+.64*r.Fail/5.0:.48;
            if(error>0)reasons.Add(r.FormatOnly?"格式失败":"本条校验失分");
            if(invalid){error=Math.Max(error,.35);reasons.Add("内容异常");}
            if(r.Stats.CheckExit>0){error=Math.Max(error,.24);reasons.Add("命令失败");}
            double reasoning=Deficit(x.Reason,peers.Select(v=>v.Reason),20);
            double share=Deficit(Share(x),peers.Select(Share),.02);
            double volume=Math.Max(Deficit(x.Output,peers.Select(v=>v.Output),160),
                Deficit(x.Length,peers.Where(y=>(y.Visible>0)==(x.Visible>0)).Select(v=>v.Length),80));
            double joint=Math.Sqrt(reasoning*volume);
            double timing=Math.Max(Outlier(x.First,peers.Select(v=>v.First)),Outlier(x.Speed,peers.Select(v=>v.Speed)));
            // A timing outlier can only corroborate a joint deficit, never create one.
            if(joint>0)joint=Clamp(joint*(1+.12*share+.05*timing));
            double deviation=joint*(.26+.36*history);
            if(deviation>.02)reasons.Add("推理与输出同时偏低");
            if(deviation>.02&&share>.5)reasons.Add("推理占比也偏低");
            if(deviation>.02&&timing>.5)reasons.Add("耗时偏离（弱参考）");
            double bad=recent.Take(2).Where(v=>v.Outcome>=0&&v.Outcome<5).Sum(v=>Math.Exp(-(x.Time-v.Time)/(7.0*TimeSpan.TicksPerDay)));
            double repeated=(r.Fail>0?.33:verified?.035:.12)*Clamp(bad/2);
            if(repeated>.02)reasons.Add("近期失分");
            double relative=0;
            var scores=peers.Where(v=>v.Test>=0&&!v.FormatOnly).Select(v=>(double)v.Test).ToArray();
            if(x.Test>=0&&!x.FormatOnly&&scores.Length>=3){
                double upper=Baseline.Median(scores.OrderByDescending(v=>v).Take(Math.Max(2,(scores.Length+3)/4)));
                double mid=Baseline.Median(scores);
                relative=.45*Clamp((mid-x.Test)/4);
                if(scores.Length>=5){
                    relative=Math.Max(relative,.20*Clamp((upper-x.Test)/4));
                    d.Explanation+=" 历史较好成绩的中位数 "+upper.ToString("0.#")+"/5。";
                }
            }
            if(relative>0)reasons.Add("自测下降");
            // Speed, latency and token count alone never imply a downgrade.
            bool enough=verified||invalid||r.Stats.CheckExit>=0||deviation>.02||
                (peers.Count>=5&&history>.08&&coverage>=.6&&x.Reason>=0&&x.Output>=0)||repeated>.02;
            if(!enough){d.RiskText="缺少可直接验证的结果，未计算能力风险。";return;}
            d.Risk=Points(Merge(error,Math.Max(deviation,relative),repeated));
            d.RiskText=reasons.Count==0?"可检查的指标正常。":"风险依据  ·  "+String.Join("、",reasons);
            if(d.Risk>=60)d.Tone="alert";
            else if(d.Risk>=30&&d.Tone!="alert")d.Tone="warn";
        }
    }
}
