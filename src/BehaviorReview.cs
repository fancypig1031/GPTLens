using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;

namespace Lens {
    internal sealed class BehaviorReading {
        public int Examples,Reference,Changed,Domains,RecentChecks,FirstGood,FirstTotal,OlderRate,NewRate;
        public bool Shift,FirstDrop,FollowUp,TextOnly,Broad;
        public string Signals="",StyleTip="",WorkTip="";
        public BehaviorReading(){}
    }

    // Interpret only outcomes from comparable completed turns. A change in
    // presentation is descriptive: it cannot identify a model or prove harm.
    internal static class BehaviorReview {
        static int Activity(WorkSummary w){
            return w==null?0:w.Edits>0?2:w.Commands>0?1:0;
        }
        static bool Similar(Sample a,Sample b){
            if(!TaskSignals.Compatible(a,b)||a.Kind!=b.Kind||a.Scope!=b.Scope||a.Ask<=0||b.Ask<=0)return false;
            if(a.Model==""&&a.Session!=b.Session)return false;
            if(Math.Max(a.Ask,b.Ask)+36>3.0*(Math.Min(a.Ask,b.Ask)+36))return false;
            if(a.Source=="Codex"&&Activity(a.Work)!=Activity(b.Work))return false;
            return true;
        }
        static bool SameProfile(Sample a,Sample b){
            var f=a.Profile;var g=b.Profile;
            return ReplyProfile.Eligible(g)&&f[1]==g[1]&&f[2]==g[2]&&f[3]==g[3]&&
                Math.Max(f[4],g[4])<=4*Math.Min(f[4],g[4]);
        }
        // Median and MAD protect the reference from a small number of
        // atypical answers. Floors limit the influence of near-zero spread.
        static readonly double[] Noise={7,7,10,105,12,18,10,6};
        static readonly int[] Group={0,1,1,0,2,3,2,3};
        static readonly string[] Names={"分段","句式","标记","数字与衔接"};
        static void Fingerprint(Sample x,BehaviorReading b,IEnumerable<Sample> peers,List<Sample> pool){
            if(!ReplyProfile.Eligible(x.Profile)||x.Ask==0||x.Kind=="test"||x.Kind=="check")return;
            var list=new[]{x}.Concat(peers.Where(y=>SameProfile(x,y)).Take(24)).ToArray();
            b.Examples=list.Length-1;
            if(b.Examples<6){
                // A broader *descriptive* comparison is useful at cold start.
                // It is never allowed to flag a shift or alter a check rate.
                if(x.Model==""||x.Kind=="unknown")return;
                var relaxed=pool.Where(y=>x.Kind==y.Kind&&y.Ask>0&&
                    Math.Max(x.Ask,y.Ask)+36<=4.0*(Math.Min(x.Ask,y.Ask)+36)&&SameProfile(x,y)).Take(24).ToArray();
                if(relaxed.Length<6)return;
                b.Broad=true;
                list=new[]{x}.Concat(relaxed).ToArray();
            }
            // Fixed, disjoint windows. No search for a favorable split.
            int k=b.Broad?1:Math.Min(5,Math.Max(1,list.Length-6));
            var prior=list.Skip(k).Select(y=>y.Profile).ToArray();
            b.Reference=prior.Length;
            var unusual=new bool[4];var sustained=new bool[4];
            for(int i=0;i<Noise.Length;i++){
                int slot=6+i;
                double median=Baseline.Median(prior.Select(f=>(double)f[slot]));
                double mad=Baseline.Median(prior.Select(f=>Math.Abs(f[slot]-median)));
                double scale=Math.Max(Noise[i],mad*1.4826);
                // Short texts can move by a whole word or sentence. Require
                // a material difference before adding to either CUSUM.
                double up=0,down=0;
                int pos=0,neg=0;
                for(int t=k-1;t>=0;t--){
                    int[] f=list[t].Profile;
                    double floor=i==3?Noise[i]:Math.Max(Noise[i],1200.0/f[4]);
                    double z=(f[slot]-median)/Math.Max(scale,floor);
                    z=Math.Max(-4,Math.Min(4,z));
                    up=Math.Max(0,up+z-1);down=Math.Max(0,down-z-1);
                    if(t<3){if(z>=1.75)pos++;if(z<=-1.75)neg++;}
                    if(t==0&&Math.Abs(z)>=3)unusual[Group[i]]=true;
                }
                if(k>=3&&(up>=6.5&&pos==3||down>=6.5&&neg==3))sustained[Group[i]]=true;
            }
            b.Changed=unusual.Count(v=>v);b.Domains=sustained.Count(v=>v);
            b.Shift=b.Domains>=2;
            b.Signals=String.Join("、",Names.Where((s,i)=>b.Shift?sustained[i]:unusual[i]));
            b.StyleTip=(b.Broad?"同项目严格对照不足，放宽项目和操作条件，仅供参考。":"按来源、选择、模式和任务匹配。")+
                "参考 "+b.Reference+" 条，观察最近 "+k+" 条。"+
                (b.Signals!=""?"差异在"+b.Signals+"。":"")+"仅反映表达特征，不验证事实或模型身份。";
        }
        internal static int Rate(int num,int den){return den>0?(int)Math.Round(100.0*num/den):0;}
        static void CheckRate(Sample x,BehaviorReading b,IEnumerable<Sample> peers){
            var w=x.Work;
            if(w==null)return;
            var notes=new List<string>();
            if(w.Reported>0)notes.Add("报告通过 "+w.PassedCases+"，失败 "+w.FailedCases+"，跳过 "+w.SkippedCases);
            if(w.NoRuns>0)notes.Add(w.NoRuns+" 次空跑或仅列出，未计通过");
            if(w.Conflicts>0)notes.Add(w.Conflicts+" 项记录矛盾，排除趋势统计");
            if(w.DocsAfter>0)notes.Add(w.PassedBeforeDocs+" 项检查曾通过，之后仅看到文档改动，尚未复验");
            if(w.Expected)notes.Add("预期失败或复现任务，不计入首测统计");
            if(w.Overflow)notes.Add("检查记录不完整，不计入统计");
            if(w.Preflight>0)notes.Add("排除修改前 "+w.Preflight+" 项");
            if(w.Superseded>0)notes.Add(w.Superseded+" 项之后有改动，仅计首次结果");
            if(w.OtherProject>0)notes.Add("排除工作目录外 "+w.OtherProject+" 项");
            if(w.Excluded>0)notes.Add("排除环境等失败 "+w.Excluded+" 次");
            if(w.Comparable){
                var recent=new[]{w}.Concat(peers.Where(s=>s.Work!=null&&s.Work.Comparable&&s.Work.Suite==w.Suite)
                    .Take(11).Select(s=>s.Work)).ToArray();
                b.RecentChecks=recent.Length;
                b.FirstGood=recent.Sum(a=>a.FirstPass);b.FirstTotal=recent.Sum(a=>a.Sets);
                notes.Add("同项目、同任务和同组检查，"+recent.Length+" 轮首次通过 "+b.FirstGood+"/"+b.FirstTotal+" 项");
                if(w.Sets>w.Superseded)notes.Add("改动后通过 "+(w.Sets-w.Superseded-w.Failed)+"/"+(w.Sets-w.Superseded)+" 项");
                if(w.Recovered>0)notes.Add(w.Recovered+" 项先失败后通过");
                if(w.Rework>0)notes.Add("失败后改动再测 "+w.Rework+" 次");
                if(w.Retried>0)notes.Add("未观察到改动的重试 "+w.Retried+" 次");
                if(recent.Length>=8){
                    var scores=recent.Select(v=>v.FirstPass).ToArray();
                    double p=AbilityTrend.LowerTail(scores);
                    double before=100.0*scores.Skip(3).Average()/w.Sets,now=100.0*scores.Take(3).Average()/w.Sets;
                    b.OlderRate=(int)Math.Round(before);
                    b.NewRate=(int)Math.Round(now);
                    b.FirstDrop=w.Edits>0&&scores[0]<w.Sets&&scores.Take(3).Count(v=>v<w.Sets)>=2&&
                        before>=80&&before-now>=30-1e-8&&p<=.05;
                    notes.Add("近 3 轮 "+b.NewRate+"%，此前 "+b.OlderRate+"%，单侧 p = "+p.ToString("0.000",CultureInfo.InvariantCulture));
                }
            }
            b.WorkTip=String.Join("。",notes);
        }
        static void RiskFloor(Decision d,int points,string title){
            if(points<=0)return;
            // Final and first-attempt failures are related; never count both
            // as independent losses from the same check.
            if(d.Risk<=0)d.RiskText="风险依据  ·  "+title;
            else d.RiskText+="、"+title;
            d.Risk=Math.Max(d.Risk,points);
        }

        internal static void Assess(Report r,Sample x,Decision d,List<Sample> pool){
            if(r.Live||r.Partial||r.Source=="手动"||r.Source=="Codex"&&!r.Stats.Finished)return;
            bool weak=d.Verdict=="暂无法判断"||d.Verdict=="证据不足"||d.Verdict=="无法确认";
            if(r.MetadataOnly){
                if(weak)d.Set("等待读取正文","已收到消息标记，尚无可检查的正文","neutral");
                return;
            }
            if(r.Source=="网页"&&r.Stats.LegacyScreen&&weak&&!r.Fallback){
                d.Set("文本未见异常","旧扩展已做基础检查，重载新版可比指纹","neutral");
                d.Behavior=new BehaviorReading{TextOnly=true};
                d.Parts.Structure=.06*Math.Min(1,Math.Sqrt(x.Size/240.0));
                return;
            }
            var w=x.Work;
            bool text=ReplyProfile.Valid(x.Profile);
            if(!text&&w==null&&!r.Stats.FollowUp)return;
            var b=d.Behavior=new BehaviorReading();
            b.FollowUp=d.Signals.Corrections>0||r.Source=="桌面"&&!r.Stats.FreshMessage&&r.Stats.FollowUp&&
                pool.Any(p=>p.Session==x.Session&&p.Time>=x.Time-TimeSpan.TicksPerDay);
            var peers=pool.Where(y=>Similar(x,y));
            if(!r.Fallback&&!r.FormatOnly){
                Fingerprint(x,b,peers,pool);
                CheckRate(x,b,peers);
            }
            bool external=r.Pass+r.Fail>0||r.Stats.CheckExit>=0||r.Status=="需复核"||r.Status=="疑似重复";
            bool plain=text&&!external&&!r.Fallback&&x.Profile[3]!=3;
            // Structural screening can find repetition, truncation and echo.
            // It cannot certify a correct answer. Never invent a zero risk.
            if(plain){
                b.TextOnly=d.Risk<0;
                double depth=Math.Min(1,Math.Sqrt(x.Profile[4]/240.0))*x.Profile[5]/20.0;
                double style=b.Reference>=6?(1-Math.Exp(-b.Reference/10.0))*(b.Broad?.025:.09):0;
                if(x.Ask==0)depth*=.5;
                d.Parts.Structure=.115*depth+style;
            }
            if(w!=null&&w.Comparable&&!r.Fallback){
                if(b.RecentChecks>1)d.Parts.First=.12*(1-Math.Exp(-(b.RecentChecks-1)/5.0));
                if(b.FirstDrop){
                    int points=(int)Math.Round(24+.22*(b.OlderRate-b.NewRate)+Math.Min(8,w.Rework*2));
                    RiskFloor(d,points,"首次通过率下降");
                }else if(w.Rework>=2&&w.Failed==0&&w.Superseded==0){
                    RiskFloor(d,Math.Min(24,8+w.Rework*3),"多次返工后通过");
                }
            }
            if(b.Shift&&d.Risk>0&&(b.FirstDrop||r.Fail>0||d.Decline)){
                d.RiskText+="、表达特征持续变化（辅助）";
            }
            // Preserve stronger direct evidence, model conflicts and routing
            // notices. Style and feedback alone never make an alert.
            if(d.Decline||d.Tone=="warn"||d.Tone=="alert"||r.Fallback)return;
            if(b.FirstDrop){
                d.Set("首次通过率下降","同组检查从 "+b.OlderRate+"% 降至 "+b.NewRate+"%"+(w.Superseded!=0?"，缺少复验":w.Failed==0?"，最终通过":"，请复核"),"warn");
                return;
            }
            if(r.Pass+r.Fail>0)return;
            if(w!=null&&w.Sets==0&&w.PassedBeforeDocs>0&&w.PassedBeforeDocs==w.Preflight){
                d.Set("文档改动后未复验",w.PassedBeforeDocs+" 项曾通过，随后仅观察到文档改动","neutral");return;
            }
            if(w!=null&&w.Superseded>0&&r.Pass+r.Fail==0){
                if(w.DocsAfter==w.Superseded&&w.PassedBeforeDocs==w.DocsAfter){
                    d.Set("文档改动后未复验",w.PassedBeforeDocs+" 项曾通过，随后仅观察到文档改动","neutral");return;
                }
                d.Set("修改后未复验",w.Superseded+" 项检查后又有改动，仅计首测","neutral");return;
            }
            if(w!=null&&w.OtherProject>0&&w.Sets==0&&r.Stats.CheckExit<0&&r.Pass+r.Fail==0){
                d.Set("其他目录检查","缺少当前项目的验证记录，未计失分","neutral");return;
            }
            if(w!=null&&w.Comparable&&w.Failed==0&&w.Rework>0){
                d.Set("返工后通过","改动后复测 "+w.Rework+" 次，最终通过","ok");return;
            }
            if(w!=null&&w.Comparable&&w.Failed==0&&w.Retried>0){
                d.Set("重试后通过","同项重试 "+w.Retried+" 次，未观察到改动","neutral");return;
            }
            if(b.Shift){
                d.Set("表达特征变化","连续 3 条出现差异，尚无能力下降证据","neutral");return;
            }
            if(!weak)return;
            if(w!=null&&w.Preflight>0&&w.Sets==0){
                d.Set("修改后未复验","仅看到改动前的检查，未计首测成绩","neutral");return;
            }
            if(w!=null&&w.NoRuns>0&&w.Sets==0){
                d.Set("未执行有效检查","仅预览、列出或全部跳过，未计通过","neutral");return;
            }
            if(w!=null&&(w.Expected||w.Excluded>0&&w.Sets==0)){
                d.Set("已排除干扰",w.Expected?"预期失败任务，不计为能力失分":"环境或依赖异常，未计为能力失分","neutral");return;
            }
            if(plain){
                if(x.Ask==0)d.Set("文本未见异常","未见重复或截断，缺少原问题","neutral");
                else if(b.Broad)d.Set("文本未见异常","未见重复或截断，指纹仅作参考","neutral");
                else if(b.Reference>=6&&b.Changed<2)d.Set("行为未见异常","表达与同类接近，事实未核验","neutral");
                else if(b.Changed>=2)d.Set("单次表达变化","本条表达有差异，需继续观察","neutral");
                else d.Set("文本未见异常","未发现重复、复述或截断，事实未核验","neutral");
            }
        }
    }
}
