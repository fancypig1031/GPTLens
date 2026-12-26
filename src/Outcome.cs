using System;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Lens {
    // Later verification augments the visible original, never the causal
    // snapshot used for future forecasting. Recompute from the original,
    // so a replay, another metadata event or late model result is idempotent.
    internal static class Outcome {
        static readonly Regex No=LocalText.Re(@"[?？]|不(?:太|够|是说|对称|对齐|对应)|并非|但是|不过|还是说|换(?:一个|个|成)|改需求|改成|新方案|新需求|举例|示例|假如|如果|也许|好像|似乎|可能|引用|翻译|比如|预期|[“「""\x60]|别人的|之前那次|以后|担心|不要|没有说|不确定|未确认|看起来");
        static readonly Regex Accept=LocalText.Re(@"^(?:(?:我|这边|我这边)?(?:刚才|刚刚|已经|刚|亲自)?(?:测试|试用|复测|实测|试|验证|核对|检查|验收)(?:完成|过了|通过了|了|过)?[，, 。]*)(?:这个问题|这个功能|问题|修改|这个版本|修复|结果|程序|计算结果|数据|回答|数值|文件|现在|这次|全部|确实|已经|目前|已|都|完全|运行|一切|使用|测试|可以){0,5}(?:通过了?|一致了?|吻合|符合要求|正确了?|正常了?|(?:没|没有)问题了?|解决了|能用(?:了)?|可以用了|修复了|好了|无误|对得上)[。！!. ]*$|^(?:我(?:已经|刚刚)?(?:实测|复测|验证|验收|核对|测试)(?:也|已|全部)?通过了?|验收通过|复测通过|确认修复|确认已解决)[。！!. ]*$");
        static readonly Regex Reject=LocalText.Re(@"^(?:(?:我|这边|我这边)?(?:已经|刚才|刚|重新)?(?:实测|试用|复测|试|测试|运行|验证|核对|验收)(?:完成|过了|了|过)?[，, 。]*)(?:这个功能|这个问题|问题|结果|数值|数据|程序|文件|计算结果|现在|运行|还是|仍然|依然|仍|完全|又|并|根本|还){0,6}(?:不对|错误|失败|有误|没通过|未通过|未解决|没解决|没有解决|用不了|不能用|没生效|无效|不一致|没修好|打不开|报错)(?:了)?(?:[，,。！!]|$)|^(?:这次|刚刚|上次|上一条|上一轮|这里|这一项|这一段|刚才|你这次)(?:的)?(?:结果|计算|回答|数值|修改|文件|说法|结论|更新|修复)?(?:完全|明显|还是|仍然|根本|又)?(?:漏掉了|漏答了|漏写了|算错了|用不了|打不开|未生效|不正确|有误|不成立|仍然失败|没有生效|没有解决|没修好|并没有解决)(?:[，,。！!]|$)|^(?:复测失败|验收没通过|验收未通过|复测未通过)[。！!. ]*$");
        internal static int Read(string q){
            if(String.IsNullOrEmpty(q)||q.Length>220||No.IsMatch(q)||Regex.IsMatch(q,@"没问题.{0,8}(?:失败|无效)|通过.{0,8}不对"))return 0;
            if(Reject.IsMatch(q))return -1;
            return Accept.IsMatch(q)?1:0;
        }
        internal static void Reset(Report target){
            var d=target.Result;
            if(d.Causal<0)return;
            d.Reliability=d.Causal;d.Basis=d.EarlyBasis;d.SupportText=d.EarlyTip;
            d.Signals.Reviewed=0;d.Signals.EarlyScore=-1;d.Causal=-1;
        }
        static bool Compatible(Report r,Report t){
            return Judgment.Complete(r)&&!r.Fallback&&!r.RequestDiff&&!r.Mixed&&!r.Identity.Conflict&&
                r.Source==t.Source&&r.SessionKey==t.SessionKey&&r.At>t.At&&r.At-t.At<=TimeSpan.FromDays(1)&&
                r.Stats.Mode==t.Stats.Mode&&r.Stats.Workspace==t.Stats.Workspace&&
                Data.Key(r.Selection??"")==Data.Key(t.Selection??"");
        }
        internal static bool Refresh(Report t,IEnumerable<Report> reports){
            if(!Judgment.Complete(t)||t.Fallback||t.RequestDiff||t.Mixed||t.Identity.Conflict||t.Result.Reliability<0||t.Result.Suspect)return false;
            string key=Data.Hash(t.Id);
            var votes=reports.Where(r=>r.Result.FeedbackFor==key&&r.Result.Signals.Feedback!=0&&Compatible(r,t)).ToList();
            int label=votes.Count==0||votes.Any(v=>Math.Sign(v.Result.Signals.Feedback)!=Math.Sign(votes[0].Result.Signals.Feedback))?0:
                votes.OrderByDescending(v=>Math.Abs(v.Result.Signals.Feedback)).First().Result.Signals.Feedback;
            var d=t.Result;var s=d.Signals;
            if(s.Reviewed==label)return false;
            Reset(t);
            if(label==0)return true;
            d.Causal=d.Reliability;d.EarlyBasis=d.Basis;d.EarlyTip=d.SupportText;
            s.EarlyScore=d.Causal;s.Reviewed=label;
            bool failed=t.Fail>0||t.Stats.CheckExit>0||d.Audit!=null&&d.Audit.Failed>0||
                t.Stats.Claims!=null&&t.Stats.Claims.Conflict>0||t.Stats.Language!=null&&t.Stats.Language.Concern;
            string note=label==-2?"同组原样复测未通过":label==2?"同组原样复测通过":label<0?"后续明确纠错":"后续明确确认";
            if(!failed){
                if(label<0)d.Reliability=(int)Math.Round(d.Causal*(label==-2?.55:.68));
                // A verbal acknowledgement can be informative but cannot
                // independently strengthen an unverified capability claim.
                if(label==2&&t.Stats.Work!=null&&t.Stats.Work.Reported>0)
                    d.Reliability=(int)Math.Round(Math.Min(96,d.Causal+(100-d.Causal)*d.Parts.Command/(1+t.Stats.Work.Sets)));
                if(label<0||label==2)d.Basis=note;
            }
            d.SupportText+="\n"+note+" · 当时 "+d.Causal+" 分";
            return true;
        }
    }
}
