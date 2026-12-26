using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Lens {
    internal sealed class CheckedGoal {
        public readonly string Name;
        public readonly int Result;
        public readonly bool Command,Observed,NewLink;
        public CheckedGoal(string name,int result,bool command=false,bool observed=false,bool newLink=false){
            Name=name;Result=result;Command=command;Observed=observed;NewLink=newLink;
        }
    }

    // A local receipt made strictly from completed events in one Codex turn.
    // Resolving a requested file never opens, enumerates or executes that path.
    internal sealed partial class TaskProof {
        const int Add=1,Update=2,Delete=3;
        readonly Dictionary<string,int> files=new Dictionary<string,int>();
        readonly Dictionary<string,int> checks=new Dictionary<string,int>();
        bool changed,deleted,truncated;
        string root="";
        internal int Mutated {get{return files.Count;}}
        static readonly Regex FileName=new Regex(@"(?:[\x60""'「“]([^\x60""'」”\r\n]{1,170}\.[\w-]{1,12})[\x60""'」”]|(?<![\w.\\/:])((?:[a-zA-Z]:[\\/])?[\w./\\-]{1,160}\.[a-zA-Z0-9_-]{1,12})(?![a-zA-Z0-9_-]))",RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(40));
        static readonly Regex Action=new Regex(@"^(?:(?:请|先|帮忙|帮我|再|然后|并且|并|同时|需要|记得|最后|务必|必须|and |please )\s*)*(?<verb>不要改动|不要修改|不得修改|禁止修改|不要删除|创建|新建|新增|生成|修改|编辑|改动|更新|删除|移除|create |add |update |edit |modify |delete |remove )\s*(?:文件\s*)?(.+)$",RegexOptions.IgnoreCase,TimeSpan.FromMilliseconds(35));
        static readonly Regex Negative=new Regex(@"不要|不必|不需要|不用|禁止|避免|无需|跳过|暂不|别|未运行|为什么|如何|怎么|是否|例如|比如|如果|假如|解释|告诉我|(?:don't|do not|skip|without|why|how to|whether)\b",RegexOptions.IgnoreCase);
        static readonly Regex Run=new Regex(@"^(?:(?:完成后|改完后|修改后|改完|做完后|请|先|帮忙|帮我|再|然后|并且|并|同时|需要|记得|最后|务必|必须|and |please )\s*)*(?:执行|运行|跑一下|跑一遍|跑完|跑|进行|验证|完成|确保|run |execute )\s*(?<what>.+)$",RegexOptions.IgnoreCase,TimeSpan.FromMilliseconds(35));
        internal static bool InProject(string root,string cwd){
            if(String.IsNullOrWhiteSpace(root)||String.IsNullOrWhiteSpace(cwd))return true;
            string a=Normal(root),b=Normal(cwd);
            if(a==""||b=="")return false;
            if(!b.StartsWith("/")&&(b.Length<2||b[1]!=':'))return true; // relative working directory
            if(a.Length>1&&a[1]==':'){a=a.ToUpperInvariant();b=b.ToUpperInvariant();}
            return b==a||b.StartsWith(a+"/",StringComparison.Ordinal);
        }
        internal static string Normal(string path){
            string s=(path??"").Trim().Replace('\\','/').TrimEnd('/');
            if(s.StartsWith("file:///",StringComparison.OrdinalIgnoreCase)){
                if(s.Length>3072)return "";
                try{s=Uri.UnescapeDataString(s.Substring(7)).Replace('\\','/').TrimEnd('/');}catch(UriFormatException){return "";}
                if(s.Length>2&&s[0]=='/'&&s[2]==':')s=s.Substring(1);
            }
            if(s.StartsWith("//?/",StringComparison.Ordinal)&&s.Length>5&&s[5]==':')s=s.Substring(4);
            while(s.StartsWith("./",StringComparison.Ordinal))s=s.Substring(2);
            if(s.Length==0||s.Length>1024||s.IndexOf((char)0)>=0||s.Contains("://")||s.StartsWith("//")||s.Contains("/../")||s.StartsWith("../")||s.EndsWith("/..")||s=="..")return "";
            return s;
        }
        string Key(string path){
            var s=Normal(path);
            if(s=="")return "";
            if(root!=""&&!s.StartsWith("/")&&!(s.Length>1&&s[1]==':'))s=root+"/"+s;
            if(s.Length>1&&s[1]==':')s=s.ToUpperInvariant();
            return Data.Hash("file|"+s);
        }
        void Put(string path,int op){
            string k=Key(path);
            if(k==""||root!=""&&!InProject(root,path))return;
            inspected.Remove(k);
            if(op==Delete)deleted=true;
            changed=true;
            if(files.Count>=128&&!files.ContainsKey(k)){truncated=true;return;}
            int old;
            if(op==Update&&files.TryGetValue(k,out old)&&old==Add)return;
            files[k]=op;
        }
        void Change(string path,Dictionary<string,object> data){
            string op=data.Str("type").ToLowerInvariant(),moved=data.Str("move_path");
            if(op=="delete"||op=="remove")Put(path,Delete);
            else if(op=="add"||op=="create")Put(path,Add);
            else if(op=="update"||op=="modify"){
                if(moved!=""){Put(path,Delete);Put(moved,Add);}
                else Put(path,Update);
            }
        }
        internal void Edit(Dictionary<string,object> item,string cwd){
            commits.Clear();listing.Clear();versions.Clear();linkedTable.Clear();parsedPdfs.Clear();pageCounts.Clear();DropReads();
            if(root=="")root=Normal(cwd);
            var obj=item.Obj("changes");
            if(obj!=null&&obj.Count>128)truncated=true;
            if(obj!=null)foreach(var kv in obj.Take(128))Change(kv.Key,kv.Value as Dictionary<string,object>);
            var list=item.Get("changes") as object[];
            if(list!=null&&list.Length>128)truncated=true;
            if(list!=null)foreach(var entry in list.OfType<Dictionary<string,object>>().Take(128))
                Change(entry.Str("path"),entry.Obj("kind")??entry);
        }
        internal TaskProof Snapshot(){
            var next=new TaskProof{root=root,changed=changed,deleted=deleted,truncated=truncated};
            foreach(var kv in files)next.files[kv.Key]=kv.Value;
            next.inspected.UnionWith(inspected);
            next.commits.UnionWith(commits);
            next.listing.UnionWith(listing);
            next.linkedTable.UnionWith(linkedTable);
            next.parsedPdfs.UnionWith(parsedPdfs);
            foreach(var kv in pageCounts)next.pageCounts[kv.Key]=kv.Value;
            next.versions.UnionWith(versions);
            CopyReads(next);
            return next;
        }
        internal void Observe(string type,bool fresh,bool pass){
            int prior;
            checks.TryGetValue(type,out prior);
            if(!fresh){if(!checks.ContainsKey(type)||prior>0)checks[type]=0;return;}
            // Distinct suites must all be green to accept a category.
            if(!pass)checks[type]=-1;
            else if(!checks.ContainsKey(type))checks[type]=1;
        }
        static readonly Regex ReplyFile=Evidence(@"\]\((?:(?<angle><)(?<path>(?:file:///|[a-z]:[/\\]|/)[^\r\n<>?#]{1,512}\.[a-z0-9_-]{1,12})(?:#L?\d+|:\d+)?>|(?<path>(?:file:///|[a-z]:[/\\]|/)[^\r\n()<>?#]{1,512}\.[a-z0-9_-]{1,12})(?:#L?\d+|:\d+)?)\)");
        static string LinkPath(Match hit){
            string raw=hit.Groups["path"].Value;
            if(!raw.StartsWith("file:///",StringComparison.OrdinalIgnoreCase))raw=Uri.UnescapeDataString(raw);
            if(raw.Length>2&&raw[0]=='/'&&raw[2]==':')raw=raw.Substring(1);
            return Normal(raw);
        }
        internal static int ViewedPaths(HashSet<string> viewed,string text){
            var found=new HashSet<string>();
            foreach(Match match in ReplyFile.Matches(text).Cast<Match>().Take(48)){
                string path=LinkPath(match);
                if(path.Length<6||path.Contains("…")||path.Contains("..."))continue;
                string hash=Data.Hash(path.ToUpperInvariant());
                if(viewed.Contains(hash))found.Add(hash);
            }
            return Math.Min(8,found.Count);
        }
        internal static CheckedGoal[] Inspect(Metrics m,string prompt,string answer){
            var proof=m.Proof??new TaskProof();
            CheckedGoal[] goals=null;
            if(prompt.Length<=4096&&prompt!=""&&!prompt.Contains("\x60\x60\x60")&&!prompt.TrimStart().StartsWith("<")){
                try{goals=proof.Goals(prompt,m);}catch(RegexMatchTimeoutException){}
            }
            // If no suite was named, show what actually ran, strictly as
            // execution receipts. They cannot satisfy an unobserved goal.
            var results=goals==null?new List<CheckedGoal>():goals.ToList();
            if(!results.Any(g=>g.Command)&&m.CheckExit>=0&&m.Work!=null&&!m.Work.Expected&&!m.Work.Overflow){
                if(m.Work.Comparable){
                    foreach(var type in new[]{"测试","构建","静态检查"}){
                        int value;
                        if(!proof.checks.TryGetValue(type,out value))continue;
                        if(value!=0)results.Add(new CheckedGoal(type,value,true,true));
                        else if(type=="测试"&&m.Work.TestPass>0||type=="构建"&&m.Work.BuildPass>0)
                            results.Add(new CheckedGoal("已复验的"+type+"组",1,true,true));
                    }
                }else if(m.CheckTool==""&&m.Work.Excluded==0)
                    results.Add(new CheckedGoal(m.CheckType+"退出",m.CheckExit==0?1:-1,true,true));
            }
            if(!proof.truncated&&(proof.files.Count>0||proof.inspected.Count>0)&&!results.Any(v=>!v.Command)&&answer.Length<=16000&&answer.Contains("](")){
                try{
                    var hits=new HashSet<string>();
                    foreach(Match hit in ReplyFile.Matches(answer)){
                        if(hits.Count>=6)break;
                        string path=LinkPath(hit);
                        bool wrapped=hit.Groups["angle"].Success;
                        string key=proof.Key(path);
                        int change;
                        if(key==""||!hits.Add(key))continue;
                        if(proof.files.TryGetValue(key,out change)&&change!=Delete)
                            results.Add(new CheckedGoal("链接对应改动",1,false,true,wrapped));
                        else if(proof.inspected.Contains(key))
                            results.Add(new CheckedGoal("交付路径有文件记录",1,false,true,wrapped));
                    }
                }catch(RegexMatchTimeoutException){}catch(UriFormatException){}
            }
            proof.MatchReferences(m,prompt,answer);
            proof.CompareClaims(m,prompt,answer,results);
            return results.Count==0?null:results.Take(20).ToArray();
        }

        void AddCheck(List<CheckedGoal> result,HashSet<string> seen,Metrics m,string name,string key){
            if(result.Count>=16||!seen.Add("check/"+key))return;
            int status;checks.TryGetValue(key,out status);
            if(m.Work!=null&&(m.Work.Expected||m.Work.Overflow||m.Work.Excluded>0&&status>0&&m.Work.Sets==0))status=0;
            result.Add(new CheckedGoal(name,status,true));
        }
        CheckedGoal[] Goals(string q,Metrics m){
            var result=new List<CheckedGoal>();
            var seen=new HashSet<string>();
            string text=Regex.Replace(q,@"(?:^|\n)\s*(?:[-*•] |[0-9]{1,2}[.、)]\s*)","\n");
            foreach(var part in Regex.Split(text,@"[，,。；;！!\r\n]+|(?=并(?:再|且)?(?:运行|执行|跑|修改|创建|构建|编译|删除))|\s+and\s+(?=run |create |update |delete )",RegexOptions.IgnoreCase).Take(48)){
                if(result.Count>=16)break;
                string s=part.Trim();
                if(s==""||s.Length>420||s.Contains("?")||s.Contains("？")||s.StartsWith(">"))continue;
                var file=Action.Match(s);
                if(file.Success){
                    string verb=file.Groups["verb"].Value.Trim().ToLowerInvariant();
                    string tail=s.Substring(file.Groups["verb"].Index+file.Groups["verb"].Length);
                    bool forbid=verb.StartsWith("不")||verb.StartsWith("禁");
                    tail=tail.Trim();
                    if(forbid&&Regex.IsMatch(tail,@"^(?:任何|任意|所有)?(?:项目)?(?:文件|代码|源码)$")&&seen.Add("readonly")){
                        bool violation=verb.Contains("删除")?deleted:changed;
                        result.Add(new CheckedGoal(verb.Contains("删除")?"禁止删除":"只读要求",violation?-1:0));
                    }
                    if(!Regex.IsMatch(tail,@"参考|例如|比如|样例|作为模板|当作模板|://|是否|如果|除外|类似|读取")){
                        foreach(Match hit in FileName.Matches(tail)){
                            if(result.Count>=16)break;
                            string path=hit.Groups[1].Success?hit.Groups[1].Value:hit.Groups[2].Value;
                            if(!Regex.IsMatch(path,@"\.[a-zA-Z][a-zA-Z0-9_-]{0,11}$"))continue;
                            string key=Key(path);
                            if(key==""||!seen.Add(key))continue;
                            int actual;files.TryGetValue(key,out actual);
                            bool remove=Regex.IsMatch(verb,@"删除|移除|delete|remove");
                            bool create=Regex.IsMatch(verb,@"创建|新建|新增|create|add");
                            string label=forbid?"禁止改动":remove?"删除文件":create?"新增文件":"更新文件";
                            int value=0;
                            if(forbid){if(remove?actual==Delete:actual!=0)value=-1;}
                            else if(actual!=0&&!truncated&&(m.Work==null||!m.Work.Overflow)){
                                if(remove)value=actual==Delete?1:-1;
                                else if(actual==Delete)value=-1;
                                else if(!create||actual==Add)value=1;
                            }
                            if(forbid)label=remove?"禁止删除":"文件保护";
                            result.Add(new CheckedGoal(label,value));
                        }
                    }
                }
                if(Negative.IsMatch(s)||WorkChecks.Intentional(s))continue;
                var run=Run.Match(s);
                if(!run.Success&&!Regex.IsMatch(s,@"^(?:请|并|再|最后)?(?:测试|构建|编译|静态检查|类型检查|跑测试)(?:一下|项目|代码)?$"))continue;
                string what=(run.Success?run.Groups["what"].Value:s).Trim();
                if(Regex.IsMatch(what,@"(?:写|添加|开发|设计|新增|编写|生成).{0,10}(?:测试|脚本)|(?:测试|构建)(?:报告|用例|方案|框架|工具)|构建(?:一个|一套)|\b(?:create|write|add) tests?\b",RegexOptions.IgnoreCase))continue;
                string[] categories={"测试","构建","静态检查"};
                string[] terms={@"测试|\b(?:pytest|vitest|unittest|tests?|ctest)\b",@"构建|编译|\bbuild\b",@"静态检查|类型检查|语法检查|\b(?:lint|eslint|typecheck|ruff|tsc)\b|--check\b"};
                foreach(var raw in Regex.Split(what,@"(?:、|和|以及|及|并且|并|&&|\s+and\s+)",RegexOptions.IgnoreCase)){
                    string piece=raw.Trim(),category;
                    if(piece=="")continue;
                    string signature=CommandChecks.Signature(piece,out category);
                    if(signature!=""){
                        AddCheck(result,seen,m,category,signature);
                        continue;
                    }
                    // An explicit but unsupported invocation must not be
                    // satisfied by some other suite that happened to pass.
                    bool precise=Regex.IsMatch(piece,@"(?:\x60|\b(?:npm|pnpm|yarn|npx|pytest|node|go|python|dotnet|cargo|ctest|vitest|tsc|ruff|eslint)\b)",RegexOptions.IgnoreCase);
                    for(int i=0;i<3&&result.Count<16;i++){
                        if(!Regex.IsMatch(piece,terms[i],RegexOptions.IgnoreCase))continue;
                        AddCheck(result,seen,m,categories[i],precise?"missing/"+Data.Hash(piece):categories[i]);
                    }
                }
            }
            return result.Count==0?null:result.ToArray();
        }
    }
}
