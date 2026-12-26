using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Lens {
    // Per source transcript. Retain a short hash and a rolling prefilter only.
    // A rolling match always needs a second, exact digest check.
    internal sealed class ContextBook {
        static readonly Regex Directive=new Regex(@"^(?:请|麻烦|请记住|记住)?(?:以后|从现在起|从现在开始|今后|之后|后续|一直|每次|每条|始终|永远|接下来)(?:的)?(?:每次|每条|所有)?(?:回复|回答|答复|输出)?(?:都|一律|请|要|必须|需|严格)*(?<verb>包含|出现|不得包含|不要出现|不能包含|不能出现|不得出现|以|用)\s*[「“""](?<text>[^」”""\r\n]{1,60})[」”""]\s*(?<position>开头|结尾|开始|收尾)?[。！!]?$",RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(35));
        internal sealed class Rule {
            public string Hash="";
            public int Length,Position,Born;
            public long Time;
            public ulong Fingerprint,Power=1;
            public bool Exclude,Kept;
            internal bool Meets(string a){
                if(a.Length<Length)return Exclude;
                int start=Position==2?a.Length-Length:0;
                int end=Position==0?a.Length:start+Length;
                ulong value=0;
                unchecked{
                    for(int j=start;j<end;j++){
                        value=value*257+a[j];
                        if(j-start>=Length)value-=Power*a[j-Length];
                        if(j-start+1>=Length&&value==Fingerprint&&Data.Hash(a.Substring(j+1-Length,Length))==Hash)
                            return !Exclude;
                    }
                }
                return Exclude;
            }
        }
        readonly List<Rule> active=new List<Rule>();
        int index;
        string last="";
        int[] previous;
        internal int[] Read(string id,DateTime time,string prompt,string answer,bool reset){
            if(id!=""&&last==id)return previous;
            last=id;previous=null;index++;
            if(reset)active.Clear();
            long stamp=time.ToUniversalTime().Ticks;
            active.RemoveAll(v=>index-v.Born>20||stamp<v.Time||stamp-v.Time>TimeSpan.TicksPerDay*7);
            if(answer.Length==0||answer.Length>64000||prompt.Length>4096||prompt.TrimStart().StartsWith("<")||prompt.Contains("\x60\x60\x60"))return null;
            try{
                string q=prompt.Trim();
                if(Regex.IsMatch(q,@"^(?:请)?(?:取消|撤销|解除|忽略|清除)(?:所有|全部)?(?:之前|前面|原来|上次)?的?(?:所有|全部)?(?:开头|前缀|结尾|后缀|关键词|字词)?(?:的)?(?:要求|规则|限制|约束|指令)[。！!]?$")){
                    active.RemoveAll(r=>Regex.IsMatch(q,"开头|前缀")?r.Position==1:Regex.IsMatch(q,"结尾|后缀")?r.Position==2:Regex.IsMatch(q,"关键词|字词")?r.Position==0:true);
                    return null;
                }
                var m=Directive.Match(q);
                if(m.Success){
                    string text=m.Groups["text"].Value,verb=m.Groups["verb"].Value,pos=m.Groups["position"].Value;
                    if((pos!="")!=(verb=="以"||verb=="用"))return null;
                    var t=new Rule{Born=index,Time=stamp,Hash=Data.Hash(text),Length=text.Length,
                        Position=pos==""?0:pos=="开头"||pos=="开始"?1:2,Exclude=verb.StartsWith("不")};
                    unchecked{foreach(char c in text){t.Fingerprint=t.Fingerprint*257+c;t.Power*=257;}}
                    active.RemoveAll(r=>r.Position==t.Position&&(t.Position!=0||r.Hash==t.Hash));
                    if(active.Count>=6)active.RemoveAt(0);
                    active.Add(t);return null;
                }
                if(active.Count==0||Regex.IsMatch(q,@"^(?:请)?(?:(?:本次|这次|这一次|仅这次|这条|临时)(?:请)?)?(?:(?:只|仅)(?:输出|返回|回复|回答|给出)|(?:用|请用|输出|返回)(?:纯文本|JSON|json|代码块|表格)|(?:不要|不用|取消|忽略|例外|不作限制|无需|去掉|省略|更换|改用)|(?:以|用)[「“""]|[^。；\n]{0,90}(?:翻译成|翻译为|译成|改成英文))"))return null;
                int fail=0,forgot=0;
                foreach(var t in active){
                    if(t.Meets(answer.Trim()))t.Kept=true;
                    else{fail++;if(t.Kept)forgot++;}
                }
                previous=new[]{active.Count,fail,forgot};return previous;
            }catch(RegexMatchTimeoutException){return null;}
        }
        internal static int[] Decode(object raw){
            var values=raw as object[];
            if(values==null||values.Length!=3||values.Any(v=>!(v is int)))return null;
            var a=values.Cast<int>().ToArray();
            return a[0]>=1&&a[0]<=6&&a[1]>=0&&a[1]<=a[0]&&a[2]>=0&&a[2]<=a[1]?a:null;
        }
    }
}
