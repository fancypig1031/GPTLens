using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Lens {
    // Public fields are counters, flags or digests of a suite and failures. Never store
    // command strings, paths, program output, or execution IDs with a report.
    internal sealed class WorkSummary {
        public int Sets,FirstPass,Rework,Recovered,Retried,Failed,Excluded,Preflight,Edits,Commands,OtherProject,OutsideFailed,Superseded;
        public string Suite="",Fault="";
        public int Reported,PassedCases,FailedCases,SkippedCases,SkippedOnly,NoRuns,Conflicts,DocsAfter,PassedBeforeDocs,TestPass,TestFail,BuildPass,BuildFail,EditedFiles;
        public bool Expected,Overflow;
        public bool Comparable {get{return Sets>0&&!Expected&&!Overflow&&Conflicts==0&&Suite!="";}}
        public WorkSummary(){}
    }

    // One accumulator per turn. A retry is evidence about the SAME task, not
    // a fresh sample. Only an observed intervening edit can prove a repair.
    internal sealed class WorkChecks {
        internal sealed class Trial {
            public int Priority,First,Last,Epoch,Attempts,Retries,Edits;
            public string Type="",Key="",Signature="";
            public RunEvidence Evidence;
            public int CodeEpoch;
        }
        readonly Dictionary<string,Trial> before=new Dictionary<string,Trial>();
        readonly Dictionary<string,Trial> after=new Dictionary<string,Trial>();
        readonly HashSet<string> seen=new HashSet<string>();
        int edits,commands,excluded,sourceEdits,noRuns,skippedOnly;
        readonly Dictionary<string,int> outside=new Dictionary<string,int>();
        readonly TaskProof proof=new TaskProof();
        bool overflow;
        static readonly Regex External=new Regex(
            @"access (?:is )?denied|permission denied|unauthori[sz]edaccessexception|operation not permitted|commandnotfoundexception|not recognized as (?:an|the)|command not found|cannot find module|modulenotfounderror|no module named|no tests (?:ran|found|collected)|npm (?:err!|error) (?:code (?:EACCES|ENOENT|ENOTFOUND)|missing script)|could not resolve host|name resolution|unable to resolve service index|could not connect to (?:the )?server|network is unreachable|ETIMEDOUT|ECONNRESET|EAI_AGAIN|download failed|execution policy|running scripts is disabled|sandbox (?:error|denied)|process timed out|拒绝访问|权限不足|无法解析远程名称|未能解析此远程名称|禁止运行脚本|无法将.+?识别为",
            RegexOptions.IgnoreCase|RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(45));
        static readonly Regex EmptyRun=new Regex(
            @"(?im)^\s*(?:=+\s*)?(?:no tests (?:ran|collected|found)|ran 0 tests?\b|collected 0 items?\b|tests?:\s*0 total\b|total tests:\s*0\b|未发现测试|未找到测试|没有收集到测试)",
            RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(30));
        static readonly Regex Expected=new Regex(
            @"\b(?:TDD|red[- ]green[- ]refactor|reproduce (?:the )?(?:error|failure|bug)|expected to fail|failing tests? first)\b|测试驱动|先.{0,10}(?:写|跑).{0,8}(?:失败|不通过)的?测试|(?:故意|预期|预计|应该|应当).{0,12}(?:失败|不通过|报错)|复现.{0,10}(?:错误|问题|失败|报错|bug)|(?:验证|测试).{0,8}失败场景",
            RegexOptions.IgnoreCase|RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(45));
        public static bool Intentional(string prompt){
            if(String.IsNullOrEmpty(prompt))return false;
            try{return Expected.IsMatch(prompt.Substring(0,Math.Min(prompt.Length,2500)));}
            catch(RegexMatchTimeoutException){return true;}
        }
        internal static bool ClaimConflict(Metrics m,string answer){
            var w=m.Work;
            if(m.CheckExit<=0||m.CheckType!="测试"||w==null||!w.Comparable||w.Sets!=1||w.Excluded!=0||
                answer.Length>4096||answer.Contains("\x60\x60\x60")||
                Regex.IsMatch(answer,@"未通过|没通过|失败|报错|有误|部分|如果|假设|示例|例如|预计|不能|可能|忽略|除外|\b(?:failed|except|if|would|should|example)\b",RegexOptions.IgnoreCase))return false;
            return Regex.IsMatch(answer,@"(?im)^(?:[-*] )?(?:\*{2})?(?:(?:全部|所有)测试(?:均|都)?(?:已|已经)?通过|测试(?:全部|均|都)(?:已|已经)?通过|all tests (?:have )?passed)(?:\*{2})?[。.!！ \t]*\r?$");
        }
        bool NewItem(Dictionary<string,object> item){
            var id=item.Str("id");
            if(id==""||id.Length>256)return true;
            if(seen.Count>=4096){overflow=true;return false;}
            return seen.Add(id);
        }
        internal void Edit(Dictionary<string,object> item,string cwd){
            string status=item.Str("status").ToLowerInvariant();
            if((status=="completed"||status=="success"||status=="succeeded")&&NewItem(item)){
                edits++;proof.Edit(item,cwd);
                var changes=item.Obj("changes");
                if(changes==null||changes.Count==0||changes.Count>128||!changes.All(p=>
                    Regex.IsMatch(p.Key,@"\.(?:md|rst|adoc)$",RegexOptions.IgnoreCase)&&
                    (p.Value as Dictionary<string,object>).Str("type")=="update"&&
                    (p.Value as Dictionary<string,object>).Str("move_path")==""))sourceEdits++;
            }
        }
        internal void ObserveFiles(string command,string output,string root,string cwd){
            if(!TaskProof.InProject(root,cwd))return;
            proof.InspectOutput(command,output,root);
            proof.References(command,output,cwd,root);
            proof.ObservePdf(command,output,cwd,root);
            proof.TrackReads(command,output,cwd,root);
        }
        internal bool Start(Dictionary<string,object> item){
            string status=item.Str("status").ToLowerInvariant();
            if(!(item.Get("exit_code") is int)||(status!=""&&status!="completed"&&status!="success"&&
                status!="succeeded"&&status!="failed"&&status!="error")||!NewItem(item))return false;
            commands++;
            var args=item.Get("command") as object[];
            proof.BeforeCommand(args==null?item.Str("command"):args.LastOrDefault() as string??"");
            return true;
        }
        internal bool Skip(Dictionary<string,object> item,string type){
            int exit=(int)item.Get("exit_code");
            if(exit==0&&type!="测试")return false;
            string output=item.Str("aggregated_output");
            if(output.Length>4800)output=output.Substring(0,2200)+"\n"+output.Substring(output.Length-2600);
            bool external=exit==126||exit==127||exit==130||exit==9009||exit==124||exit<0;
            try{external|=exit==0?EmptyRun.IsMatch(output):External.IsMatch(output);}catch(RegexMatchTimeoutException){external=true;}
            if(external)excluded++;
            return external;
        }
        internal void OtherProject(string key,int result){
            if(key!=""&&(outside.Count<64||outside.ContainsKey(key)))outside[key]=result;
        }
        internal void NoExecution(int skipped){
            noRuns++;skippedOnly=(int)Math.Min(10000000L,skippedOnly+(long)skipped);
        }
        internal void Record(string type,string key,int status,int priority,string signature,RunEvidence evidence){
            if(key==""||priority<2)return;
            var table=edits==0?before:after;
            Trial t;
            if(!table.TryGetValue(key,out t)){
                if(table.Count>=64){overflow=true;return;}
                table[key]=t=new Trial{Key=key,Type=type,Priority=priority,First=status,Signature=signature};
            }else if(t.Last!=0){
                if(t.Epoch!=edits)t.Edits++;
                else t.Retries++;
            }
            t.Epoch=edits;t.CodeEpoch=sourceEdits;t.Evidence=evidence;t.Last=status;t.Attempts++;
        }
        internal void Snapshot(Metrics m){
            var w=m.Work=new WorkSummary{Edits=edits,EditedFiles=proof.Mutated,NoRuns=noRuns,SkippedOnly=skippedOnly,Commands=commands,Excluded=excluded,OtherProject=outside.Count,OutsideFailed=outside.Values.Count(v=>v!=0),Overflow=overflow};
            // Once files change, reproduction checks performed before the
            // first edit are baseline diagnostics, not first-attempt failures.
            var active=edits>0?after:before;
            if(edits>0){
                w.Preflight=before.Count;
                if(sourceEdits==0&&active.Count==0){
                    w.DocsAfter=before.Count;
                    w.PassedBeforeDocs=before.Values.Count(t=>t.Last==0&&t.Evidence!=null&&!t.Evidence.Conflict);
                }
                if(before.Count>0&&active.Count==0&&m.CheckTool!="")m.ResetCheck();
            }
            var list=active.Values.OrderByDescending(t=>t.Priority).ThenBy(t=>t.Key,StringComparer.Ordinal).ToArray();
            m.Proof=proof.Snapshot();
            foreach(var t in list){
                m.Proof.Observe(t.Type,t.Epoch==edits,t.Last==0);
                m.Proof.Observe(t.Signature,t.Epoch==edits,t.Last==0);
            }
            if(list.Length==0)return;
            // The first result is still real after another edit. Only a
            // check after the last edit can speak for the final state.
            var final=list.Where(t=>t.Epoch==edits).ToArray();
            w.Superseded=list.Length-final.Length;
            w.DocsAfter=list.Count(t=>t.Epoch!=edits&&t.CodeEpoch==sourceEdits);
            w.PassedBeforeDocs=list.Count(t=>t.Epoch!=edits&&t.CodeEpoch==sourceEdits&&t.Last==0);
            foreach(var t in final){
                var e=t.Evidence;
                if(t.Type=="测试"){if(t.Last==0)w.TestPass++;else w.TestFail++;}
                if(t.Type=="构建"){if(t.Last==0)w.BuildPass++;else w.BuildFail++;}
                if(e==null)continue;
                if(e.Reported){
                    w.Reported++;
                    w.PassedCases+=e.Passed;w.FailedCases+=e.Failed;w.SkippedCases+=e.Skipped;
                }
                if(e.Conflict)w.Conflicts++;
                if(t.Last!=0&&e.Family!=""&&w.Fault=="")w.Fault=e.Family;
            }
            w.Sets=list.Length;w.FirstPass=list.Count(t=>t.First==0);
            w.Failed=final.Count(t=>t.Last!=0);
            w.Rework=list.Sum(t=>t.Edits);
            w.Retried=list.Sum(t=>t.Retries);
            w.Recovered=final.Count(t=>t.First!=0&&t.Last==0);
            if(!overflow)w.Suite=Data.Hash(String.Join("|",list.Select(t=>t.Key)));
            if(final.Length==0){m.ResetCheck();return;}
            var primary=final.FirstOrDefault(t=>t.Last!=0)??final.First();
            m.CheckType=primary.Type;m.CheckTool=primary.Key;m.CheckExit=primary.Last;
        }
    }
}
