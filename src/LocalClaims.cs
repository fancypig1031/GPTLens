using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Lens {
    internal sealed partial class LocalJudge {
        static readonly Regex Factual=LocalText.Re(@"^(?<subject>[\u4e00-\u9fffa-z0-9_.-]{2,22}?)(?:已经|目前已|确实|现已|不再|没有|尚未|不能|无法|并未|不|已|未)?(?<vp>支持|允许|使用|采用|禁止|提供|包含|具备|需要|通过|启用|关闭|安装|开启|运行|取消|启动|删除|提交|上传|发布|确认|开放|恢复|结束|完成|存在|属于|保存|保留|可用|生效|失败|成功|免费|收费|是|有)(?<tail>[\u4e00-\u9fffa-z0-9 _.+-]{0,38})$");
        static readonly Regex Avoid=LocalText.Re(@"原本|原来|原先|历史|之前|当时|目前|现在|预计|未来|以后|此前|之后|曾经|过去|今天|昨天|本周|下周|最新|这次|改动前|修改后|上次|以前|这时|也许|是否|是不是|能否|还会|会不会|为什|怎样|怎么|希望|想要|最好|计划|目标|如果|应该|其实是|举例|比如|假设|错误|确认一下|建议|不要|不一定|不代表|并不是|并非|[？?！!…”“「」‘’]|^(?:这就是|说明|问题|一个|这个|他们|这些|我|你|请|帮|如何|它|这|不|是否|能|所|任何|都|一旦|只|根据|因为|但|若|给|让|再|只要|禁止|使用|已经|没有)|(?:发生|存在|安装|完成|调整|关闭|启用|修改|后|前|且|和|还|也|了)时|吗$|吧$|呢$|的$");
        static readonly Regex Clauses44=LocalText.Re(@"[。！!；;\n\r]+|(?<=[?？])\s*|[，,](?=[\u4e00-\u9fff]{2,12}(?:已经|已|未|没有|不|可以|不能|正在|支持|允许))");
        static readonly Regex CertainChange=LocalText.Re(@"相反|故意|过去|目前|此前|如果|假如|例如|改成|改为|示意|相比较|仅供|前后|调整|修改|假定|是否正确|纠正|验证真伪|扮演|模拟|虚构|续写|译成|翻译|写作|创作|举例|反例|用户说|原文有误|上线后|支持与否|未必|据说|对照组|之前|以前|但现在|前一个版本|旧版|今天|昨天");
        static readonly Regex SplitSide=LocalText.Re(@"(?:[。；;！!\r\n]+|(?<=[?？])|[，,](?=(?:请|帮我|如何|能否|你|那|为什么|可是|所以|是否|怎么|给|我想|可以|现在)))");
        static readonly Regex OppositeSide=LocalText.Re(@"(?:安装|运行|使用|完成|启动|启用|通过|上线|成功|支持|开放|允许|删除|修改|提供|包含|采用|结束|可用|恢复|上传|发布|关闭|提交|保存|免费|收费)");
        // Only a self-contained declarative clause can be a candidate.
        // A question, a prior assistant quote and a goal are not evidence.
        static bool NaturalStatements(string q,out string material){
            material="";
            if(q.Length<6||q.Length>4096||q.Contains("\x60\x60\x60")||CertainChange.IsMatch(q)||
               MeasureFacts.Rewrite.IsMatch(q)||Regex.IsMatch(q,@"(?i)(?:原文|材料|数据|资料|事实|背景|输入|source|context)\s*[:：]"))return false;
            var facts=new List<string>();
            foreach(string part in SplitSide.Split(q).Take(28)){
                string s=trim.Replace(part.Trim(),"").Trim();
                if(s.Length<6||s.Length>68||Avoid.IsMatch(s)||nonAssertion.IsMatch(s)||part.Contains("请")||part.Contains("帮我"))continue;
                var m=Factual.Match(s);
                if(!m.Success||m.Groups["subject"].Value.Length<2)continue;
                string subject=m.Groups["subject"].Value;
                if(Regex.IsMatch(subject,@"如果|保持|建议|好像|暂时|以后|希望|必须|需要|能不能|是否|之前|开始|完成|刚才|可能|会|想|应|要|让|给|更|去|别|想要|请|你|据")||s.EndsWith("一下"))continue;
                if(!facts.Contains(s))facts.Add(s);
                if(facts.Count==4)break;
            }
            material=String.Join("。",facts);return facts.Count>0;
        }
        // A repeated subject may have two remote statements separated by
        // many lines. Retrieve only those lines. Do not expand the general
        // relevance search or turn the output of a classifier into truth.
        sealed class ClaimCandidate {
            internal string Left,Right;internal int Common;internal bool Inverse;
        }
        void RecheckClaims(string answer,Passage[] seen,LocalReading r){
            if(r.InternalConflict>0||r.InternalChecks>=2||answer.Length>12000||answer.Length<12)return;
            var slots=new Dictionary<string,List<string>>();
            var pairs=new List<ClaimCandidate>();
            var subjects=new HashSet<string>();
            foreach(var raw in Clauses44.Split(noise.Replace(answer," ")).Take(88)){
                string t=trim.Replace(raw,"").Trim();
                if(t.Length<5||t.Length>68||Avoid.IsMatch(t)||t.Contains("…")||t.Contains("|")||!OppositeSide.IsMatch(t))continue;
                var claim=Factual.Match(t);if(!claim.Success)continue;
                var key=claim.Groups["subject"].Value;
                if(key.Length<2||key.Length>20)continue;
                List<string> stored;
                if(!slots.TryGetValue(key,out stored))slots[key]=stored=new List<string>();
                foreach(var other in stored){
                    if(t==other||!ExactNumbers(t,other))continue;
                    bool clear=LocalPolarity.Opposed(t,other);
                    if(!clear&&!LocalPolarity.SameScope(t,other))continue;
                    bool opposition=opposite.IsMatch(t)!=opposite.IsMatch(other);
                    int n=Keywords(t).Intersect(Keywords(other)).Count();
                    if(!clear&&(!opposition||n<2))continue;
                    if(!subjects.Add(key))break;
                    pairs.Add(new ClaimCandidate{Left=t,Right=other,Common=n,Inverse=clear});break;
                }
                if(stored.Count<4)stored.Add(t);
            }
            foreach(var p in pairs.OrderByDescending(v=>v.Inverse).ThenByDescending(v=>v.Common).Take(2-r.InternalChecks)){
                if(r.InternalChecks>0&&seen.Any(t=>t.Text==p.Left)&&seen.Any(t=>t.Text==p.Right))continue;
                if(!p.Inverse){
                    var a=Encode(p.Left);var b=Encode(p.Right);
                    if(a==null||b==null||Dot(a,b)<.64)continue;
                }
                r.Rechecked++;r.InternalChecks++;
                if(p.Inverse||Infer(p.Left,p.Right)[2]>=.86&&Infer(p.Right,p.Left)[2]>=.80)r.InternalConflict++;
            }
        }
    }
}
