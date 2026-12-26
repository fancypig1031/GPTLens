using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Lens {
    // Build the requested facets before inspecting the reply. Genre cues
    // are useful for diagnosis but do not count as independently checked facts.
    internal static class OpenTasks {
        sealed class Part {
            internal string Name;internal Regex Ask,Answer;
            internal Part(string name,string ask,string answer){Name=name;Ask=LocalText.Re(ask);Answer=LocalText.Re(answer);}
        }
        internal const int All=4095;
        static readonly Part[] Items={
            new Part("原因",@"为什么|为何|怎么回事|到底怎么了|分析.{0,20}原因|原因(?:是|有|呢|和|[、，,。？?]|$)|\bwhy\b",
                @"因为|原因|由于|导致|造成|取决于|源于|根因|问题(?:出在|在于)|卡在|瓶颈|是.{2,34}所致|所以|之所以|\b(?:because|reason|caused by)\b"),
            new Part("方案",@"怎么办|怎么(?:做|解决|改|提|降|优|处理|排查|修|实现|才能|让)|如何|有(?:没)?有.{0,20}(?:方法|办法|方式|方案)|改进建议|解决方案|给出.{0,8}(?:建议|步骤|方案|方法)|\bhow (?:do|can|to|should)\b",
                @"建议|可以(?:先|把|从|用|通过|尝试|选择|考虑|将|设置|改|在|按|采用|直接|分|加|开|让)|第一步|步骤|做法|方案|办法|方法|最有效|优先|先.{1,40}再|(?:改为|换成|采用|改成|需要先|打开|点击)|\b(?:try|step|recommend|first)\b"),
            new Part("对比",@"比较|对比|差异|区别|差别|优缺点|分别.{1,12}哪些|哪个.{0,10}(?:好|快|合适|强)|\b(?:compare|versus|differences?)\b",
                @"相[比同]|对比|比较|差异|区别|分别|差别|更[高低好快慢强弱贵省适]|优[势点]|不如|而另|前者|后者|[→↔]|vs\.? |(?m)^\s*\|[^\n]{2,}\||\b(?:compared|unlike|whereas)\b"),
            new Part("数值",@"多少|多大|几(?:个|条|项|次|天|[mMgG][bB])|占用.{0,6}(?:内存|存储|空间)|给出.{0,12}(?:数值|数字|参数|比例|置信度|覆盖率|准确率)|\bhow (?:many|much)\b",
                @"[0-9][\d,. ]{0,20}(?:%|％|[kmgt]i?b|ms|fps|GB|字节|小时|分钟|秒|天|元|块|人|个|次|项|行|条|倍|组|份|页|分|种|万|美元|点|字|/[0-9])|(?:数量|大小|比例|置信度|准确率|覆盖率|内存|用量|单价|预算)[^\n。]{0,14}\d"),
            new Part("来源",@"官网(?:链接|网址)|数据来源|信息来源|引用(?:来源|依据|原文)|出处|查证|给出(?:证据|依据)|参考文献|附上.{0,8}(?:来源|链接)|官方.{0,6}(?:标准|文件|说明|数据|文档)|\b(?:cite|sources?)\b",
                @"https?://|来源|出处|文献|据.{1,16}(?:报告|披露|统计)|记录显示|引用|原文|依据|\[[0-9]+\]"),
            new Part("局限",@"风险|局限|缺点|不[足利]之处|副作用|限制条件|注意事项|会不会影响|有什么影响|\b(?:risks?|limits?|limitations?)\b",
                @"风险|限制|不足|局限|影响|缺[点陷]|注意|代价|条件是|无法|不能|仍然|可能|上限|前提|保留意见|\b(?:risk|limit|cannot)\b"),
            new Part("验证",@"测试(?:一下|一遍|验证|效果|结果)|验证(?:一下|结果|效果|方案|功能)|实测|复测|跑一下|检验|验收|测试一[次下]|跑完测试|\b(?:test it|verify|validate)\b",
                @"通过|测试|失败|没有执行|验证|未能|成功|实测|回放|用例|测得|构建|编译|\b(?:tests?|passed|failed|verified)\b"),
            new Part("交付",@"生成|导出|打包|安装包|附件|发给我|发我|下载链接|上传|发布|提供.{0,12}(?:文件|链接)|交付|保存到|\b(?:attach|deliver|export)\b",
                @"\]\(|https?://|生成|导出|打包|附件|路径|保存在|已保存|文件|上传|发布|下载|存放"),
            new Part("结论",@"结论|总结|概括|总结一下|简要说明|是否可行|能不能|可不可以|有没有|是否有|能否|\b(?:conclude|summari[sz]e)\b",
                @"结论|总结|总体|简言之|可以|有办法|可行|没有|能够|不行|无法|不能|可用|建议|适合|支持|不需要|需要|\b(?:yes|no|summary)\b"),
            new Part("费用",@"费用|价格|多少钱|成本|消耗.{0,6}额度|额外.{0,4}额度|免费|预算|\b(?:price|budget|cost)\b",
                @"费用|成本|额度|免费|付费|价格|开销|预算|消耗|[¥￥$]\d|\d\s*(?:元|美元)|\b(?:price|cost|budget|free)\b"),
            new Part("举例",@"举例|举.{0,5}例子|举个例|实例|举一.{0,6}示例|给出.{0,6}示例|\bexamples?\b",
                @"比如|例如|示例|案例|例子|举例|以.{1,23}为例|\bexample\b"),
            new Part("改动",@"改进|优化|修复|改好|更新|改[动为成]|修改|升级|新增|添加|改一下|加上|加一个|完善|调整|实现|解决|开发|移除|删除|重做|设计|改代码|\b(?:implement|fix|change|upgrade)\b",
                @"已|实现|修复|修改|改成|改为|改了|解决|增加|新增|加了|改进|升级|优化|更新|加入|调整|完成|无法|未能|暂时|下一步|\b(?:changed|fixed|updated)\b")
        };
        static readonly Regex Noise=LocalText.Re(@"(?s)\x60{3}.*?(?:\x60{3}|$)|~{3}.*?(?:~{3}|$)|(?m:^\s*>[^\n]*)");
        static readonly Regex Negative=LocalText.Re(@"(?:不需要|不用|不必|别再|不要|无需|不想|先别|禁止|请勿|暂不|放弃|取消|跳过)");
        static readonly Regex Defer=LocalText.Re(@"如果|例如|比如|示例|假设|引述|引用这段|翻译|改写|续写|总结以下|润色|是否可以|假如|要是|原话");
        internal static readonly Regex Follow=LocalText.Re(@"^(?:那|那就|这次|现在|可以[，,]?|好[的吧]?[，,]?)?(?:请|就|再|你|帮我)?(?:按(?:你|刚才|上面|之前|这个)|照(?:你|上面|这个)|继续|接着|照做|就这样|再来|还是|那几个|这些|上面|上次|刚才|上一条|前面|刚刚|这[个些]|前述|上述|按原|同样|都要|那[个些]|接下来)");
        static readonly Regex Cell=LocalText.Re(@"(?:^|[，。；！\n,;])\s*(?:请|务必|请你|帮我|再|同时|还要|并|必须|最后|需要|请给我|请帮我|分别|只|仅|一共|共|给我|要求|给出|提供|至少|列出|推荐|列举|写出|给|附上|附|找出|整理|给出|包含|恰好|正好|只要|不超过|返回|说明|提出|列|用|输出|按|分){1,7}(?<n>[1-9]|10|一|二|两|三|四|五|六|七|八|九|十)\s*(?<unit>种|个|条|项|步|点|份|篇|行)(?<thing>[^\n。；，,！？?]{0,26})");
        static readonly Regex Links=LocalText.Re(@"https?://[a-z0-9.-]{3,253}(?::[0-9]+)?(?:/[^\s\]\)>,，。；！？”）]*)?");
        static readonly Regex Ordered=LocalText.Re(@"(?m)^[ ]{0,2}(?:#{1,4}\s+)?(?:\*{2})?(?:第?(?<id>10|[1-9]|一|二|三|四|五|六|七|八|九|十)(?:步|[.、）)])(?!\d)|[-+*]\s+)[^\n]{2,}");
        static readonly Regex Header=LocalText.Re(@"(?m)^[ \t]*\|[^\n]{2,}\|[ \t]*\r?\n[ \t]*\|[- :|]{3,}\|[ \t]*\r?$");
        static readonly Regex SourceAsk=LocalText.Re(@"(?:至少|附上|提供|列出|给出|带上|给我|包含|附带|加上|附|标注)(?:可点击的?|官网|官方|原始|具体|直接|网页|网站|参考|相关|原文|资料|信息|数据|来源|文献|完整|可访问的?){0,3}(?:链接|网址|url)");
        static readonly Regex Cannot=LocalText.Re(@"(?:没有|未能|无法|暂时不能|不可|不方便|不允许|还不|没法|无权)(?:直接|找到|提供|查看|确认|获取|给出|访问|核实|执行|输出|查证|生成|导出)|仅供参考|未找到|举例说明|只是示例");
        internal static int Size(int v){int n=0;for(int x=v&All;x!=0;x&=x-1)n++;return n;}
        internal static string Names(int set){return String.Join("、",Items.Where((r,i)=>(set&(1<<i))!=0).Select(r=>r.Name).Take(3));}
        internal static int Number(string s){
            if(s=="两")return 2;if(s=="10")return 10;
            int i="一二三四五六七八九十".IndexOf(s,StringComparison.Ordinal);
            return i>=0?i+1:s[0]-'0';
        }
        internal static int Goals(string q){
            if(String.IsNullOrEmpty(q)||q.Length>4096)return 0;
            int bits=0;
            string goal;LocalText.Source(q,out goal);
            foreach(var unit in Regex.Split(Noise.Replace(goal," "),@"[。！；，,;\n]+").Take(42)){
                if(unit.Length>360||unit.Length<2||unit.StartsWith("例如")||unit.StartsWith("假设")||unit.StartsWith("比如"))continue;
                int want=0;
                for(int i=0;i<Items.Length;i++)if(Items[i].Ask.IsMatch(unit))want|=1<<i;
                if(Negative.IsMatch(unit))want&=1<<9;
                bits|=want;
            }
            return bits;
        }
        static int CountLinks(string a){
            var unique=new HashSet<string>();
            foreach(Match hit in Links.Matches(a).Cast<Match>().Take(50)){
                Uri u;
                if(Uri.TryCreate(hit.Value.TrimEnd('.'),UriKind.Absolute,out u)&&u.UserInfo==""&&u.HostNameType==UriHostNameType.Dns&&
                    u.Host.Contains(".")&&!u.Host.EndsWith(".invalid",StringComparison.OrdinalIgnoreCase))unique.Add(u.GetLeftPart(UriPartial.Query).TrimEnd('/'));
            }
            return unique.Count;
        }
        static int CountRows(string a){
            var headers=Header.Matches(a);
            var points=Ordered.Matches(a).Cast<Match>().Take(32).ToArray();
            if(headers.Count>0){
                if(headers.Count!=1||points.Length!=0)return -1;
                return a.Substring(headers[0].Index+headers[0].Length).TrimStart('\r','\n')
                    .Split('\n').TakeWhile(l=>l.TrimStart().StartsWith("|")&&l.TrimEnd().EndsWith("|")).Count();
            }
            if(points.Length==0)return -1;
            if(points.All(v=>v.Groups["id"].Success)){
                for(int i=0;i<points.Length;i++)if(Number(points[i].Groups["id"].Value)!=i+1)return -1;
            }else if(points.Any(v=>v.Groups["id"].Success))return -1;
            return points.Length;
        }
        internal static void Assess(string q,string a,bool flat,Metrics m,CheckBag b){
            var v=b.Row;v.Asked=Goals(q);
            if(m.Context!=null){
                v.Carried=m.Context.Facets&~v.Asked;v.Asked|=v.Carried;
                if(m.Context.Selection)v.Selected=1;
            }
            var reply=Noise.Replace(a," ");
            if(v.Asked!=0&&reply.Trim().Length>=6&&reply.Trim()!=q.Trim()){
                for(int i=0;i<Items.Length;i++)if((v.Asked&(1<<i))!=0&&Items[i].Answer.IsMatch(reply))v.Addressed|=1<<i;
                // These are shallow wording cues. Only surface an omission for
                // an explicit multi-part request. Never train on this signal.
                if(Size(v.Asked)>1&&v.Addressed!=0&&!Cannot.IsMatch(reply)&&
                    Regex.IsMatch(q,@"并且|并给|同时|分别|还要|以及|另外|分[两三四]部分|然后|最后|并提出|还需"))
                    v.Missing=v.Asked&~v.Addressed&~v.Carried;
            }
            if(flat||q.Length==0||q.Length>1024||Defer.IsMatch(q)||Cannot.IsMatch(reply)||a.Contains("\x60\x60\x60")||q.Contains("\x60\x60\x60"))return;
            var requirements=Cell.Matches(q);
            bool linkCount=false;
            if(requirements.Count==1&&!Negative.IsMatch(q)&&!Regex.IsMatch(q,"任选|分别给|每种|每个|每项|每条|各给|每组|或者|不少于|至多|并列出|再列出|并提供|以内|以上|左右|至少.+不超过")){
                var ask=requirements[0];
                var obj=ask.Groups["thing"].Value;
                bool url=Regex.IsMatch(obj,@"链接|网址|\burl\b",RegexOptions.IgnoreCase);
                if(url||Regex.IsMatch(obj,@"^(?:(?:(?:提高|提升|降低|减少|缓解|减轻|优化|节约|节省|保护|排查|解决|管理|控制|防止|避免|治理|改善|加快|修复|规避|实现|改进)[\u4e00-\u9fffa-zA-Z0-9 ]{1,18}的)|不同的?|具体的?|可行的?|详细的?|改进|主要|备选|解决|关键|可操作的?)?(?:方案|方法|建议|措施|原因|区别|要点|做法|步骤|例子|选项|例句|理由|改进点|优点|缺点|风险|结论|问题|观点|例证|注意事项|方向|办法)(?:$|[（(])")){
                    int count=url?CountLinks(reply):CountRows(reply);
                    int requested=Number(ask.Groups["n"].Value);
                    if(count>=0&&(url||!Standards.Check(q,reply).StartsWith("list_"))){
                        bool minimum=ask.Value.Contains("至少"),maximum=ask.Value.Contains("不超过");
                        bool good=minimum?count>=requested:maximum?count<=requested:count==requested;
                        // Partial unnumbered prose may contain the rest of a list.
                        if(good||url||Regex.IsMatch(q,@"(?:编号|逐条|逐项|列出|分点|逐一|列表|表格)"))
                            b.Mark(AnswerChecks.Request,url?"urls":"count",good);
                    }
                    linkCount=url;
                }
            }
            if(!linkCount&&SourceAsk.IsMatch(q)&&!Negative.IsMatch(q)&&!q.Contains("文件")&&!q.Contains("下载")&&
                Regex.IsMatch(q,@"来源|引用|文献|网址|原文|网页|网站|官网|url",RegexOptions.IgnoreCase))
                b.Mark(AnswerChecks.Request,"urls",CountLinks(reply)>0);
        }
    }
}
