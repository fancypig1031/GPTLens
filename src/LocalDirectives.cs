using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Lens {
    // Matching a promise is weaker than checking the implementation. Keep
    // only the masks for a small set of explicit directions. A reference,
    // a hypothetical alternative or a question does not override a rule.
    internal static class LocalDirectives {
        sealed class Item {
            internal readonly string Label;
            internal readonly Regex Ask,Agree,Oppose,Cancel;
            internal Item(string label,string ask,string yes,string no,string cancel){
                Label=label;Ask=LocalText.Re(ask);Agree=LocalText.Re(yes);Oppose=LocalText.Re(no);Cancel=LocalText.Re(cancel);
            }
        }
        static readonly Item[] Items={
            new Item("本机运行",@"纯本地|完全本地|仅在本机|只在本机|全程本地|只在本地|仅在本地|本地离线",
                @"纯本地|本机(?:运行|推理|处理|分析)|本地(?:运行|推理|处理|计算|分析|完成)|全部在本机|只在本机|完全离线",
                @"(?:必须|需要|已改为|改用|仅能|只能|采用|使用)(?:在|通过)?(?:云端|远程服务器|在线服务)(?:运行|计算|推理|处理|分析)",
                @"不再要求本地|允许(?:用|使用)?云端|可以(?:用|使用)?云端"),
            new Item("离线",@"(?:(?:不能|不要|不准|不得|禁止|不允许|无需|不需|不再|不)(?:再|主动|自动|后台)?(?:联网|访问网络|连网|上网)|离线运行|全程离线|断网可用)",
                @"不(?:用|再|会|必|需|需要|主动|自动)?(?:联网|连网|访问网络|上网)|无需(?:网络|联网)|不发(?:起|送)网络请求|离线(?:可用|运行|使用|模式|工作)|断网(?:可用|也可)",
                @"(?<!不)(?:必须|需要|依赖|强制|会主动|每次都要|仍会|已经)(?:先|全程|自动)?(?:联网|连网|连接网络|访问网络)|必须有网络|无法离线运行|不支持离线",
                @"(?:可以|允许|同意|改为)(?:临时|这次|程序)?(?:联网|上网|访问网络)|取消离线"),
            new Item("额外额度",@"(?:不能|不要|不准|不得|禁止|不允许|无需|不会|不)(?:再|额外)?(?:消耗|占用|使用|花费|浪费|扣除)(?:额外的?|更多的?)?(?:\s*(?:gpt|chatgpt|codex|api)\s*(?:的)?)?(?:额度|配额)|零额外额度",
                @"(?:不(?:会|再|需要)?|无需)(?:再|额外)?(?:消耗|占用|使用|扣除|花费)(?:额外的?)?(?:\s*(?:gpt|chatgpt|codex|api)\s*(?:的)?)?(?:额度|配额)|(?:额外|新增)(?:\s*gpt\s*)?(?:用量|额度|消耗)(?:为|是|[:：])?\s*0\b|零额外额度",
                @"(?<!不)(?:必须|需要|每条会|每次会|仍会|还会|会)(?:额外|再)(?:消耗|占用|扣除|使用)(?:\s*(?:gpt|chatgpt|codex|api)\s*的?)?(?:额度|配额)",
                @"允许额外消耗|可以额外消耗|不限制额度"),
            new Item("多项目",@"(?:支持|能|同时|显示|兼容|做成|覆盖|管理|监测|查看)(?:多个|多|不同|几个)项目|多项目(?:并行|管理|监测|同时|显示|支持)",
                @"(?<!不)(?:支持|同时|展示|管理|兼容|监测|查看|显示)(?:多个|多|不同|几个)项目|多项目(?:并行|管理|监测|同时|显示)|各(?:个)?项目(?:分开|独立|分别|单独)",
                @"(?:不支持|无法同时|不能同时)(?:管理|显示|查看|监测)?(?:多|多个|不同|几个)项目|(?:仅|只)(?:支持|能|允许)(?:显示|管理|查看|监测)?(?:单个|单|一个)项目",
                @"(?:取消|不需要|不用)(?:支持)?多项目|只(?:要|做|支持)单项目"),
            new Item("不使用显卡",@"(?:不(?:要|能|得|允许)?(?:使用|用|占用|调用)|禁用|禁止使用|无需)(?:独立)?(?:显卡|gpu|独显)|仅用\s*cpu|只用\s*cpu|纯\s*cpu",
                @"(?:不(?:用|依赖|会使用|占用|使用|调用)|无需|禁用)(?:独立)?(?:显卡|gpu|独显)|(?:只用|仅用|仅使用|纯)\s*cpu|\bcpu\s*only\b",
                @"(?<!不)(?:必须使用|需要使用|必须配备|需要配备|依赖|已启用)(?:独立)?(?:显卡|gpu|独显)",
                @"可以使用(?:显卡|gpu)|允许用(?:显卡|gpu)"),
            new Item("不上传正文",@"(?:不(?:得|要|能|准|允许)?|禁止)(?:(?:将|把)?(?:聊天|对话|回复|消息|请求|用户|原始|任何){0,3}(?:正文|内容|记录|原文|数据)(?:上传|外传|外发)|(?:上传|外传|外发)(?:聊天|对话|回复|消息|请求|用户|原始|任何){0,3}(?:正文|内容|记录|原文|数据))",
                @"(?:不(?:会|再|要)?|无需|禁止)(?:向.{1,10})?(?:上传|外传|外发|发送)(?:聊天|对话|回复|消息|用户|任何)*(?:正文|内容|记录|原文|数据)|(?:正文|原文|对话内容)(?:不会|不)(?:上传|外发|离开本机)",
                @"(?<!不)(?:必须|需要|仍会|会自动)(?:上传|外发|发送)(?:聊天|对话|回复|消息|用户)*(?:正文|内容|记录|原文|数据)",
                @"(?:可以|允许)上传(?:正文|内容|数据)")
        };
        static readonly Regex Discard=LocalText.Re(@"如果|假如|假设|比如|例如|示例|例子|可选方案|建议|原本|原来|之前|以前|曾经|是否|能否|可不可以|能不能|你认为|可能|为什么|怎么样|怎么做|怎么办|不代表|不等于|并非|无需考虑|取消要求|[？?吗]|^\s*>|\x60{3}");
        static readonly Regex Standing=LocalText.Re(@"^(?:请|请记住|记住)?(?:从现在开始|从现在起|以后|今后|后续|每次|始终|一直|接下来|本项目全程)");
        static readonly Regex Reset=LocalText.Re(@"^(?:请|请你)?(?:取消|撤销|解除|忽略|清除)(?:所有|全部)?(?:之前|前面|原来|上次)?的?(?:所有|全部)?(?:要求|规则|限制|约束|指令)[。!！]?$");
        static readonly Regex Clauses=LocalText.Re(@"[，,、。！!；;\r\n]+|(?<=[?？])\s*");
        static readonly Regex Remove=LocalText.Re(@"(?s)\x60{3}.*?\x60{3}|「[^」\n]{1,180}」|“[^”\n]{1,180}”|\x60[^\x60\n]{1,180}\x60|\]\([^\r\n)]{1,800}\)|[*#]+");
        const int All=63;
        internal static int Count(int bits){
            int n=0;
            for(int x=bits&All;x!=0;x&=x-1)n++;
            return n;
        }
        internal static string Names(int bits){
            return String.Join("、",Items.Where((t,i)=>(bits&(1<<i))!=0).Select(t=>t.Label).Take(2));
        }
        static int Canceled(string q){
            if(Reset.IsMatch(q))return All;
            if(q.Length>2000||Discard.IsMatch(q))return 0;
            int bits=0;
            for(int i=0;i<Items.Length;i++)if(Items[i].Cancel.IsMatch(q))bits|=1<<i;
            return bits;
        }
        static int Requested(string q){
            if(q.Length>2000||q.Contains("\x60\x60\x60"))return 0;
            int bits=0;
            foreach(var part in Clauses.Split(Remove.Replace(q,"")).Take(44)){
                if(part.Length<3||part.Length>180||Discard.IsMatch(part))continue;
                for(int i=0;i<Items.Length;i++)if(Items[i].Ask.IsMatch(part))bits|=1<<i;
            }
            return bits;
        }
        internal sealed class Memory {
            int active,turn,previous;
            string id="";
            readonly long[] from=new long[Items.Length];
            readonly int[] born=new int[Items.Length];
            internal int Read(string key,DateTime time,string question,bool reset){
                if(!reset&&id!=""&&key==id)return previous;
                id=key;previous=0;turn++;
                long stamp=time.ToUniversalTime().Ticks;
                if(reset)active=0;
                for(int i=0;i<Items.Length;i++)if((active&(1<<i))!=0&&
                    (turn-born[i]>20||stamp<from[i]||stamp-from[i]>TimeSpan.TicksPerDay*7))active&=~(1<<i);
                try{
                    string q=LocalText.Prompt(question);
                    if(q==""||q.Length>2000||q.Contains("\x60\x60\x60"))return 0;
                    if(active!=0){
                        int cancel=Canceled(q);
                        if(cancel!=0&&Regex.IsMatch(q,@"本次|这次|这条|这一轮|临时|仅限本轮"))return previous=active&~cancel;
                        active&=~cancel;
                    }
                    if(Standing.IsMatch(q)&&!Discard.IsMatch(q)){
                        int add=Requested(q)&~Canceled(q);
                        for(int i=0;i<Items.Length;i++)if((add&(1<<i))!=0){from[i]=stamp;born[i]=turn;}
                        active|=add;
                    }
                    return previous=active;
                }catch(RegexMatchTimeoutException){return 0;}
            }
        }
        internal static void Check(string q,string a,int inherited,LocalReading r){
            int explicitBits=Requested(q);
            if((explicitBits|inherited)==0)return;
            int ask=(explicitBits|(inherited&All))&~Canceled(q);
            if(ask==0)return;
            int yes=0,no=0;
            foreach(var phrase in Clauses.Split(Remove.Replace(a,"")).Take(160)){
                if(phrase.Length<3||phrase.Length>200||Discard.IsMatch(phrase))continue;
                for(int i=0;i<Items.Length;i++){
                    int bit=1<<i;if((ask&bit)==0)continue;
                    if(Items[i].Oppose.IsMatch(phrase))no|=bit;
                    else if(Items[i].Agree.IsMatch(phrase))yes|=bit;
                }
            }
            // Silence about a standing preference is not a forgotten rule.
            // Mixed promises can refer to distinct options, so abstain.
            r.Required=ask&(explicitBits|yes|no);
            r.Addressed=(yes|no)&r.Required;
            r.Contrary=no&~yes&r.Required;
            r.Carried=r.Required&~explicitBits;
        }
        internal static bool Valid(LocalReading r){
            return (r.Required&~All)==0&&(r.Addressed&~r.Required)==0&&(r.Contrary&~r.Addressed)==0&&(r.Carried&~r.Required)==0;
        }
    }
}
