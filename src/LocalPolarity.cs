using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace Lens {
    // Compare just one predicate. Different subjects, objects, conditions,
    // dates or quantities must not be reduced to a shared keyword.
    internal static class LocalPolarity {
        sealed class Rule {
            internal readonly string[] Yes,No;
            internal Rule(string yes,string no){Yes=yes.Split('|');No=no.Split('|');}
        }
        static readonly Rule[] rules={
            new Rule("支持|可以支持|已支持","不支持|无法支持|不再支持|尚未支持"),
            new Rule("允许|许可","不允许|禁止|不许可"),
            new Rule("可以|能够|能","不能|无法|未能|不可以|不能够"),
            new Rule("会|将会","不会|将不会"),
            new Rule("需要","不需要|无需|不必"),
            new Rule("要求","不要求"),
            new Rule("提供","不提供|未提供|没有提供"),
            new Rule("包含","不包含|没有包含"),
            new Rule("采用","不采用|未采用|没有采用"),
            new Rule("使用","不使用|未使用|没有使用"),
            new Rule("存在","不存在"),
            new Rule("具备","不具备"),
            new Rule("免费|免收费用","收费|需要付费|不免费|不再免费"),
            new Rule("适合","不适合"),
            new Rule("属于","不属于"),
            new Rule("可用","不可用|无法使用"),
            new Rule("正在运行","已停止运行|已经停止运行"),
            new Rule("有|拥有","没有|不具有"),
            new Rule("是","不是|并非|并不是"),
            new Rule("对外开放","不对外开放|未对外开放"),
            new Rule("开放","不开放"),
            new Rule("通过|已通过|已经通过|通过了|全部通过|均已通过|已全部通过|已经全部通过","未通过|没通过|没有通过|尚未通过|未能通过|并未通过"),
            new Rule("获批|获批准|已获批|已获批准","未获批|未获批准|没有获批|没有获批准|都没有获批"),
            new Rule("成功|已成功","失败|未成功|没有成功")
        };
        static readonly string[] actions={"启动","运行","修复","启用","禁用","完成","安装","关闭","取消","发布","发货","付款","到达","提交","生成","执行","恢复","上传","删除","开启","结束","注册","登录","生效"};
        static readonly string[] yesAdverbs={"","已","已经","已经成功","成功","全部","已全部","已经全部","均已"};
        static readonly string[] noAdverbs={"未","尚未","没有","并未","未能","没有成功","还没有","没有全部"};
        static readonly Regex Multi=LocalText.Re(@"[,，、:：;；。]|但|虽然|尽管|一旦|只有|除非|不是说|反而|而是|才会|不一定|不代表|并不意味着|要是|只要|因为|例如|比如|原本|旧版|新版|过去|此前|之后|以后|今年|去年|下周|上周|当天|曾经|当前|以前|昨天|明天|今天|上月|本月|本周|周[一二三四五六日天]|上午|下午");
        static readonly Regex Names=LocalText.Re(@"[a-z][a-z0-9._-]*");
        static readonly Regex Verb=LocalText.Re(@"现已|已|尚未|没有|通过|需|可以|不|允许|禁止|会|无法|支持|正在|执行|成功|失败|启动|未|运行|要求|发生|完成|启用|全部|能|对外|自动|必须");
        static readonly char[] Separators={'，',',','、','：',':',';','；','。'};
        static readonly char[] Polarity={'不','未','没','无','禁','失'};
        static readonly Regex Invertible=LocalText.Re(@"(?<subject>^[\u4e00-\u9fffa-z0-9]{2,24}?)(?<tense>已经|已)?(?<verb>支持|允许|提供|使用|采用|包含|具备|安装|完成|启动|启用|发布|导出|上传|提交|修复|运行|开放|结束|关闭|删除|更新)(?:了)?(?<rest>[\u4e00-\u9fffa-z0-9]{0,36})$");
        static readonly Regex Qualified=LocalText.Re(@"非|未|没|不|禁止|缺少|无法|无需|无须|失败|或|另|应当|应该|规划|正在|尝试|预计|可能|同时|除外|部分|并且|必须|不会|仅|将|反而|准备|如果|那么");
        static bool Substitute(string source,string opposite,string[] negative,string[] positive){
            foreach(var phrase in negative){
                int pos=source.IndexOf(phrase,StringComparison.Ordinal);
                if(pos<2)continue;
                string before=source.Substring(0,pos),after=source.Substring(pos+phrase.Length);
                if(!opposite.StartsWith(before,StringComparison.Ordinal)||!opposite.EndsWith(after,StringComparison.Ordinal))continue;
                int n=opposite.Length-before.Length-after.Length;
                if(n>0&&positive.Contains(opposite.Substring(before.Length,n)))return true;
            }
            return false;
        }
        static bool Change(string a,string b){
            foreach(var rule in rules)if(Substitute(a,b,rule.No,rule.Yes))return true;
            foreach(var action in actions){
                int i=a.IndexOf(action,StringComparison.Ordinal);
                if(i<3||a.IndexOf(action,i+action.Length,StringComparison.Ordinal)>=0)continue;
                var prefix=a.Substring(0,i);
                var tail=a.Substring(i+action.Length);
                if(tail.StartsWith("了"))tail=tail.Substring(1);
                foreach(var no in noAdverbs){
                    if(prefix.Length-no.Length<2||!prefix.EndsWith(no,StringComparison.Ordinal))continue;
                    var subject=prefix.Substring(0,prefix.Length-no.Length);
                    if(!b.StartsWith(subject,StringComparison.Ordinal))continue;
                    foreach(var yes in yesAdverbs){
                        var start=subject+yes+action;
                        if((start+tail==b||start+"了"+tail==b)&&(!no.Contains("全部")||yes.Contains("全部")))return true;
                    }
                }
            }
            return false;
        }
        internal static bool Opposed(string a,string b){
            if(a.Length>90||b.Length>90||a.Length<4||b.Length<4||a==b)return false;
            if(a.IndexOfAny(Polarity)<0&&b.IndexOfAny(Polarity)<0&&!a.Contains("停止运行")&&!b.Contains("停止运行")&&!a.Contains("免费")&&!b.Contains("免费")||
               a.IndexOfAny(Separators)>=0||b.IndexOfAny(Separators)>=0)return false;
            return Change(a,b)||Change(b,a);
        }
        // A short, unqualified affirmative claim can supply a local control.
        // Never treat this invented sentence as a user or assistant turn.
        internal static string Counterclaim(string text){
            if(text.Length>64||Qualified.IsMatch(text))return "";
            var m=Invertible.Match(text);
            if(!m.Success)return "";
            string verb=m.Groups["verb"].Value;
            string negation=verb=="支持"||verb=="允许"||verb=="具备"||verb=="包含"?"不":"没有";
            return m.Groups["subject"].Value+negation+verb+m.Groups["rest"].Value;
        }
        // Classification is a fallback for paraphrases. For those pairs
        // require a shared subject and avoid temporal comparisons.
        internal static bool SameScope(string a,string b){
            if(a.Length<4||b.Length<4||a[0]!=b[0]||a[1]!=b[1]||Multi.IsMatch(a)||Multi.IsMatch(b))return false;
            var left=Verb.Match(a);var right=Verb.Match(b);
            if(left.Success&&right.Success&&left.Index>1&&right.Index>1&&a.Substring(0,left.Index)!=b.Substring(0,right.Index))return false;
            return Names.Matches(a).Cast<Match>().Select(x=>x.Value).SequenceEqual(Names.Matches(b).Cast<Match>().Select(x=>x.Value),StringComparer.OrdinalIgnoreCase);
        }
    }
}
