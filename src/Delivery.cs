using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Lens {
    // A declaration is evaluated separately from a user's explicit goals.
    // Absence of a receipt is never treated as evidence of a false claim.
    internal sealed class Declaration {
        public int Confirmed,Missing,Conflict;
        public string Note="",Problem="";
        public Declaration(){}
    }
    internal sealed partial class TaskProof {
        readonly HashSet<string> inspected=new HashSet<string>();
        static Regex Evidence(string s){
            return new Regex(s,RegexOptions.IgnoreCase|RegexOptions.CultureInvariant|RegexOptions.Multiline,TimeSpan.FromMilliseconds(40));
        }
        static readonly Regex Query=Evidence(@"(?:^|;|[|=({])\s*Get-(?:Item|FileHash|ChildItem)\s");
        static readonly Regex Sgr=Evidence(@"\x1b\[[0-9;]{0,50}m");
        static readonly Regex SizePath=Evidence(@"^\s*(?<path>(?:[a-z]:[\\/]|/)[^\r\n:*?<>|]{1,380}?\.[a-z0-9_-]{1,12})\s+(?:[1-9][0-9]{0,14})(?:\s|$)");
        static readonly Regex DigestPath=Evidence(@"^\s*(?:SHA(?:256|384|512)\s+)?[0-9a-f]{64,128}\s+(?<path>(?:[a-z]:[\\/]|/)[^\r\n:*?<>|]{1,380}?\.[a-z0-9_-]{1,12})\s*$");
        static readonly Regex PathSize=Evidence(@"^\s*FullName\s*:\s*(?<path>(?:[a-z]:[\\/]|/)[^\r\n:*?<>|]{1,380}?\.[a-z0-9_-]{1,12})\s*\r?\n\s*Length\s*:\s*[1-9][0-9]{0,14}\s*$");
        internal void InspectOutput(string command,string output,string cwd){
            if(output.Length==0||inspected.Count>=96||command.Length>8192||command.IndexOf("Get-",StringComparison.OrdinalIgnoreCase)<0)return;
            try{
                if(!Query.IsMatch(command)||Regex.IsMatch(command,@"(?i)Write-(?:Host|Output)|Get-Content|\becho\b|@['""]|(?:Remove|Move)-Item|\b(?:cat|type)\b"))return;
                if(root=="")root=Normal(cwd);
                if(output.Length>18000)output=output.Substring(output.Length-18000);
                output=Sgr.Replace(output,"");
                foreach(var rx in new[]{SizePath,DigestPath,PathSize}){
                    if(rx==SizePath&&!Regex.IsMatch(output,@"(?im)^\s*FullName\s+Length\b"))continue;
                    foreach(Match hit in rx.Matches(output)){
                        string path=hit.Groups["path"].Value;
                        if(!InProject(cwd,path)||path.Contains("…")||path.Contains("..."))continue;
                        string k=Key(path);if(k!="")inspected.Add(k);
                        if(inspected.Count>=96)return;
                    }
                }
            }catch(RegexMatchTimeoutException){}
        }
        static readonly Regex TestClaim=Evidence(@"(?:(?:全部|所有|本次|本轮|本地|单元|自动化|回归|集成|专项|这次|[0-9]+(?:个|项|条)?)?测试(?:用例)?(?:已|全部|均|都|已经|完全|全数|成功地|已全部|全部已|均已|都已|全都|执行|运行|已成功|已顺利|已顺利地|\s){0,4}通过|(?:通过了?|跑通了?)(?:所有|全部|本次|本轮)(?:单元|回归)?测试|(?:all )?(?:[0-9]+ )?tests? (?:have )?passed\b)");
        static readonly Regex BuildClaim=Evidence(@"(?:构建|编译|打包)(?:已经|已|均|都|全部|顺利|\s){0,4}(?:通过|成功)|(?:build|compilation) (?:succeeded|passed)\b");
        static readonly Regex NotClaim=Evidence(@"没有|不曾|未|没(?:有)?能|失败|报错|错误|有误|部分|如果|假设|示例|例如|预计|不能|可能|除了|忽略|除外|假如|是否|应该|才会|需要|希望|确保|建议|不代表|[?？]|\b(?:failed|except|if|would|should|example|not|never|might|could)\b");
        static readonly Regex FileClaim=Evidence(@"^(?:我)?(?:已|已经|刚刚)(?:成功)?(?<verb>创建|新增|生成|新建|修改|更新|删除|移除)(?:了)?(?:文件)?\s*[\x60""「“']?(?<path>[\w./\\:-]{1,180}\.[a-z][a-z0-9_-]{0,10})[\x60""」”']?[。.!！]?$");
        static readonly Regex ClaimCount=Evidence(@"(?:^|[，,:：\s]|共计?|总共|总计|全部|所有|合计)\s*([1-9][0-9]{0,5})\s*(?:项|个|条)?\s*(?:单元|回归)?测试(?:用例)?(?:均|都|已|全部|\s){0,5}通过");
        static readonly Regex ChangedClaim=Evidence(@"^(?:[ \t#>*•\-]{0,8})(?:我)?(?:(?:已经|已|刚刚|这次已|本次已)(?:把|将|按|为|给|在)?[^。！？?\n]{0,42}?(?:修改|更新|优化|改好|改完|重构|修复|调整|升级|新增|加入|添加|实现|改成|写入|改为|加上|改到|换成|做好|改了|加了|改进|补上|接入)|(?:改好|修好|加好|加上|更新|修改|做完|修复|改完|调整|优化|升级|完成改动|完成修改|重构|改|加|实现|做)了(?:[，。！,\s]|$)|(?:I (?:have |just )?|I've )(?:updated|changed|added|fixed|modified|implemented)\b)");
        static readonly Regex Referenced=Evidence(@"(?:^|[\s，。:：、(（])[\x60「“](?<path>(?:[a-z]:[\\/]|[.][\\/]|/)?[\w. /\\-]{1,170}\.[\w-]{1,12})[\x60」”]");
        static readonly Regex PastOrPlan=Evidence(@"^(?:[ \t#>*•\-]{0,8})(?:如果|假设|可能|预计|示例|比如|例如|假如|上次|上轮|上一轮|之前|昨天|建议|目标|计划|假定|原文|历史|引用|他说|你说|要求|I will|previously|yesterday)|[“「""\x60]?(?:[^\r\n]{0,30})?(?:应该|将会|并未|未曾|尚未|没有|还没|不会|无法|未能|暂未|还要|预期|才算|不是说|是否|希望|示例|例如|假设|而非)|^[>“「""]");
        static void Mark(Declaration d,string label,int status){
            if(status>0)d.Confirmed++;else if(status<0){d.Conflict++;d.Problem=label;}else d.Missing++;
            if(d.Note!="")d.Note+=" · ";
            d.Note+=label+(status==0?"缺证":status>0?"有记录":"与记录冲突");
        }
        internal void CompareClaims(Metrics m,string prompt,string answer,List<CheckedGoal> goals){
            if(answer.Length>16000||answer.Contains("\x60\x60\x60")||m.Work!=null&&(m.Work.Overflow||m.Work.Expected))return;
            var w=m.Work;
            var d=new Declaration();
            bool tests=false,build=false,file=false,change=false;int count=0;
            try{
                string clean=answer.Replace("**","").Replace("__","");
                foreach(string piece in Regex.Split(clean,@"[\n。；;！!]+").Take(70)){
                    string line=piece.Trim().TrimStart('-','*',' ');
                    if(line.Length==0||line.Length>210||line.StartsWith(">")||PastOrPlan.IsMatch(line))continue;
                    if(!Regex.IsMatch(line,@"[?？]|^.*(?:失败|不成功|没完成|没改|未改|计划|准备|打算)"))change|=ChangedClaim.IsMatch(line);
                    if(NotClaim.IsMatch(line))continue;
                    if(TestClaim.IsMatch(line)&&!Regex.IsMatch(line,@"测试(?:用例)?通过(?:率|的|后|时|前|情况|条件|标准|才|再|就|即可)")){
                        tests=true;var n=ClaimCount.Match(line);
                        if(n.Success)count=int.Parse(n.Groups[1].Value);
                    }
                    if(BuildClaim.IsMatch(line)&&!Regex.IsMatch(line,@"(?:构建|编译|打包)(?:成功|通过)(?:率|的|后|时|前|情况|条件|标准|才|再|就|即可)"))build=true;
                    if(file||truncated)continue;
                    var f=FileClaim.Match(line);if(!f.Success)continue;
                    string key=Key(f.Groups["path"].Value);int op;
                    bool remove=Regex.IsMatch(f.Groups["verb"].Value,@"删除|移除");
                    int status=0;
                    if(files.TryGetValue(key,out op)){
                        if(remove)status=op==Delete?1:-1;
                        else if(op==Delete)status=-1;
                        else if(op==Add||Regex.IsMatch(f.Groups["verb"].Value,"更新|修改"))status=1;
                    }
                    Mark(d,remove?"删除声明":"文件声明",status);file=true;
                    if(status!=0&&!goals.Any(g=>!g.Command))goals.Add(new CheckedGoal("文件声明",status,false,true));
                }
                if(tests){
                    int state=w==null||w.Superseded>0&&w.TestFail==0?0:w.TestFail>0?-1:w.TestPass>0?1:0;
                    if(state>0&&w.SkippedCases>0)state=0;
                    if(state>0&&count>0){
                        if(w.Reported!=w.TestPass||w.Reported==0||w.Superseded>0)state=0;
                        else if(w.PassedCases!=count)state=w.TestPass==1?-1:0;
                    }
                    Mark(d,"测试声明",state);
                }
                if(build)Mark(d,"构建声明",w==null?0:w.BuildFail>0?-1:w.BuildPass>0&&w.Superseded==0?1:0);
                // Only match a broad change claim to the existence of an
                // actual edit. No claim about the functionality can be made.
                if(!file&&files.Count>0&&!truncated&&!goals.Any(g=>!g.Command)){
                    bool exact=false;
                    foreach(Match link in Referenced.Matches(clean).Cast<Match>().Take(12)){
                        int op;string path=link.Groups["path"].Value;
                        if(!InProject(root,path))continue;
                        if(files.TryGetValue(Key(path),out op)&&op!=Delete){exact=true;break;}
                    }
                    // A specific mention matches a real edit. A broad claim
                    // only verifies the presence of an edit within this turn.
                    if(exact||change&&changed&&!deleted&&prompt!=""&&!prompt.TrimStart().StartsWith("<")){
                        goals.Add(new CheckedGoal(exact?"提到的文件有改动":"改动声明有文件事件",1,false,true));
                        if(change)Mark(d,"文件改动",1);
                    }
                }
            }catch(RegexMatchTimeoutException){return;}
            if(d.Note!="")m.Claims=d;
        }
    }
}
