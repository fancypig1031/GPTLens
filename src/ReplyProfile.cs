using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Lens {
    // Schema shared with extension/checks.js. Only bounded integer counts
    // survive this function. No words, phrases or document hashes are saved.
    internal static class ReplyProfile {
        const int Slots=14;
        static readonly Regex Short=new Regex(@"简短|简洁|精简|只要结论|一句话|不要解释|不用解释|briefly|concise|one sentence",RegexOptions.IgnoreCase);
        static readonly Regex Layout=new Regex(@"表格|清单|列表|分点|列举|列出|markdown|bullet points?|as a table",RegexOptions.IgnoreCase);
        static readonly Regex Code=new Regex(@"只输出代码|只给代码|代码块|json|yaml|csv|code only|纯代码",RegexOptions.IgnoreCase);
        static readonly Regex Repair=new Regex(
            @"^(?:(?:你|您)(?:上次|刚才|刚刚|之前|这次|又)?(?:的回答|的回复|的代码|的修改)?(?:还是|依然|又|根本|并)?(?:算错了|说错了|理解错了|搞错了|答错了|弄错了|没改好|没修好|没有解决|遗漏了|漏掉了)|(?:还是|仍然|依然|修完后还是)(?:报错|不能用|没修好|不对|不行|没有解决)|(?:上次|上条|上一条|刚才|之前)(?:的)?(?:回答|回复|修改|代码)(?:还是|仍然)?(?:错了|有误|不对|有问题)|(?:that(?:'s| is)|your (?:last |previous )?(?:answer|fix) is) (?:still )?(?:wrong|incorrect)|it still (?:fails|doesn.t work|crashes))",
            RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        static readonly Regex ListLine=new Regex(@"^(?:[-*•+] |[0-9]{1,3}[.、)）] |#{1,5} )");
        static readonly Regex Links=new Regex(@"首先|其次|最后|此外|然而|因此|所以|同时|例如|比如|具体来说|换句话说|总结|建议|\b(?:first|second|finally|also|however|therefore|because|example|instead|next|then)\b",RegexOptions.IgnoreCase);
        internal static bool IsCorrection(string prompt){
            return !String.IsNullOrEmpty(prompt)&&prompt.Length<=500&&Repair.IsMatch(prompt.Trim());
        }
        static int Ratio(int v,int n){return Math.Min(1000,1000*v/Math.Max(1,n));}
        internal static int[] Measure(string prompt,string text,bool rendered){
            if(String.IsNullOrWhiteSpace(text)||text.Length<12||text.Length>64000)return null;
            string q=(prompt??"").Substring(0,Math.Min(1800,(prompt??"").Length));
            int chars=0,zh=0,en=0,stops=0,commas=0,marks=0,digits=0,brackets=0,lines=0,lists=0;
            var letters=new HashSet<char>();
            foreach(char c in text){
                if(Char.IsWhiteSpace(c))continue;
                chars++;
                if(c>='\u4e00'&&c<='\u9fff')zh++;
                else if(c>='a'&&c<='z'||c>='A'&&c<='Z')en++;
                if(letters.Count<20&&Char.IsLetter(c))letters.Add(c);
                if("。！？.!?".IndexOf(c)>=0)stops++;
                if("，、,；;：:".IndexOf(c)>=0)commas++;
                if("#>*_~|\x60".IndexOf(c)>=0)marks++;
                if("()（）【】[]「」“”".IndexOf(c)>=0)brackets++;
                if(c>='0'&&c<='9')digits++;
            }
            if(chars<12||letters.Count<6)return null;
            foreach(string line in text.Split('\n')){
                string s=line.TrimStart();
                if(s.Length>0){lines++;if(ListLine.IsMatch(s))lists++;}
            }
            return new[]{1,rendered?1:0,zh*2>en?1:en>zh*4?2:3,
                Code.IsMatch(q)?3:Short.IsMatch(q)?1:Layout.IsMatch(q)?2:0,
                chars,letters.Count,Ratio(lines,chars),Ratio(stops,chars),Ratio(commas,chars),
                Ratio(lists,lines),Ratio(marks,chars),Ratio(digits,chars),Ratio(brackets,chars),Ratio(Links.Matches(text).Count,chars)};
        }
        internal static bool Valid(int[] a){
            return a!=null&&a.Length==Slots&&a[0]==1&&a[1]>=0&&a[1]<=1&&a[2]>=1&&a[2]<=3&&a[3]>=0&&a[3]<=3&&
                a[4]>=12&&a[4]<=64000&&a[5]>=6&&a[5]<=20&&a.Skip(6).All(v=>v>=0&&v<=1000);
        }
        internal static int[] FromWeb(object payload,int chars){
            var raw=payload as object[];
            if(raw==null||raw.Length!=Slots||raw.Any(v=>!(v is int)))return null;
            var values=raw.Cast<int>().ToArray();
            return Valid(values)&&values[1]==1&&values[4]<=chars?values:null;
        }
        internal static bool Eligible(int[] profile){
            return Valid(profile)&&profile[4]>=60&&profile[5]>=10&&profile[3]!=3;
        }
    }
}
