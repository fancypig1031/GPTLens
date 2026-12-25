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
            {"echo","整段复述问题，未见额外回答。"},
            {"equation","发现可能算错的独立整数等式，请检查上下文。"},
            {"truncated","代码围栏未闭合，可能存在输出截断。"},
            {"loop","同一长片段连续重复多次，请核实是否符合要求。"}
        };
        public static string Check(string prompt,string answer){
            if(answer.Length>64000||prompt.Length>4096)return "";
            if(Regex.Matches(answer,@"(?m)^[ \t]{0,3}\x60{3}(?!\x60)").Count%2==1&&
                !answer.Contains("\u0060\u0060\u0060\u0060")&&answer.Contains("\n"))return "truncated";
            if(!Regex.IsMatch(prompt,"反复|重复|照抄|原样|repeat|copy",RegexOptions.IgnoreCase)){
                var seen=new Dictionary<string,int>();
                foreach(var part in Regex.Split(answer,@"[。！？!?\r\n]+").Where(p=>p.Length>=16).Take(500)){
                    int n;seen.TryGetValue(part,out n);seen[part]=n+1;
                    if(n>=3&&part.Length*4>=answer.Length*.45)return "loop";
                }
            }
            if(prompt.Length==0)return "";
            if(prompt.Length>=30&&prompt==answer&&!Regex.IsMatch(prompt,"复述|重复|照抄|原样|repeat|copy",RegexOptions.IgnoreCase))return "echo";
            var date=Regex.Match(prompt,@"^(?:请问)?\s*([12][0-9]{3})[年/-]([0-9]{1,2})[月/-]([0-9]{1,2})日?\s*(?:是)?(?:星期几|周几)[？?。]?$");
            if(date.Success){
                int y=int.Parse(date.Groups[1].Value),mo=int.Parse(date.Groups[2].Value),day=int.Parse(date.Groups[3].Value);
                var w=Regex.Matches(answer,@"(?:星期|周)([日天一二三四五六])");
                if(mo>=1&&mo<=12&&day>=1&&day<=DateTime.DaysInMonth(y,mo)&&w.Count==1&&answer.Length<=80){
                    int actual="日一二三四五六".IndexOf(w[0].Groups[1].Value.Replace("天","日"),StringComparison.Ordinal);
                    return (int)new DateTime(y,mo,day).DayOfWeek==actual?"date_ok":"date_fail";
                }
            }
            var lines=Regex.Match(prompt,@"^(?:请)?(?:严格)?(?:只|仅|恰好|正好)(?:输出|返回|回复)\s*([1-9][0-9]?)\s*行(?:[，。,.：:\s]|$)");
            if(lines.Success)return answer.Split('\n').Count(x=>x.Trim()!="")==int.Parse(lines.Groups[1].Value)?"lines_ok":"lines_fail";
            var limit=Regex.Match(prompt,@"^(?:请)?(?:回复|回答|全文|输出)(?:长度)?(?:不得超过|不超过|最多)\s*([1-9][0-9]{0,3})\s*字(?:[，。,.：:\s]|$)");
            if(limit.Success&&Regex.Matches(answer,@"[\u4e00-\u9fffA-Za-z]").Count>int.Parse(limit.Groups[1].Value))return "limit_fail";
            var lang=Regex.Match(prompt,@"^(?:请)?(?:全程|仅|只|务必)?(?:使用|用)(中文|英文|英语)(?:回答|回复|作答)(?:[，。,.：:\s]|$)");
            if(lang.Success&&answer.Length>=20&&!answer.Contains("\u0060\u0060\u0060")){
                int cn=Regex.Matches(answer,@"[\u4e00-\u9fff]").Count,en=Regex.Matches(answer,"[A-Za-z]").Count;
                bool chinese=lang.Groups[1].Value=="中文";
                if((chinese?cn:en)==0&&(chinese?en:cn)>=15)return "language_fail";
                if((chinese?cn:en)>=15&&(chinese?en:cn)==0)return "language_ok";
            }
            if(!Regex.IsMatch(prompt,@"错误|不正确|反例|判断|找错|错题|wrong|incorrect",RegexOptions.IgnoreCase)){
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
