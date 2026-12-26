using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;

namespace Lens {
    // One score per completed reply, even if several tests were retried. For
    // ordinary replies pass/fail is binary. A benchmark uses its whole score.
    internal static class AbilityTrend {
        // Exact one-sided lower-tail permutation test. Ties count against a
        // decline. The window is always 3 recent vs up to 9 immediately prior
        // comparable replies. No search for a particularly favorable split.
        internal static double LowerTail(int[] scores){
            if(scores==null||scores.Length<6||scores.Length>12)return 1;
            int recent=scores[0]+scores[1]+scores[2],total=0,extreme=0;
            for(int i=0;i<scores.Length-2;i++)
                for(int j=i+1;j<scores.Length-1;j++)
                    for(int k=j+1;k<scores.Length;k++){
                        total++;
                        if(scores[i]+scores[j]+scores[k]<=recent)extreme++;
                    }
            return extreme/(double)total;
        }
        // A disjoint reference of 6-12 independent tasks, then up to 8
        // observations in time order. A small allowance discounts noise.
        static void Accumulate(Sample x,Decision d,List<Sample> matched){
            if(matched.Count<10)return;
            var list=new[]{x}.Concat(matched.Take(19)).ToArray();
            int k=Math.Min(8,list.Length-6);
            double mean=list.Skip(k).Average(s=>s.Outcome/5.0);
            var info=d.Signals;
            info.Watch=k;info.Reference=list.Length-k;
            double loss=0;int misses=0;
            for(int i=k-1;i>=0;i--){
                double score=list[i].Outcome/5.0;
                loss=Math.Max(0,loss+mean-score-.15);
                if(loss<=0)misses=0;else if(score<.8)misses++;
            }
            info.Losses=misses;
            info.Shift=x.Outcome<4&&mean>=.8&&misses>=3&&loss>=2.25;
            info.Drift="独立参考 "+info.Reference+" 条，观察 "+k+" 条，累计偏差 "+
                loss.ToString("0.00",CultureInfo.InvariantCulture)+"。单次失分和已恢复的表现不触发持续提示。";
        }
        public static void Compare(Sample x,Decision d,List<Sample> matched){
            if(x.Outcome<0||x.Series==""||matched.Count<2)return;
            Accumulate(x,d,matched);
            var values=new[]{x.Outcome}.Concat(matched.Take(11).Select(s=>s.Outcome)).ToArray();
            bool test=x.Test>=0;
            int recent=values.Take(3).Sum(),n=values.Length-3;
            d.Trend="近 3 次 "+(test?recent+"/15":(recent/5)+"/3 通过");
            if(n<3){d.TrendNote="同类记录不足 6 次，暂不判定持续下降。";return;}
            int prior=values.Skip(3).Sum();
            double p=LowerTail(values);
            double change=prior/(5.0*n)-recent/15.0;
            d.Trend+=" · 此前 "+(test?prior+"/"+(5*n):(prior/5)+"/"+n+" 通过");
            d.TrendNote="同来源、所选设置、模式和检查类型，每轮仅计一次。单侧置换检验 p = "+
                p.ToString("0.000",CultureInfo.InvariantCulture)+"。连续监测时仅作筛查，无法推断后台身份。";
            d.RecentMisses=values.Take(3).Count(v=>v<5);
            d.Decline=x.Outcome<5&&d.RecentMisses>=2&&prior>=4*n&&change>=.2-1e-9&&p<=.05;
        }
        public static void Summarize(Report r,Sample x,Decision d){
            if(r.Partial||r.Live)return;
            if(d.Decline){
                if(x.Series.StartsWith("command/"))
                    d.Set("检查通过率下降",r.Stats.CheckType+"连续失败，需排查项目或环境问题","warn");
                else if(x.Series=="rule/language"||x.Series=="rule/limit")
                    d.Set("需要复核","同类要求的通过率下降，需核对上下文","warn");
                else if(d.RecentMisses<3)
                    d.Set("同类表现下降","近 3 次有 2 次失分，保留提醒并等待其他证据","warn");
                else d.Set("疑似降智",x.Test>=0?"多轮同类自测成绩下降":"同类要求连续未通过，表现低于之前","alert");
                return;
            }
            if(d.Signals.Shift&&!r.Fallback&&!r.Mixed&&!r.RequestDiff&&!r.Identity.Conflict){
                if(d.Tone!="alert"){
                    bool tool=x.Series.StartsWith("command/");
                    d.Set(tool?"检查持续走低":"同类表现走低","近期 "+d.Signals.Watch+" 条独立任务出现持续失分，需核对原因","warn");
                }
                return;
            }
            if(d.Tone=="alert"||d.Tone=="warn"||d.Tone=="ok")return;
            if(d.Risk<0){
                string reason;
                if(r.MetadataOnly)reason="只有消息标记，无法校验正文";
                else if(r.Source=="桌面"||r.Source=="网页")reason="没有可核验的答案或明确要求";
                else if(d.Count<5)reason="缺少可核验结果，同类记录不足 5 条";
                else reason="未找到可直接核验的任务结果";
                d.Set("暂无法判断",reason,"neutral");
            }else if(x.Outcome<0&&d.Risk==0&&r.Stats.CheckExit<0){
                d.Set("未见异常","同类用量未见异常，答案质量缺少验证","neutral");
            }
        }
    }
}
