using System;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Lens {
    internal static class StructuredReply {
        // Structural checks require a closed, unambiguous list. A mention
        // of an item or a request to explain an idea does not prove it.
        static readonly Regex Lead=LocalText.Re(@"(?:^|[，。,：:\s])(?:共(?:有|计)?|一共|合计|总共|分为|分成|包括以下|包含以下|如下|以下|主要有|整理了|归纳为|有|这|下面是|提出|提供了|给出|列出|本次|改了|新增了|解决了|做了|修改了|完成了|一共做了|共完成)\s*(?<n>10|[2-9二两三四五六七八九十])\s*(?:大)?(?:个|项|种|点|类|条|处|份|套|步|组|部分|张|方面|版|轮|个方面)(?:主要|具体|核心|关键|不同|可选|重要|明确|可行|可用|完整|独立)?(?:变动|改进|优化|改动|调整|变化|修改|修复|文件|方案|路径|建议|方法|风险|注意事项|问题|结论|步骤|结果|原因|要点|方面|内容|方向|工作|事项|区别|办法|版本|文档|优点|缺点|功能|选项|措施|附件|交付物|指标|条件)?\s*(?:如下|包括)?\s*[：:]\s*$");
        static readonly Regex Item=LocalText.Re(@"^(?:#{1,4}\s+)?(?:第?(?<id>10|[1-9一二三四五六七八九十])(?:步|[.、）)])(?!\d)|(?<dot>[-+*•])\s+)(?<body>.{2,300})$");
        static readonly Regex Skip=LocalText.Re(@"例如|示例|假设|假如|如果|部分|以下仅|节选|选摘|包括但不限于|比如|等等|可能|至少|大约|最多|预计|前面|之前|[?？]|计划|建议你|要求|举例|预期|^>|^引用");
        static readonly Regex Quoted=LocalText.Re(@"^(?:请|回答|答复|输出|回复|正文|全文|文中|务必|必须|请在回答中|请在正文中|请在回复中|需要|同时){1,4}(?<verb>包含|出现|写出|提到|保留|不得出现|不得包含|不要出现|不能出现|不可出现|不能包含)(?:以下|这些|全部|关键词|字符|字样|文字|文字内容|短语|名称|词语|术语|原文|词|同时|[：:\s]){0,5}(?<words>(?:[「“""][^「」“”""，。,:：\r\n]{1,36}[」”""]\s*(?:、|和|以及|及|与|，|,|及其|并且)?\s*){1,8})[。！!.]?$");
        static readonly Regex ExactWord=LocalText.Re(@"(?:「(?<v>[^「」]{1,36})」|“(?<v>[^“”]{1,36})”|""(?<v>[^""]{1,36})"")");
        internal static void Assess(string q,string a,CheckBag b){
            if(q.Length>0&&q.Length<500&&!q.Contains("\x60")&&!a.Contains("\x60\x60\x60")){
                foreach(string line in Regex.Split(q,@"[；;\n]").Take(8)){
                    var m=Quoted.Match(line.Trim());if(!m.Success)continue;
                    var matches=ExactWord.Matches(m.Groups["words"].Value).Cast<Match>().ToArray();
                    if(matches.Length==0||matches.Length==1&&Regex.IsMatch(q,"^(?:请)?(?:回复|回答|全文|输出|文中|正文)(?:必须包含|必须出现|不得包含|不要出现|不能包含)"))continue;
                    bool yes=!m.Groups["verb"].Value.StartsWith("不");
                    if(yes&&Regex.IsMatch(m.Value,@"禁止|不得|不应|不能|不要|无需"))continue;
                    foreach(var word in matches){
                        string v=word.Groups["v"].Value;
                        if(v.Length==0||v!=v.Trim())continue;
                        bool contains=a.IndexOf(v,StringComparison.Ordinal)>=0;
                        b.Mark(AnswerChecks.Request,"literal/"+Data.Hash(v),contains==yes);
                    }
                }
            }
            if(a.Length>20000||!a.Contains("\n")||a.Contains("\x60\x60\x60")||a.Contains("~~~")||
               !a.Contains(":")&&!a.Contains("：")||b.Row.Checked[AnswerChecks.Request]>0||
               Regex.IsMatch(q,"翻译|复述|抄写|写作|改写|创作|原文|示例|反例|举例|找错|纠错|逐字|列出.{0,3}[一二三四五六七八九十两0-9]"))return;
            var lines=a.Replace("**","").Replace("\r","").Split('\n');
            for(int i=0;i<Math.Min(lines.Length-1,180);i++){
                string lead=lines[i].Trim();
                if(lead.Length>92||Skip.IsMatch(lead))continue;
                var header=Lead.Match(lead);if(!header.Success)continue;
                int count=0,expected=OpenTasks.Number(header.Groups["n"].Value),mode=0;
                var named=new HashSet<string>();
                bool valid=true,closed=false;
                for(int k=i+1;k<=lines.Length;k++){
                    if(k==lines.Length){closed=true;break;}
                    var raw=lines[k];if(String.IsNullOrWhiteSpace(raw))continue;
                    if(raw.StartsWith("  ")||raw.StartsWith("\t")){valid=false;break;}
                    var hit=Item.Match(raw.Trim());
                    if(!hit.Success){
                        closed=count>0&&Regex.IsMatch(raw,@"^(?:#{1,4}\s|总结[：:]|结论[：:]|备注[：:]|---\s*$)");
                        break;
                    }
                    bool numbered=hit.Groups["id"].Success;
                    int style=numbered?1:2;
                    if(mode!=0&&style!=mode||numbered&&OpenTasks.Number(hit.Groups["id"].Value)!=count+1||
                       !named.Add(hit.Groups["body"].Value.Trim())||count>=12){valid=false;break;}
                    mode=style;
                    count++;
                }
                if(closed&&valid&&count>=2){
                    b.Mark(AnswerChecks.Calculation,"enumerated/"+expected+"/"+count,expected==count);
                    return;
                }
            }
        }
    }
}
