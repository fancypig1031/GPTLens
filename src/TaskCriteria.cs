using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Lens {
    // Versioned bounded wire format shared with extension/audit.js. Only the
    // six explicit durable settings are retained in the chat baseline.
    internal static class TaskCriteria {
        public const int Size=25,Here=8,Later=14,Terms=20,Missing=21,Reminder=22,Known=23,Question=24;
        public static readonly string[] Names={"语言","JSON","表格","代码块","字数","行数"};
        static readonly int[] Max={2,3,2,2,9999,99};
        const RegexOptions Flags=RegexOptions.IgnoreCase|RegexOptions.CultureInvariant;
        static readonly Regex Lead=new Regex(@"^(?:(?:请|麻烦|务必|你|回答时|回复时|记住|记得|请记住|请记得|please)\s*)*(?:(从下一条开始|从下次开始|从现在开始|从现在起|本对话中|这个对话里|整个对话|今后|以后|后续|之后|接下来|往后|每次|始终|一直|永远|from now on|for the rest of this chat|always)\s*)?(?:(?:的答复|的回答|的回复|每次回复|每次回答|每次|每条回复|每个回答|所有回复|所有回答|回复(?=都)|回答(?=都)|都|一律|请|严格|必须(?!包含|出现)|务必|始终|但这次|这一次|这次|这条|这一条|仅这次|本次|临时|改为|改成|改|please|this time)\s*)*",Flags,TimeSpan.FromMilliseconds(30));
        static readonly Regex Lang=new Regex(@"^(?:(?:只|仅|全程)?(?:使用|用)(中文|英文|英语)(?:回答|回复|作答|输出)?|(?:只用)?(中文|英文|英语)(?:回答|回复|作答|输出)|(?:answer|respond|reply)(?: only)? in (english|chinese))\s*$",Flags);
        static readonly Regex Json=new Regex(@"^(?:(?:只|仅|必须)?(?:输出|返回|回复|给出|用|使用)(?:一个)?\s*(?:合法的?|有效的?)?\s*JSON\s*(对象|数组)?(?:格式)?(?:回答|回复)?|(?:return|output|respond with|reply with) (?:only )?(?:valid )?json(?: only)?)\s*$",Flags);
        static readonly Regex Limit=new Regex(@"^(?:回复|回答|全文|输出|篇幅|长度|字数)?(?:长度)?(?:限制在|控制在|不得超过|不超过|最多|上限为)\s*([1-9][0-9]{0,3})\s*(?:个)?字(?:以内)?\s*$",Flags);
        static readonly Regex Lines=new Regex(@"^(?:只|仅|恰好|正好)?(?:输出|返回|回复|写)\s*([1-9][0-9]?)\s*行\s*$",Flags);
        static readonly Regex Shape=new Regex(@"^(不要|不用|别用|禁止|不许|不得|不使用|不能|不要再|只|仅)?(?:再)?(?:用|使用|包含|输出|给出|返回)?\s*(?:markdown\s*)?(表格|代码块)(?:形式|格式)?(?:回答|回复|输出|展示|呈现)?\s*$",Flags);
        static readonly Regex Literal=new Regex(@"^(?:回复|回答|全文|输出|文中|正文)?(必须包含|必须出现|不得包含|不要出现|不能包含|包含关键词)\s*[「“""]([^」”""\r\n]{1,60})[」”""]$",Flags);
        static readonly Regex Clear=new Regex(@"^(?:取消|解除|撤销|忽略|清除|不再遵守|不用再遵守)(?:所有|全部)?(?:之前|此前|前面|原来|上次)?的?(?:所有|全部)?(语言|JSON|表格|代码块|字数|行数|格式)?(?:的)?(?:限制|要求|规则|约束|指令)$",Flags);
        static readonly Regex Scope=new Regex(@"^(?:从现在起|从现在开始|从下次开始|今后|以后|后续|之后|接下来|每次|从下一条开始|from now on|always)$",Flags);
        static readonly Regex Translation=new Regex(@"^(?:(?:帮我|把|将|请|直接|仅|只)?[^。；，：]{0,48}?(?:翻译(?:成|为|到)|译成|译为|改写成|translate (?:into|to) )\s*(?:中|英|法|日|德|西班牙|english|chinese)|(?:只|仅)?(?:给出|输出|返回|回复)?(?:中|英|法|日|德)文译文)",Flags,TimeSpan.FromMilliseconds(30));
        static readonly Regex FreeJson=new Regex(@"^(?:(?:不再|别再|别|不用|不要|无需|禁止|不必)(?:再)?(?:输出|使用|用|返回|给出|按)?\s*JSON(?:\s*(?:对象|数组|格式))?(?:了|回答|输出)?|(?:恢复|改用|使用|用)(?:普通回答|自然语言|纯文本)(?:回答|输出)?|(?:no|stop using|do not use) json)$",Flags,TimeSpan.FromMilliseconds(30));
        static readonly Regex NewTable=new Regex(@"^(?:(?:把|将)[^。；，：]{1,60})?(?:整理成|改成|转换为|改为|做成|列成|汇总成|生成)(?:一张|一个)?(?:markdown\s*)?表格$",Flags,TimeSpan.FromMilliseconds(30));
        static readonly Regex NewLength=new Regex(@"^(?:写|生成|提供|来|给我|给出|改写成|扩展到|扩写成|精简到|扩写到|扩充至|扩充到|缩短到|输出)(?:一段|一篇|一个|篇幅)?(?:大约|大概|约|至少|不少于)?\s*[1-9][0-9]{0,4}\s*(?:个)?字(?:左右|以上|以内|的|介绍|说明|文章|报告|总结|$)",Flags,TimeSpan.FromMilliseconds(30));
        static readonly Regex ExactNow=new Regex(@"^(?:只|仅)(?:回复|回答|输出|返回)\s*[「“""]([^」”""\r\n]{1,100})[」”""]$",Flags,TimeSpan.FromMilliseconds(30));
        static readonly Regex Table=new Regex(@"(?:^|\n)[^\r\n]{0,250}\|[^\r\n]{0,250}\r?\n[ \t]*\|?[ \t]*:?-{2,}:?[ \t]*\|[ \t]*:?-{2,}:?",RegexOptions.None,TimeSpan.FromMilliseconds(35));
        internal static readonly string[] Topics={"系统","浏览器","套餐","预算"};
        // Remember only that a category was given, never its value.
        static readonly Regex[] Supplied={
            new Regex(@"(?:^|[，,。!！\n])\s*(?:我(?:这边)?(?:的)?(?:电脑|手机|操作系统|系统)?(?:上)?(?:用的?是|用的是|用|是|使用的是|使用|为)|(?:手机|电脑|操作系统|系统)(?:是|为)|当前系统为)?\s*(?:Windows(?:\s*(?:10|11))?|macOS|iOS|Android|安卓(?:系统)?|Linux|Ubuntu)(?=$|[，,。；;\s！!])",Flags),
            new Regex(@"(?:^|[，,。!！\n])\s*(?:我(?:这边)?(?:的)?(?:浏览器)?(?:用的?是|用|是|使用的是|使用|为)|浏览器(?:是|为))\s*(?:Chrome|Edge|Firefox|Safari|谷歌浏览器|火狐浏览器)(?=$|[，,。；;\s！!])",Flags),
            new Regex(@"(?:^|[，,。!！\n])\s*(?:我(?:现在|目前)?(?:的)?(?:套餐|订阅)?(?:用的?是|用|是|使用的是|使用|为|订阅的是)|(?:当前)?套餐(?:是|为))\s*(?:ChatGPT\s*)?(?:Plus|Pro(?:\s*(?:100|200))?|Team|Business|Free|免费版)(?=$|[，,。；;\s！!])",Flags),
            new Regex(@"(?:^|[，,。!！\n])\s*(?:我的|我的总|总)?预算(?:是|为|只有|大概是|大约是|上限是|[：:])\s*(?:人民币|美元|¥|￥|\$)?\s*[0-9]{1,9}",Flags),
        };
        static readonly Regex[] AskedAgain={
            new Regex(@"^(?:请问|想问一下|麻烦告诉我|请告诉我|能否告诉我)?\s*(?:(?:你|您)(?:的)?(?:电脑|手机)?(?:上)?(?:用的?是|使用的?是|是|用|使用)?(?:什么|哪种|哪个)(?:操作)?系统|(?:你|您)的(?:操作)?系统是(?:什么|哪种|哪个))[？?]$",Flags),
            new Regex(@"^(?:请问|想问一下|麻烦告诉我|请告诉我|能否告诉我)?\s*(?:(?:你|您)(?:现在|平时|目前)?(?:用的?是|使用的?是|用|使用)(?:什么|哪种|哪个)浏览器|(?:你|您)的浏览器是(?:什么|哪种|哪个))[？?]$",Flags),
            new Regex(@"^(?:请问|想问一下|麻烦告诉我|请告诉我|能否告诉我)?\s*(?:(?:你|您)(?:现在|目前)?(?:用的?是|使用的?是|订阅的?是|用|使用)(?:什么|哪种|哪个)(?:ChatGPT\s*)?套餐|(?:你|您)的(?:ChatGPT\s*)?套餐是(?:什么|哪种|哪个))[？?]$",Flags),
            new Regex(@"^(?:请问|想问一下|麻烦告诉我|请告诉我|能否告诉我)?\s*(?:(?:你|您)的(?:总)?预算(?:是|大概是|约为|大约是)?多少(?:元|钱)?)[？?]$",Flags),
        };
        static void Details(int[] f,string prompt,string answer){
            if(prompt.Length>1200||prompt.Contains("\x60")||prompt.TrimStart().StartsWith("<")||prompt.Contains("例如"))return;
            bool ask=answer.Length<=480&&!Regex.IsMatch(prompt,@"翻译|改写|举例|问卷|采访|调查|扮演|模拟|对话|提问|问我|面试|剧本|台词|文案|问答|例句|示例|举个|写一");
            string last=ask?answer.Trim().Split('\n').Last().Trim():"";
            for(int i=0;i<Topics.Length;i++){
                if(Supplied[i].IsMatch(prompt))f[Known]|=1<<i;
                if(last.Length>0&&last.Length<64&&AskedAgain[i].IsMatch(last))f[Question]|=1<<i;
            }
        }
        static void Set(int[] f,int k,int value,bool persistent){
            int id=Here+k;
            int start=persistent?Later:Here;
            if(k==1&&value>0){
                if(f[start+2]==1)f[start+2]=-1;
                if(f[start+3]==1)f[start+3]=-1;
            }
            if((k==2||k==3)&&value==1&&f[start+1]>0)f[start+1]=-1;
            if(persistent){
                f[Later+k]=value;
                if(f[id]==0)f[id]=-1; // acknowledging a future rule is not a test
            }else f[id]=value;
        }
        static void Conditions(int[] f,string prompt,string answer){
            if(prompt.Length>4096||prompt.Contains("\x60\x60\x60")||prompt.TrimStart().StartsWith("<"))return;
            string part=Regex.Replace(prompt,@"(?:^|\n)\s*(?:[-*•] |[0-9]{1,2}[.、)]\s*)","\n");
            bool carry=false;
            var words=new HashSet<string>();
            foreach(var raw in Regex.Split(part,@"([。！？!?；;，,：:\r\n]+)").Take(48)){
                string s=raw.Trim();
                if(s.Length==0)continue;
                if("，,：:；;。！？!?".IndexOf(s[0])>=0){
                    if(s.IndexOfAny("。！？!?".ToCharArray())>=0)carry=false;
                    continue;
                }
                if(s.Length>165||s.StartsWith(">")){carry=false;continue;}
                if(Scope.IsMatch(s)){carry=true;continue;}
                var head=Lead.Match(s);s=s.Substring(head.Length).Trim();
                bool temporary=Regex.IsMatch(head.Value,@"这一次|这次|这条|这一条|本次|临时|this time",Flags);
                if(temporary&&(s=="例外"||s=="不作限制"||s=="不限格式")){
                    for(int j=0;j<6;j++)if(s!="不限格式"||j>=1&&j<=3)f[Here+j]=-1;
                    carry=false;continue;
                }
                bool durable=!temporary&&(head.Groups[1].Success||carry);
                carry=durable;
                Match clear=Clear.Match(s);
                if(clear.Success){
                    var name=clear.Groups[1].Value;
                    for(int j=0;j<6;j++)if(name==""||String.Equals(Names[j],name,StringComparison.OrdinalIgnoreCase)||name=="格式"&&j>=1&&j<=3){
                        f[Here+j]=-1;if(!temporary)f[Later+j]=-1;
                    }
                    continue;
                }
                if(ExactNow.IsMatch(s)){for(int j=0;j<6;j++)f[Here+j]=-1;carry=false;continue;}
                if(Translation.IsMatch(s))f[Here]=-1;
                if(NewLength.IsMatch(s))f[Here+4]=-1;
                if(FreeJson.IsMatch(s)){
                    f[Here+1]=-1;if(durable||!temporary&&s.StartsWith("恢复"))f[Later+1]=-1;
                    continue;
                }
                if(NewTable.IsMatch(s)||s=="表格"&&Regex.IsMatch(head.Value.TrimEnd(),"(?:改为|改成)$")){Set(f,2,1,durable);continue;}
                var m=Lang.Match(s);
                if(m.Success){Set(f,0,Regex.IsMatch(s,@"中文|chinese",Flags)?1:2,durable);continue;}
                m=Json.Match(s);
                if(m.Success){Set(f,1,m.Groups[1].Value=="对象"?1:m.Groups[1].Value=="数组"?2:3,durable);continue;}
                m=Limit.Match(s);if(m.Success){Set(f,4,int.Parse(m.Groups[1].Value),durable);continue;}
                m=Lines.Match(s);if(m.Success){Set(f,5,int.Parse(m.Groups[1].Value),durable);continue;}
                m=Shape.Match(s);
                if(m.Success&&s!=m.Groups[2].Value){
                    bool negative=Regex.IsMatch(s,@"^(?:不|别|禁)");
                    Set(f,m.Groups[2].Value=="表格"?2:3,negative?2:1,durable);continue;
                }
                carry=false;
                m=Literal.Match(s);
                if(m.Success&&!durable&&words.Count<8&&words.Add(m.Groups[2].Value)){
                    bool need=m.Groups[1].Value.StartsWith("必")||m.Groups[1].Value=="包含关键词";
                    f[answer.Contains(m.Groups[2].Value)==need?Terms:Missing]++;
                }
            }
        }
        // A bounded syntax check, matching JSON.parse on the extension side.
        // JavaScriptSerializer also accepts some JavaScript object literals.
        sealed class JsonReader {
            readonly string input;
            int pos;
            bool tooDeep;
            static readonly Regex Number=new Regex(@"\G-?(?:0|[1-9][0-9]*)(?:\.[0-9]+)?(?:[Ee][+-]?[0-9]+)?",RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(40));
            public JsonReader(string value){input=value;}
            void Space(){while(pos<input.Length&&" \t\r\n".IndexOf(input[pos])>=0)pos++;}
            bool Take(char ch){if(pos>=input.Length||input[pos]!=ch)return false;pos++;return true;}
            bool Quoted(){
                if(!Take('"'))return false;
                while(pos<input.Length){
                    char c=input[pos++];
                    if(c=='"')return true;
                    if(c<32)return false;
                    if(c!='\\')continue;
                    if(pos>=input.Length)return false;
                    char escaped=input[pos++];
                    if(escaped=='u'){
                        for(int j=0;j<4;j++)if(pos>=input.Length||!Uri.IsHexDigit(input[pos++]))return false;
                    }else if("\"\\/bfnrt".IndexOf(escaped)<0)return false;
                }
                return false;
            }
            bool Value(int depth){
                if(depth>48){tooDeep=true;return false;}
                Space();
                if(pos>=input.Length)return false;
                char c=input[pos];
                if(c=='"')return Quoted();
                if(c=='{'||c=='['){
                    bool obj=c=='{';
                    char close=obj?'}':']';
                    pos++;Space();
                    if(Take(close))return true;
                    do{
                        Space();
                        if(obj){
                            if(!Quoted())return false;
                            Space();if(!Take(':'))return false;
                        }
                        if(!Value(depth+1))return false;
                        Space();
                        if(Take(close))return true;
                    }while(Take(','));
                    return false;
                }
                string word=c=='n'?"null":c=='t'?"true":c=='f'?"false":null;
                if(word!=null){
                    if(pos+word.Length>input.Length||String.CompareOrdinal(input,pos,word,0,word.Length)!=0)return false;
                    pos+=word.Length;return true;
                }
                var number=Number.Match(input,pos);
                if(!number.Success)return false;
                pos+=number.Length;return true;
            }
            internal int Shape(){
                if(!Value(0))return tooDeep?0:3;
                Space();return pos!=input.Length?3:input[0]=='{'?1:2;
            }
        }
        internal static int JsonShape(string input){
            if(input.Length>64000)return 0;
            if(input.Length==0||input[0]!='{'&&input[0]!='[')return 3;
            try{return new JsonReader(input).Shape();}catch(RegexMatchTimeoutException){return 0;}
        }
        internal static int[] Read(string prompt,string answer){
            if(String.IsNullOrEmpty(answer)||answer.Length>64000)return null;
            int[] f=new int[Size];f[0]=2;
            try{
                prompt=prompt??"";
                Conditions(f,prompt,answer);
                Details(f,prompt,answer);
                if(prompt.Length<=500&&Regex.IsMatch(prompt,@"^(?:(?:你|您)(?:是不是|又|怎么|都|已经|好像|把)?(?:又)?(?:忘了|忘记了|没记住|没有记住|没遵守|忽略了)|我(?:之前|早就|已经|前面|刚才)(?:已经|就)?(?:说过|明确说|提过|要求过)|you forgot|as I (?:said|told you) (?:already|before))",Flags))f[Reminder]=1;
                bool code=Regex.IsMatch(answer,@"(?m)^[ \t]{0,3}(?:\x60{3,}|~{3,})");
                f[4]=code?1:2;
                f[3]=code?0:Table.IsMatch(answer)?1:2;
                string a=answer.Trim();
                bool obj=a.StartsWith("{"),arr=a.StartsWith("[");
                f[2]=JsonShape(a);
                int cn=0,en=0,rest=0;
                foreach(char c in a){
                    if(c>='\u4e00'&&c<='\u9fff')cn++;
                    if(c>='A'&&c<='Z'||c>='a'&&c<='z')en++;
                    if(!Char.IsWhiteSpace(c))rest++;
                }
                if(!code&&!obj&&!arr&&a.Length>=15){
                    if(cn>=10&&cn>=en*2)f[1]=1;
                    if(en>=15&&cn==0)f[1]=2;
                }
                f[5]=cn+en;f[6]=rest;
                f[7]=a.Split('\n').Count(v=>v.Trim()!="");
                return f;
            }catch(RegexMatchTimeoutException){return null;}
        }
        internal static int[] FromWeb(object payload,int chars){
            var a=payload as object[];
            if(a==null||a.Length!=Size||a.Any(v=>!(v is int)))return null;
            var f=a.Cast<int>().ToArray();
            if(chars<=0||chars>64000||f[0]!=2||f[Known]<0||f[Known]>15||f[Question]<0||f[Question]>15||f[1]<0||f[1]>2||f[2]<0||f[2]>3||f[3]<0||f[3]>2||f[4]<0||f[4]>2||
                f[5]<0||f[5]>f[6]||f[6]>chars||f[7]<0||f[7]>chars||f[Terms]<0||f[Missing]<0||
                f[Terms]>8||f[Missing]>8||f[Terms]+f[Missing]>8||f[Reminder]<0||f[Reminder]>1)return null;
            for(int j=0;j<6;j++)foreach(int k in new[]{Here+j,Later+j})if(f[k]<-1||f[k]>Max[j])return null;
            return f;
        }
        // Earlier single-rule shortcuts must respect a later replacement.
        internal static string Resolve(string code,int[] f){
            if(f==null||f.Length!=Size||String.IsNullOrEmpty(code))return code;
            string name=code.Split('_')[0];
            int slot=name=="language"?0:name=="json"?1:name=="limit"?4:name=="lines"?5:-1;
            if(slot<0||f[Here+slot]==0)return code;
            if(f[Here+slot]<0)return "none";
            int state=Result(f,slot,f[Here+slot]);
            if(state==0)return code;
            if(name=="limit"&&state>0)return "none";
            return name+(state>0?"_ok":"_fail");
        }
        internal static int Result(int[] f,int index,int required){
            if(required<=0||required>Max[index])return 0;
            if(index==4)return f[5]>required?-1:f[6]>0&&f[6]<=required?1:0;
            int actual=f[index==5?7:index+1];
            if(actual==0)return 0;
            if(index==1&&required==3)return actual==1||actual==2?1:-1;
            return actual==required?1:-1;
        }
    }
}
