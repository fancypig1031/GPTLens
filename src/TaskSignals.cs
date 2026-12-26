using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Lens {
    // Only bounded counters and fixed labels enter archived details.
    internal sealed class SignalReading {
        public int Filtered,Duplicates,Corrections,Feedback,Pairs,Agreed,Adjustment,Watch,Reference,Losses;
        public bool Shift;
        public int Reviewed,EarlyScore=-1;
        public string Demand="",FeedbackNote="",Calibration="",Drift="";
        public SignalReading(){}
    }

    internal static class TaskSignals {
        static Regex Rx(string p){
            return new Regex(p,RegexOptions.IgnoreCase|RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(35));
        }
        static readonly Regex Steps=Rx(@"(?:同时|并且|然后|最后|还要|另外|以及|其次|再把|还需|[①-⑩]|(?:^|\n)\s*(?:[-*•]|[0-9]{1,2}[.、)])\s*|\b(?:then|also|finally|and (?:also|make|fix|update|check))\b)");
        static readonly Regex Correction=Rx(@"^(?:(?:(?:上次|刚才|之前|前面|上条|上一条|上一轮|上个)(?:的)?(?:问题|回答|回复|结果|修复|修改|方案|代码)?|(?:这个|同一个|相同的|原来那个|刚才那个)问题|你(?:上次|刚才|之前|又)?(?:的)?(?:回答|回复|修复|代码)?)(?:还是|仍然|依然|又|根本|并|还)?(?:没(?:有)?(?:改好|修好|解决|生效|改对|改|按要求|修复)|出错|报错|漏了|遗漏|复现|存在|不对|不生效|弄错|答错|算错|错了|有误|有问题|不正确|跑不通|无法使用)|(?:还是|仍然|依然)(?:没(?:有)?(?:解决|生效|修好)|出错|错了|不生效|不正确|用不了|跑不通)|the (?:same|previous) (?:issue|bug|error) (?:is still there|persists|came back))");
        static readonly Regex Resolved=Rx(@"^(?:(?:我(?:已经|刚才)?(?:验证|确认|测试)(?:了|过了|过)?[，, ]*)?(?:(?:这个|那个|刚才的|上次的|之前的|同一个)?问题(?:已经|已)?(?:解决了|修好了|解决|修好)|(?:已|已经|现在)(?:解决了|修好了|可以用[了]?|能用了|正常了)|(?:上次|上个|刚才|上一条|上一轮|这次)(?:的)?(?:回答|回复|答案|结果|修复|修改)(?:是|已经|已)?(?:正确的?|对的|没问题|生效了|通过了)|(?:我确认|我验证过)(?:测试)?(?:通过了?|是对的|没问题))|(?:that|it|the fix) (?:worked|works now|is correct)|(?:confirmed(?:[, ]+)?)(?:it )?(?:works|fixed))[\s。.!！]*$");
        static readonly Regex Caution=Rx(@"^(?:例如|比如|假设|如果|要是|翻译|举例|示例|“|「|['""`])|[?？]|(?:但是|不过|却|其实|如果|假如|并非|不是说|以为|以防|会不会|怎么办才|例如|翻译成|问题是|不对称|不对齐|不对应|还是不对劲|没有办法|这次改成|换个需求|换个问题|[，,]但|\b(?:if|example|translate|but)\b)");
        static readonly Regex Retest=Rx(@"^(?:请|帮我)?(?:只|仅)?(?:复测|复验|重跑|再跑|重新跑|重新运行|再运行|再次运行|再次验证|重新验证|再验证)(?:一次|一遍|一下)?(?:刚才的|之前的|上次的|同一组|同一套|全部|所有)?(?:测试|单测|测试套件|检查|构建|test)?[。.!！ ]*$|^(?:please )?(?:retest|rerun (?:the |same )?(?:tests?|build))[.! ]*$");
        static readonly Regex Spaces=Rx(@"\s+");
        static readonly Regex ArithmeticSpace=Rx(@"(?<=\d)\s+(?=[+*×\-−])|(?<=[+*×\-−])\s+(?=\d)");
        static readonly Regex SimpleSum=Rx(@"^(?:(?:请|请你)?(?:帮我|帮忙)?(?:计算(?:一下|出)?|算一下|算算|算出|算|求出|求|求解)[：:]?|请)?\s*([0-9]{1,6})\s*([+*×\-−加减乘])\s*([0-9]{1,6})\s*(?:=|等于多少|是多少)?[?？。]?\s*(只(?:要|输出|回答)(?:数字|结果))?$");
        static readonly Regex Numeric=Rx(@"^-?[0-9]{1,15}[。.]?$");
        static readonly Regex AnswerValue=Rx(@"^(?:答案|结果)(?:是|为|[：:])\s*(-?[0-9]{1,15})[。.]?$");
        static string Operator(string op){
            return op=="加"?"+":op=="乘"||op=="×"?"*":op=="减"||op=="−"?"-":op;
        }
        internal static bool Calculate(string prompt,string answer,out bool correct){
            correct=false;
            if(prompt.Length>96||answer.Length>96)return false;
            try{
                var question=SimpleSum.Match(prompt);
                if(!question.Success)return false;
                string value=answer;
                if(!Numeric.IsMatch(value)){
                    if(question.Groups[4].Success)return false;
                    var label=AnswerValue.Match(answer);
                    if(label.Success)value=label.Groups[1].Value;
                    else{
                        string[] pair=answer.Split('=','＝');
                        if(pair.Length!=2||!SimpleSum.IsMatch(pair[0].Trim())||
                            TaskIdentity(pair[0].Trim())!=TaskIdentity(prompt)||!Numeric.IsMatch(pair[1].Trim()))return false;
                        value=pair[1].Trim();
                    }
                }
                long a=long.Parse(question.Groups[1].Value),b=long.Parse(question.Groups[3].Value);
                string op=Operator(question.Groups[2].Value);
                correct=long.Parse(value.TrimEnd('。','.'))==(op=="+"?a+b:op=="-"?a-b:a*b);
                return true;
            }catch(RegexMatchTimeoutException){return false;}
        }
        static readonly Regex SimpleDate=Rx(@"^(?:请问)?\s*([12][0-9]{3})[年/-]([0-9]{1,2})[月/-]([0-9]{1,2})日?\s*(?:是)?(?:星期几|周几)$");
        // Independent-answer safeguards must treat the same arithmetic or
        // calendar task as one exercise, regardless of the phrasing used.
        static string TaskIdentity(string value){
            if(value.Length>96)return value;
            var hit=SimpleSum.Match(value);
            if(hit.Success){
                int a=int.Parse(hit.Groups[1].Value),b=int.Parse(hit.Groups[3].Value);
                string op=Operator(hit.Groups[2].Value);
                if(op!="-"&&a>b){int n=a;a=b;b=n;}
                return a+op+b;
            }
            hit=SimpleDate.Match(value);
            if(hit.Success)return hit.Groups[1].Value+"-"+int.Parse(hit.Groups[2].Value)+"-"+int.Parse(hit.Groups[3].Value)+"周几";
            return value;
        }
        internal static void Read(Metrics m,string prompt){
            if(String.IsNullOrWhiteSpace(prompt)||prompt.Length>64000)return;
            try{
                var raw=LocalText.Prompt(prompt);
                if(raw=="")return;
                string normal=Spaces.Replace(raw.Normalize(NormalizationForm.FormKC)," ").ToLowerInvariant();
                normal=ArithmeticSpace.Replace(normal,"").TrimEnd('。','?','!','！','？');
                if(normal.Length>0)m.TaskKey=Data.Hash("task|"+TaskIdentity(normal));
                if(raw.Length<=500&&!Caution.IsMatch(raw)){
                    if(Resolved.IsMatch(raw))m.Feedback=1;
                    else if(Correction.IsMatch(raw)||ReplyProfile.IsCorrection(raw))m.Feedback=-1;
                    else if(Retest.IsMatch(raw))m.Feedback=2;
                }
                if(m.Feedback==0)m.Feedback=Outcome.Read(raw);
                m.FollowUp=m.Feedback<0;
                m.Steps=Math.Min(8,Steps.Matches(raw.Substring(0,Math.Min(raw.Length,3000))).Count);
            }catch(ArgumentException){}catch(RegexMatchTimeoutException){}
        }
        static int Band(long n,int a,int b,int c){
            return n<0?-1:n<a?0:n<b?1:n<c?2:3;
        }
        internal static void Describe(Report r,Sample x){
            var m=r.Stats;var w=m.Work;
            x.TaskKey=m.TaskKey??"";x.Origin=x.TaskKey;
            x.Tools=Band(w==null?0:(long)w.Commands+w.Edits,1,5,18);
            x.Context=Band(m.FirstContext,8192,32768,98304);
            int size=Band(x.Ask,80,420,1800);
            x.Load=Math.Min(3,size+(m.Steps>=2?1:0)+(m.Steps>=5?1:0));
            x.Ineligible=r.Live||r.Partial||r.Fallback||r.MetadataOnly||r.FormatOnly||r.Mixed||r.RequestDiff||
                r.Identity.Conflict||m.Compressed||w!=null&&(w.Overflow||w.Conflicts>0||w.Expected||w.Excluded>0);
        }
        // Unknown context remains unknown. Never treat missing token counts
        // as tiny contexts or use the size of the answer to select peers.
        internal static bool Compatible(Sample a,Sample b){
            if(Math.Abs(a.Load-b.Load)>1||Math.Abs(a.Tools-b.Tools)>1)return false;
            if(a.Context>=0&&b.Context>=0&&Math.Abs(a.Context-b.Context)>1)return false;
            if(a.Calls>0&&b.Calls>0&&(long)Math.Max(a.Calls,b.Calls)+1>4L*(Math.Min(a.Calls,b.Calls)+1))return false;
            if(a.Source=="Codex"&&a.Work!=null&&b.Work!=null&&
               (a.Work.EditedFiles>=12&&b.Work.EditedFiles<=1||b.Work.EditedFiles>=12&&a.Work.EditedFiles<=1))return false;
            return true;
        }
        static bool Current(Sample x){
            return x.Work!=null&&x.Work.Comparable&&x.Work.Superseded==0&&x.Work.Excluded==0&&x.Work.OtherProject==0;
        }
        static bool Trusted(Report r,Sample x){
            return !x.Ineligible&&x.TaskKey!=""&&!String.IsNullOrEmpty(r.Thread)&&
                (r.Source=="Codex"?r.Stats.Finished:r.Stats.FreshMessage);
        }
        internal static void Link(Report r,Sample x,Decision d,IEnumerable<Sample> rows){
            var info=d.Signals;var m=r.Stats;
            info.Demand="问题规模 "+(x.Load+1)+"/4"+(x.Context>=0?" · 首次上下文 "+(x.Context+1)+"/4":"")+
                (x.Work!=null?" · 工具操作 "+(x.Work.Commands+x.Work.Edits):"");
            if(!Trusted(r,x)||m.Feedback==0)return;
            // A single Codex selection can explicitly target an earlier
            // reply. Refuse stale anchors and do not fall back to adjacency.
            bool anchored=r.Source=="Codex"&&!String.IsNullOrEmpty(m.ReplyTo);
            var last=rows.Where(s=>s.Source==x.Source&&s.Session==x.Session&&s.Time<x.Time&&
                s.Key!=x.Key&&x.Time-s.Time<=TimeSpan.TicksPerDay).OrderByDescending(s=>s.Time).Take(anchored?8:2).ToArray();
            if(last.Length==0||!anchored&&last.Length==2&&last[0].Time==last[1].Time)return;
            var y=anchored?last.FirstOrDefault(v=>v.Key==m.ReplyTo):last[0];
            if(y==null||anchored&&last.TakeWhile(v=>v!=y).Any(v=>v.Reset||v.Mode!=x.Mode||v.Model!=x.Model||v.Scope!=x.Scope))return;
            if(m.Feedback==2&&y!=last[0])return;
            if(y.Ineligible||y.Model!=x.Model||y.Mode!=x.Mode||y.Scope!=x.Scope||String.IsNullOrEmpty(y.TaskKey))return;
            if(m.Feedback==2){
                if(!Current(y)||!Current(x)||x.Work.Edits!=0||x.Work.Suite!=y.Work.Suite||x.Work.Retried>0||
                   x.Work.NoRuns>0||x.Work.Sets!=y.Work.Sets||x.Work.Reported==0||y.Work.Reported==0||
                   x.Work.Reported!=x.Work.Sets||y.Work.Reported!=y.Work.Sets)return;
                x.Label=x.Work.Failed==0?2:-2;
                info.FeedbackNote=x.Label>0?"同组复测通过":"同组复测未通过";
            }else{
                x.Label=m.Feedback;
                if(x.Label<0){
                    x.Depth=Math.Min(99,y.Depth+1);info.Corrections=x.Depth;
                    info.FeedbackNote=x.Depth>1?"连续纠错 "+x.Depth+" 轮":"上轮收到纠错";
                }else info.FeedbackNote="上轮收到肯定反馈";
            }
            x.LabelFor=y.Key;d.FeedbackFor=y.Key;
            if(anchored&&y!=last[0])info.FeedbackNote=x.Label<0?"选中回复收到纠错":"选中回复收到确认";
            x.Origin=String.IsNullOrEmpty(y.Origin)?y.TaskKey:y.Origin;
            info.Feedback=x.Label;
        }
        static bool Distinct(Sample x){
            return x.Series!=""&&x.Series!="rule/"&&x.Series!="test/"&&!x.Series.StartsWith("command/");
        }
        static string Origin(Sample x){
            return String.IsNullOrEmpty(x.Origin)?x.TaskKey??"":x.Origin;
        }
        internal static bool Unique(Sample s,HashSet<string> seen){
            bool fresh=true;
            var origin=Origin(s);
            if(origin!=""&&!seen.Add("q/"+origin))fresh=false;
            if(!String.IsNullOrEmpty(s.TaskKey)&&s.TaskKey!=origin&&!seen.Add("q/"+s.TaskKey))fresh=false;
            if(s.Work!=null&&s.Work.Failed>0&&!String.IsNullOrEmpty(s.Work.Fault)&&!seen.Add("e/"+s.Work.Fault))fresh=false;
            return fresh;
        }
        internal static List<Sample> Independent(Sample x,Decision d,List<Sample> pool){
            var list=new List<Sample>();
            if(x.Series==""||x.Outcome<0||x.Ineligible)return list;
            bool distinct=Distinct(x);
            if(distinct&&x.TaskKey=="")return list;
            var seen=new HashSet<string>();
            Unique(x,seen);
            foreach(var s in pool){
                if(s.Series!=x.Series||s.Outcome<0||s.Outcome>5||s.Ineligible||!Compatible(x,s))continue;
                if(distinct&&String.IsNullOrEmpty(s.TaskKey))continue;
                // Identical task retries and identical procedure failures can
                // describe one fault. Keep the newest observation in a trend.
                if((distinct||s.Work!=null&&s.Work.Failed>0||s.LabelFor!="")&&!Unique(s,seen)){
                    d.Signals.Duplicates++;continue;
                }
                list.Add(s);if(list.Count>=19)break;
            }
            return list;
        }
        static void Forecast(Report r,Sample x,Decision d){
            if(!Trusted(r,x)||x.Model==""||x.Model=="auto")return;
            // Keep feedback calibration per evidence type. A filename,
            // a link caption or a topic match cannot train a new forecaster.
            var checks=r.Stats.Checks;
            if(checks!=null&&checks.Total>0&&r.Pass+r.Fail==0&&r.Stats.CheckExit<0&&
               (r.Stats.Facts==null||r.Stats.Facts.Count==0)&&r.Stats.Claims==null&&
               (r.Stats.Goals==null||r.Stats.Goals.Length==0)&&checks.Total>checks.Checked[AnswerChecks.Link]){
                x.Family=checks.Grounded>0?5:checks.Checked[AnswerChecks.Calculation]>0?6:7;
                x.Forecast=checks.Failed>0?-1:1;return;
            }
            if(checks!=null&&checks.Total>0&&checks.Total==checks.Checked[AnswerChecks.Link]&&r.Pass+r.Fail==0&&r.Stats.CheckExit<0&&
               (r.Stats.Goals==null||r.Stats.Goals.Length==0)&&r.Stats.Facts==null&&r.Stats.Claims==null)return;
            // Each response can make at most one forecast for future feedback.
            // Only explicit outcomes can predict success. Silence is unlabeled.
            var a=d.Audit;var claims=r.Stats.Claims;
            if(r.Pass+r.Fail>0||a!=null&&a.Passed+a.Failed>a.Observed&&a.Pending==0){
                x.Family=1;x.Forecast=r.Fail>0||a!=null&&a.Failed>0?-1:1;
            }else if(Current(x)&&x.Work.Reported>0){
                x.Family=2;x.Forecast=x.Work.Failed>0?-1:1;
            }else if(claims!=null&&claims.Conflict>0||r.Status=="需复核"||r.Status=="疑似重复"){
                x.Family=3;x.Forecast=-1;
            }else if(Current(x)&&r.Stats.CheckExit>=0){
                x.Family=4;x.Forecast=x.Work.Failed>0?-1:1;
            }
            if(x.Family>0&&claims!=null&&claims.Conflict>0)x.Forecast=-1;
        }
        internal static void Calibrate(Report r,Sample x,Decision d,List<Sample> pool,Dictionary<string,Sample> rows){
            var s=d.Signals;
            if(!r.Live&&!r.Partial&&r.Source!="手动"){
                if(s.Filtered>0)d.SupportText+="\n"+s.Demand+"，排除 "+s.Filtered+" 条难度相差较大的记录";
                if(s.Duplicates>0)d.SupportText+="\n同类趋势合并 "+s.Duplicates+" 条关联记录";
            }
            Forecast(r,x,d);
            if(x.Family==0||d.Reliability<=0)return;
            var info=d.Signals;
            var used=new HashSet<string>();Unique(x,used);
            double positive=0,negative=0,correctPositive=0,correctNegative=0;int pos=0,neg=0;
            foreach(var y in pool){
                Sample target;
                if(y.Ineligible||y.Label==0||String.IsNullOrEmpty(y.LabelFor)||!rows.TryGetValue(y.LabelFor,out target)||
                   target.Ineligible||target.Family!=x.Family||target.Time>=y.Time||target.Key==x.Key||
                   target.Time<x.Time-90L*TimeSpan.TicksPerDay||target.Source!=x.Source||target.Model!=x.Model||target.Mode!=x.Mode||
                   target.Session!=y.Session||target.Forecast==0||!Compatible(x,target)||!Unique(target,used))continue;
                double weight=(Math.Abs(y.Label)==2?1:.65)*Math.Pow(.5,(x.Time-y.Time)/(45.0*TimeSpan.TicksPerDay));
                info.Pairs++;
                bool correct=target.Forecast==Math.Sign(y.Label);
                if(y.Label>0){pos++;positive+=weight;if(correct)correctPositive+=weight;}
                else{neg++;negative+=weight;if(correct)correctNegative+=weight;}
                if(correct)info.Agreed++;
                if(info.Pairs>=60)break;
            }
            if(info.Pairs==0)return;
            info.Calibration="同类历史反馈 "+info.Pairs+" 组，一致 "+info.Agreed+" 组";
            if(info.Pairs<6||pos<2||neg<2){
                info.Calibration+="，样本不足或单侧，不调整";d.SupportText+="\n"+info.Calibration;return;
            }
            // Shrink toward no adjustment. Re-runs carry more information than
            // a prose correction. Do not change the original observable result.
            // Equal-weight positive and negative agreement. With symmetric
            // Beta(2,2) smoothing a constant "pass" cannot look reliable by
            // collecting confirmations from only one class.
            double balance=2.0*Math.Min(positive,negative)/(positive+negative);
            double delta=((correctPositive-positive*.5)/(positive+4)+(correctNegative-.5*negative)/(negative+4))*balance;
            if(delta>0&&((correctPositive*2<=positive)||(correctNegative*2<=negative)))delta=0;
            int before=d.Reliability;
            int amount=(int)Math.Round((delta>0?Math.Min(100-before,20):Math.Min(before,20))*delta*.6);
            if(delta>0&&(d.Suspect||x.Forecast<0))amount=0;
            info.Adjustment=amount;
            d.Reliability+=amount;
            info.Calibration+="，证据分 "+(amount>0?"+":"")+amount;
            d.SupportText+=" · "+info.Calibration;
        }
    }
}
