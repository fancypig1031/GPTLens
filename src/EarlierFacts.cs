using System;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Lens {
    // A tiny, transcript-local memory of supplied binary facts. An explicit
    // reference and an identical subject, predicate and object are required.
    // Hash the proposition without its sign. Do not retain the sentence.
    internal sealed class EarlierFacts {
        readonly Dictionary<string,int> values=new Dictionary<string,int>();
        static readonly Regex Clause=LocalText.Re(@"^(?<s>[\u4e00-\u9fffa-z0-9_.\-]{2,20}?)(?<v>不支持|支持|不允许|禁止|允许|不提供|提供|不包含|包含|不具备|具备|不采用|采用|不使用|使用|不开放|开放|不可用|可用|(?:已经|已|尚未|未|没有|并未)(?:启动|启用|安装|提交|付款|发货|删除|关闭|完成|上线|停用|生效|部署|上传|发布|通过))(?<o>[\u4e00-\u9fffa-z0-9_.+\- ]{0,32})$");
        static readonly Regex Exclude=LocalText.Re(@"之前|过去|目前|如今|暂时|现在|之后|尚且|一直|很快|最近|上[周月次轮]|今天|昨天|明天|当时|[0-9]年|周[一二三四五六日天]|时期|期间|原来|原本|原先|刚才|比起|另一个|预计|后续|如果|假设|举例|例如|设想|假如|想要|计划|希望|将会|可能|建议|是否|能否|会不会|应该|需要|必须|故意|更新|新版本|旧版本|最新版|修正|仍然|才会|所以|对此|以后|过去|也许|比如|但|虽然|或者|准备|确定吗|绝不|对照|错误|纠正|前提|翻译|假定|反例|引述|声称|据说|应该|不仅|而且|吗$|呢$|吧$|的$|[?!？！“”「」<>#\x60]|^(?:我|你|他|她|前|当|暂|上次|请|要|先|仅|不要|这|那|此前|使用|为了|帮|据|让|按|加|给|如果|只有|如何|对|从|该|需|因|后|改|并|将)");
        static readonly Regex Parts=LocalText.Re(@"[。；;\r\n]+|[，,](?=请|能否|是否|帮我|如何|为什么|你)");
        static readonly Regex Multi=LocalText.Re(@"不|没|尚未|需要|必须|条件|未|支持|提供|禁止|可以|允许|包含|采用|使用|具备|通过|能够|运行|可用|开启|[或且和]|无法|因为|所有|部分|只|在.{0,9}时|中$|以后|前$|后$|就|仍|也|还|则|将|再");
        static readonly Regex Flip=LocalText.Re(@"^(?:尚未|未|没有|并未|不|禁止)");
        static readonly Regex Tense=LocalText.Re(@"^(?:已经|已|尚未|未|没有|并未|不)");
        internal bool Empty{get{return values.Count==0;}}
        void Add(string k,int value){
            int prior;
            if(values.TryGetValue(k,out prior))values[k]=prior==value?prior:0;
            else if(values.Count<32)values.Add(k,value);
        }
        internal void Merge(EarlierFacts other){if(other!=null)foreach(var p in other.values)Add(p.Key,p.Value);}
        internal static EarlierFacts Collect(string text){
            var list=new EarlierFacts();
            if(text.Length<5||text.Length>8192||text.Contains("\x60\x60\x60")||MeasureFacts.Rewrite.IsMatch(text))return list;
            foreach(var part in Parts.Split(text).Take(50)){
                string t=part.Trim().Replace("**","");
                if(t.Length<5||t.Length>72||Exclude.IsMatch(t))continue;
                var hit=Clause.Match(t);if(!hit.Success)continue;
                string s=hit.Groups["s"].Value,verb=hit.Groups["v"].Value,o=hit.Groups["o"].Value.Trim();
                if(Multi.IsMatch(s)||Multi.IsMatch(o)||s.EndsWith("已")||s.EndsWith("无")||s.EndsWith("别"))continue;
                string v=verb=="禁止"?"允许":Tense.Replace(verb,"");
                if(o==""&&Regex.IsMatch(v,"支持|提供|禁止|包含|具备|采用|使用|允许"))continue;
                string k=Data.Hash("prior44|"+s+"|"+v+"|"+o);
                list.Add(k,Flip.IsMatch(verb)?-1:1);
            }
            return list;
        }
        internal static void Assess(string q,string answer,Metrics m,CheckBag b){
            if(m.Context==null||m.Context.Claims==null||m.Context.Claims.Empty||
               MeasureFacts.Rewrite.IsMatch(q)||Regex.IsMatch(q,@"真伪|核实|是真的吗|是否属实|情况变了|实际情况|校对|修正|反驳|修改|检查错误|最新|现在|当前|还支持|转述错误"))return;
            var fresh=Collect(q);
            var reply=Collect(answer);
            foreach(var p in reply.values){
                int prior;
                if(p.Value==0||fresh.values.ContainsKey(p.Key)||!m.Context.Claims.values.TryGetValue(p.Key,out prior)||prior==0)continue;
                b.Mark(AnswerChecks.Earlier,p.Key,p.Value==prior);
            }
        }
    }
}
