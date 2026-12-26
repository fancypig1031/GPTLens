using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace Lens {
    // Only bounded counters are archived. Never retain text, token IDs,
    // embeddings or named entities on a report.
    internal sealed class FactReading {
        public int Ratios,RatioErrors,Fields,FieldErrors;
        internal int Count {get{return Ratios+Fields;}}
        internal int Failed {get{return RatioErrors+FieldErrors;}}
        internal string Reason {get{
            if(RatioErrors>0)return "比例与分子、分母不符";
            if(FieldErrors>0)return "数值与给定材料不符";
            if(Ratios>0&&Fields>0)return "比例与材料数值均已核对";
            return Ratios>0?Ratios+" 个比例复算相符":Fields+" 项材料数值相符";
        }}
        internal static FactReading FromWeb(object data,int length,int ask){
            var cells=data as object[];
            if(cells==null||cells.Length!=4||cells.Any(x=>!(x is int)||(int)x<0||(int)x>8))return null;
            var n=cells.Cast<int>().ToArray();
            var f=new FactReading{Ratios=n[0],RatioErrors=n[1],Fields=n[2],FieldErrors=n[3]};
            return f.Count>0&&f.RatioErrors<=f.Ratios&&f.FieldErrors<=f.Fields&&
                length>=f.Ratios*6+f.Fields*3&&ask>=f.Fields*3?f:null;
        }
    }
    internal sealed class LocalReading {
        public int Mode,Goals,Hits,Grounded,Compared,Supported,Conflict,InternalChecks,InternalConflict;
        public int Required,Addressed,Contrary,Carried;
        public int Inferences,Focal,Rechecked,CitedPairs,CitedAgreement,CitedConflict;
        public bool Natural;
        public bool Copied,Clipped;
        internal bool Concern {get{return Conflict>0||CitedConflict>0||InternalConflict>0||Contrary!=0;}}
        internal bool Confirmed {get{return Supported+CitedAgreement>0&&!Concern&&!Copied&&!Clipped;}}
        internal string Summary {get{
            if(CitedConflict>0)return "引用原文与声明可能矛盾";
            if(Conflict>0)return "回复与给定材料可能矛盾";
            if(InternalConflict>0)return "回复前后可能矛盾";
            if(Contrary!=0)return ((Contrary&Carried)!=0?"与先前要求相反":"与要求相反")+" · "+LocalDirectives.Names(Contrary);
            if(Copied)return "主要重复提问";
            if(Required!=0)return "提到 "+LocalDirectives.Count(Addressed)+"/"+LocalDirectives.Count(Required)+" 项约束";
            if(CitedAgreement>0)return "原文支持 "+CitedAgreement+" 处引用";
            if(Supported>0)return "材料支持 "+Supported+" 处表述";
            if(Focal>0&&Hits==0)return "回应了选中段落的主题";
            if(Goals<1)return "未提取到独立要点";
            if(Hits==0)return Clipped?"片段未匹配到主题":"未匹配到提问重点";
            return "涉及 "+Hits+"/"+Goals+" 个提问要点";
        }}
        internal bool Valid(){
            return CitedPairs>=0&&CitedPairs<=2&&CitedConflict>=0&&CitedAgreement>=0&&CitedConflict+CitedAgreement<=CitedPairs&&Inferences>=CitedPairs&&Inferences<=24&&Focal>=0&&Focal<=1&&Rechecked>=0&&Rechecked<=2&&
                (Mode==2||Inferences+Rechecked==0)&&(Mode==1||Mode==2)&&Goals>=0&&Goals<=4&&Hits>=0&&Hits<=Goals&&Grounded>=0&&Grounded<=Hits&&
                Compared>=0&&Compared<=3&&Supported>=0&&Conflict>=0&&Supported+Conflict<=Compared&&
                InternalChecks>=0&&InternalChecks<=2&&InternalConflict>=0&&InternalConflict<=InternalChecks&&
                (Mode==2||Compared+InternalChecks==0)&&LocalDirectives.Valid(this);
        }
    }
    internal static class LocalText {
        internal static Regex Re(string pattern){
            return new Regex(pattern,RegexOptions.CultureInvariant|RegexOptions.IgnoreCase,TimeSpan.FromMilliseconds(50));
        }
        static readonly Regex Editor=Re(@"(?m)^## My request[^\r\n]*\r?\n");
        static readonly Regex Src=Re(@"(?:\A|[\n。；])\s*(?:(?:请)?(?:根据|依据)?(?:以下|下列|给定)?(?:原文|材料|资料|已知条件|已知数据|数据|背景|输入|记录|事实|参考文本|source|context)|已知)\s*[:：]\s*");
        static readonly Regex End=Re(@"(?:^|[\n。；])\s*(?:请|问题[:：]|任务[:：]|要求[:：]|根据以上|据此|如何|为什么|能否|question:|task:)");
        static readonly Regex Formatting=Re(@"\*{1,2}|\x60|\]\([^\r\n()]{1,512}\)");
        static readonly Regex Ratio=Re(@"(?<![\d.,/+−-])(?<a>[0-9]{1,7})\s*[/÷／]\s*(?<b>[1-9][0-9]{0,6})\s*(?:[=≈（(]|约为|即|等于|[，,]?\s*(?:比例|占比|通过率|覆盖率|完成率)(?:约为|约|为|是|[：:])?)\s*(?<p>[0-9]{1,5}(?:\.[0-9]{1,4})?)\s*[%％]");
        static readonly Regex Field=Re(@"(?:\A|[\r\n。；，,;])\s*(?:[-•]\s*)?(?<label>[\u4e00-\u9fffa-z][\u4e00-\u9fffa-z0-9 _-]{1,18}?)\s*(?:为|是|[=：:])\s*(?<v>[0-9]{1,9}(?:\.[0-9]{1,4})?)(?![,，][0-9])\s*(?<unit>万条|万人|万元|分钟|小时|字节|条|项|例|次|个|人|元|天|秒|页|毫秒|份|件|行|组|字|张|台|套|段|%|％|ms|mib|mb|gb|gib|kg|km)?\s*(?=[\r\n。；，,;]|\z)");
        static readonly Regex SkipLabel=Re(@"目标|预期|预算|估算|需要|可能|修改|改成|提高|计划|希望|预计|不是|如果|应该|例如|约为|样例|错误|假设|拟定|调整|建议|上限|不少|以上|以下");
        static readonly Regex Example=Re(@"算错了|算错的|算错啦|错误说法|错误地|有人说|有人写|错误答案|反例|错误示范|错误示例|不要写|误写|写错|不应|不是|并非|假设|示例|例如|错误地|不成立|不正确|有误|是否正确|不等于|不应为|误认为|不能写|为例|若把|误算|[?？]|^\s*>");
        static readonly Regex ExampleTask=Re(@"原样|逐字|逐句照搬|照抄|照录|一字不改|一字不差|不要改动|复印原文|复制(?:以下|下面|这段|这句)|不成立的|反例|错题|举.{0,5}(?:例子|例)|(?:举|做|给|造|构造|设计|生成|写|演示).{0,10}(?:错误|不正确|错的|荒谬|反面|无效)(?:的|示例|算式|例子|案例|例)|给.{0,6}错误示范|故意.{0,6}(?:错|假)|请翻译|翻译(?:这|下|成|为|以|：|:)|\b(?:verbatim|counterexample|copy exactly|give an incorrect|invalid example)\b");
        internal static bool QuotedTask(string q){
            if(String.IsNullOrWhiteSpace(q))return false;
            try{return ExampleTask.IsMatch(Prompt(q));}catch(RegexMatchTimeoutException){return true;}
        }
        internal static string Cut(string s,int limit){
            if(String.IsNullOrEmpty(s))return "";
            return s.Length<=limit?s:s.Substring(0,Char.IsHighSurrogate(s[limit-1])?limit-1:limit);
        }
        internal static string Prompt(string q){
            if(String.IsNullOrWhiteSpace(q)||q.Length>64000)return "";
            q=q.Trim();
            if(q.StartsWith("# ")){
                var m=Editor.Matches(q);
                if(m.Count!=1)return "";
                q=q.Substring(m[0].Index+m[0].Length).Trim();
            }
            if(q.StartsWith("<send_user_message_question_reply>")&&q.EndsWith("</send_user_message_question_reply>")&&q.Length<12000){
                int i=q.IndexOf('>'),j=q.LastIndexOf('<');
                if(j<=i)return "";
                try{
                    var rows=new JavaScriptSerializer().DeserializeObject(q.Substring(i+1,j-i-1)) as object[];
                    if(rows==null)return "";
                    q=String.Join(" ",rows.OfType<Dictionary<string,object>>().Select(v=>v.Str("answer"))).Trim();
                }catch(ArgumentException){return "";}catch(InvalidOperationException){return "";}
            }
            return q.StartsWith("<")||q.StartsWith("[{")?"":q;
        }
        // A question by itself is never an independent reference.
        internal static string Source(string q,out string goal){
            goal=q;var m=Src.Match(q);
            if(!m.Success||Src.Match(q,m.Index+m.Length).Success)return "";
            string body=q.Substring(m.Index+m.Length);
            var end=End.Match(body);
            goal=(q.Substring(0,m.Index)+" "+(end.Success?body.Substring(end.Index):"")).Trim();
            string material=(end.Success?body.Substring(0,end.Index):body).Trim();
            if(material.Length<4||material.Length>4096||material.Contains("假设")||material.Contains("\x60\x60\x60"))return "";
            return material;
        }
        static Dictionary<string,decimal?> Fields(string text){
            var dict=new Dictionary<string,decimal?>(StringComparer.Ordinal);
            foreach(Match m in Field.Matches(text).Cast<Match>().Take(48)){
                var label=m.Groups["label"].Value.Trim();
                if(SkipLabel.IsMatch(label))continue;
                string key=label.ToLowerInvariant()+"/"+m.Groups["unit"].Value.ToLowerInvariant().Replace('％','%');
                decimal value=Decimal.Parse(m.Groups["v"].Value,CultureInfo.InvariantCulture);
                decimal? prior;
                dict[key]=!dict.TryGetValue(key,out prior)||prior==value?value:(decimal?)null;
            }
            return dict;
        }
        internal static FactReading Inspect(string question,string answer){
            if(QuotedTask(question)||answer.Length<4||answer.Length>16000||answer.Contains("\x60\x60\x60"))return null;
            var result=new FactReading();
            try{
                var clean=Formatting.Replace(answer,"");
                var seen=new Dictionary<string,bool>();
                foreach(var line in clean.Split('\n','。','；').Take(180)){
                    if(line.Length>500||Example.IsMatch(line))continue;
                    foreach(Match m in Ratio.Matches(line)){
                        var a=Decimal.Parse(m.Groups["a"].Value,CultureInfo.InvariantCulture);
                        var b=Decimal.Parse(m.Groups["b"].Value,CultureInfo.InvariantCulture);
                        var p=m.Groups["p"].Value;
                        int pos=p.IndexOf('.');
                        int decimals=pos<0?0:p.Length-pos-1;
                        var rate=a*100/b;
                        var stated=Decimal.Parse(p,CultureInfo.InvariantCulture);
                        decimal tolerance=.5m;
                        for(int i=0;i<decimals;i++)tolerance/=10;
                        string key=m.Groups["a"].Value+"/"+m.Groups["b"].Value;
                        bool match=Math.Abs(stated-rate)<=tolerance;
                        if(seen.ContainsKey(key))seen[key]&=match;
                        else if(seen.Count<8)seen.Add(key,match);
                    }
                }
                result.Ratios=seen.Count;result.RatioErrors=seen.Values.Count(ok=>!ok);
                string goal;
                var material=Source(Prompt(question),out goal);
                if(material!=""&&!Example.IsMatch(material)&&!Regex.IsMatch(goal,@"更正|纠正|假设|改为|改成|替换|模拟|预测|修改|翻倍|换算|增长|减少|调整|假如|若")&&!Example.IsMatch(clean)){
                    var source=Fields(Formatting.Replace(material,""));
                    foreach(var kv in Fields(clean)){
                        decimal? truth;
                        if(!kv.Value.HasValue||!source.TryGetValue(kv.Key,out truth)||!truth.HasValue)continue;
                        result.Fields++;
                        if(kv.Value!=truth)result.FieldErrors++;
                        if(result.Fields==8)break;
                    }
                }
            }catch(RegexMatchTimeoutException){return null;}
            return result.Count>0?result:null;
        }
    }
}
