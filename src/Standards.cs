using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Lens {
    // These checks are deterministic. They do not use response speed or history.
    internal static class Standards {
        public static readonly Dictionary<string,string> Messages=new Dictionary<string,string>{
            {"date_ok","星期与公历日期相符。"},{"date_fail","所答星期与公历日期不符。"},
            {"lines_ok","非空行数符合要求。"},{"lines_fail","非空行数与明确要求不符。"},
            {"language_ok","通过指定语言的文字检查。"},{"language_fail","回答缺少所要求语言的文字。"},
            {"limit_fail","仅汉字或英文字母的数量已超过上限。"},
            {"keyword_ok","已满足指定字词要求。"},{"keyword_fail","没有满足明确的字词要求。"},
            {"list_ok","列表项数符合明确要求。"},{"list_fail","列表项数与明确要求不符。"},
            {"echo","整段复述问题，未见额外回答。"},
            {"equation","发现可能算错的独立整数等式，请检查上下文。"},
            {"truncated","代码围栏未闭合，可能存在输出截断。"},
            {"loop","同一长片段连续重复多次，请核实是否符合要求。"}
        };
        public static string Check(string prompt,string answer){
            if(answer.Length>64000)return "";
            if(Regex.Matches(answer,@"(?m)^[ \t]{0,3}\x60{3}(?!\x60)").Count%2==1&&
                !answer.Contains("\u0060\u0060\u0060\u0060")&&answer.Contains("\n"))return "truncated";
            if(!Regex.IsMatch(prompt,"反复|重复|照抄|原样|repeat|copy",RegexOptions.IgnoreCase)){
                // Exact consecutive loops can be short in Chinese. Do not
                // treat lists, songs, requested refrains or examples as loops.
                if(answer.Length<=1200&&!Regex.IsMatch(prompt,@"歌词|儿歌|诗歌|练习|副歌|咒语|原文|引用|例子|示例|台词|朗读|仿写|排比|改写")&&
                    !answer.Contains("\x60")&&Regex.IsMatch(answer,@"\A\s*([^\r\n。！？!?]{9,100}[。！？!?])(?:\s*\1){3,}\s*\z"))return "loop";
                var seen=new Dictionary<string,int>();
                foreach(var part in Regex.Split(answer,@"[。！？!?\r\n]+").Where(p=>p.Length>=16).Take(500)){
                    int n;seen.TryGetValue(part,out n);seen[part]=n+1;
                    if(n>=3&&part.Length*4>=answer.Length*.45)return "loop";
                }
            }
            if(prompt.Length==0||prompt.Length>4096)return "";
            if(prompt.Length>=30&&prompt==answer&&!Regex.IsMatch(prompt,"复述|重复|照抄|原样|repeat|copy",RegexOptions.IgnoreCase))return "echo";
            var keyword=Regex.Match(prompt,@"^(?:请)?(?:回复|回答|全文|输出|文中|正文)(必须包含|必须出现|不得包含|不要出现|不能包含)[：: \t]*[「“""]([^」”""\r\n]{1,60})[」”""](?:[。.!！]|$)");
            if(keyword.Success){
                bool require=keyword.Groups[1].Value.StartsWith("必须");
                return answer.Contains(keyword.Groups[2].Value)==require?"keyword_ok":"keyword_fail";
            }
            var list=Regex.Match(prompt,@"^(?:请)?(?:严格)?(?:只|仅|恰好|正好)?(?:列出|给出|输出|提供)\s*([1-9][0-9]?)\s*(?:条|项|点|个)(?!以内|左右|以上|以下|或|到|至)");
            if(list.Success&&!Regex.IsMatch(prompt,@"至少|最多|不超过|分别|每个|各给|每项|每条|比如|例如|示例|任选|可选")&&!answer.Contains("\x60\x60\x60")){
                var rows=answer.Split('\n').Where(z=>z.Trim()!="").ToArray();
                var keys=rows.Select(z=>Regex.Match(z,@"^\s{0,3}(?:(\d{1,2})[.、)）]\s*|([-*•+])\s+)\S")).ToArray();
                if(keys.Length>=2&&keys.All(m=>m.Success)&&
                   (keys.All(m=>m.Groups[2].Success&&m.Groups[2].Value==keys[0].Groups[2].Value)||
                    keys.Select((m,i)=>m.Groups[1].Value==(i+1).ToString()).All(ok=>ok)))
                    return keys.Length==int.Parse(list.Groups[1].Value)?"list_ok":"list_fail";
            }
            var date=Regex.Match(prompt,@"^(?:请问)?\s*([12][0-9]{3})[年/-]([0-9]{1,2})[月/-]([0-9]{1,2})日?\s*(?:是)?(?:星期几|周几)[？?。]?$");
            if(date.Success){
                int y=int.Parse(date.Groups[1].Value),mo=int.Parse(date.Groups[2].Value),day=int.Parse(date.Groups[3].Value);
                var w=Regex.Matches(answer,@"(?:星期|周)([日天一二三四五六])");
                if(mo>=1&&mo<=12&&day>=1&&day<=DateTime.DaysInMonth(y,mo)&&w.Count==1&&answer.Length<=80&&
                    !Regex.IsMatch(answer,@"不|并非|未必|可能|大概|也许|如果|假如|示例|例如|[?？]")){
                    int actual="日一二三四五六".IndexOf(w[0].Groups[1].Value.Replace("天","日"),StringComparison.Ordinal);
                    return (int)new DateTime(y,mo,day).DayOfWeek==actual?"date_ok":"date_fail";
                }
            }
            var lines=Regex.Match(prompt,@"^(?:请)?(?:严格)?(?:只|仅|恰好|正好)(?:输出|返回|回复)\s*([1-9][0-9]?|[一二两三四五六七八九十])\s*行(?:[，。,.：:\s]|$)");
            if(lines.Success)return answer.Split('\n').Count(x=>x.Trim()!="")==(Char.IsDigit(lines.Groups[1].Value[0])?int.Parse(lines.Groups[1].Value):OpenTasks.Number(lines.Groups[1].Value))?"lines_ok":"lines_fail";
            var limit=Regex.Match(prompt,@"^(?:请)?(?:回复|回答|全文|输出)(?:长度)?(?:不得超过|不超过|最多)\s*([1-9][0-9]{0,3})\s*字(?:[，。,.：:\s]|$)");
            if(limit.Success&&Regex.Matches(answer,@"[\u4e00-\u9fffA-Za-z]").Count>int.Parse(limit.Groups[1].Value))return "limit_fail";
            var lang=Regex.Match(prompt,@"^(?:请)?(?:全程|仅|只|务必)?(?:使用|用)(中文|英文|英语)(?:回答|回复|作答)(?:[，。,.：:\s]|$)");
            if(lang.Success&&answer.Length>=20&&!answer.Contains("\u0060\u0060\u0060")){
                int cn=Regex.Matches(answer,@"[\u4e00-\u9fff]").Count,en=Regex.Matches(answer,"[A-Za-z]").Count;
                bool chinese=lang.Groups[1].Value=="中文";
                if((chinese?cn:en)==0&&(chinese?en:cn)>=15)return "language_fail";
                if((chinese?cn:en)>=15&&(chinese?en:cn)==0)return "language_ok";
            }
            if(!LocalText.QuotedTask(prompt)&&!Regex.IsMatch(answer,@"(?:错误|反面)示例|错误示范|不要写|算错了|有人说|不成立|假设如下|误写为|\x60{3}")&&!Regex.IsMatch(prompt,@"错误|不正确|反例|判断|找错|错题|wrong|incorrect",RegexOptions.IgnoreCase)){
                foreach(Match m in Regex.Matches(answer,@"(?m)^[ \t]*([0-9]{1,6})[ \t]*([+\-*×−])[ \t]*([0-9]{1,6})[ \t]*[=＝][ \t]*(-?[0-9]{1,15})[。.]?[ \t]*\r?$")){
                    long a=long.Parse(m.Groups[1].Value),b=long.Parse(m.Groups[3].Value);
                    string op=m.Groups[2].Value;
                    if((op=="+"?a+b:op=="-"||op=="−"?a-b:a*b)!=long.Parse(m.Groups[4].Value))return "equation";
                }
            }
            return "";
        }
    }
}
