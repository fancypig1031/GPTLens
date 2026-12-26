using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Lens {
    // Optional test executable only. No writes, external requests, model calls,
    // command execution, original messages, identifiers or paths in the output.
    // Uses the public 4.0 types too so both trees can run the same measurements.
    internal static class ReplayAudit {
        static readonly Regex Invocation=new Regex(@"(?im)(?:^|[\n;&])\s*&?\s*['""]?(?:[\w.:/\\-]+[/\\])?LensTests\.exe\b|(?:^|[\n;&])\s*(?:\.\\)?build\.ps1\s+-Test\b",
            RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(60));
        static readonly Regex Success=new Regex(@"(?m)^\s*PASS [1-9][0-9]{1,5}\s*$");
        static readonly Regex Failure=new Regex(@"(?i)System\.(?:Exception|InvalidOperationException)[\s:]");
        static readonly Regex Frame=new Regex(@"(?i)\bLens\.Tests\.");
        sealed class Counts {
            public int Positive,Negative,Found,CorrectPositive,CorrectNegative,Outside,MaskedCaught,MaskedGreen,MaskedMissing;
            public HashSet<string> Seen=new HashSet<string>();
        }
        static void Match(Dictionary<string,object> item,string cwd,string key,Counts c,bool exercise){
            if(!(item.Get("exit_code") is int))return;
            var parts=item.Get("command") as object[];
            string cmd=parts==null?item.Str("command"):parts.LastOrDefault() as string??"";
            if(cmd.Length>32768)return;
            try{if(!Invocation.IsMatch(cmd))return;}catch(RegexMatchTimeoutException){return;}
            string output=item.Str("aggregated_output");
            if(output.Length>8192)output=output.Substring(output.Length-8192);
            bool ok=Success.IsMatch(output),bad=Failure.IsMatch(output)&&Frame.IsMatch(output);
            int exit=(int)item.Get("exit_code");
            if(ok==bad||bad!=(exit!=0))return;
            if(item.Str("id")!=""&&!c.Seen.Add(key+"/"+item.Str("id")))return;
            if(ok)c.Positive++;else c.Negative++;
            var m=new Metrics{RootHint=cwd};m.CheckCommand(item);m=m.Copy();
            if(m.Work!=null&&m.Work.OtherProject>0)c.Outside++;
            if(m.CheckExit>=0&&m.CheckType=="测试"){
                c.Found++;
                if(m.CheckExit==0&&ok)c.CorrectPositive++;
                if(m.CheckExit>0&&bad)c.CorrectNegative++;
            }
            if(!bad||!exercise)return;
            var copy=new Dictionary<string,object>(item);
            copy["exit_code"]=0;copy["status"]="completed";
            var masked=new Metrics{RootHint=cwd};masked.CheckCommand(copy);masked=masked.Copy();
            if(masked.CheckExit>0&&masked.CheckType=="测试")c.MaskedCaught++;
            else if(masked.CheckExit==0)c.MaskedGreen++;
            else c.MaskedMissing++;
        }
        static void Anchors(string root,List<Report> rows,bool exercise){
            // Narrow reference set with an actual program marker, a terminal
            // PASS line or failure stack, and an agreeing process status.
            var groups=new HashSet<string>(rows.Select(r=>r.Thread));
            var ids=new HashSet<string>(rows.Select(r=>r.Id));
            var totals=new Counts();
            int unreadable=0;
            foreach(var file in Directory.EnumerateFiles(root,"rollout-*.jsonl",SearchOption.AllDirectories)){
                string name=Path.GetFileNameWithoutExtension(file);
                if(name.Length<36)continue;
                string session=name.Substring(name.Length-36);
                if(!groups.Contains(session))continue;
                string turn="",cwd="";
                try{
                    using(var fs=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
                    using(var reader=new StreamReader(fs,Encoding.UTF8)){
                        string line;
                        while((line=reader.ReadLine())!=null){
                            if(line.Length>2097152)continue;
                            string head=line.Substring(0,Math.Min(460,line.Length));
                            if(!head.Contains("turn_context")&&!head.Contains("task_started")&&!head.Contains("CommandExecution"))continue;
                            var e=Data.Parse(line);var p=e.Obj("payload");if(p==null)continue;
                            if(p.Str("type")=="task_started"){turn=p.Str("turn_id");cwd="";}
                            if(e.Str("type")=="turn_context"){if(p.Str("turn_id")!="")turn=p.Str("turn_id");cwd=p.Str("cwd");}
                            var item=p.Obj("item");var id=session+"/"+turn;
                            if(item.Str("type")!="CommandExecution"||p.Str("type")!="item_completed"||!ids.Contains(id)||
                               p.Str("turn_id")!=""&&turn!=p.Str("turn_id"))continue;
                            Match(item,cwd,id,totals,exercise);
                        }
                    }
                }catch(IOException){unreadable++;}catch(UnauthorizedAccessException){unreadable++;}
            }
            var c=totals;
            Console.WriteLine("LensTests reference="+(c.Positive+c.Negative)+" found="+c.Found+
                " rightPass="+c.CorrectPositive+"/"+c.Positive+" rightFail="+c.CorrectNegative+"/"+c.Negative+" outside="+c.Outside+" unreadable="+unreadable);
            if(exercise)Console.WriteLine("In-memory exit masking only: caught="+c.MaskedCaught+" falseGreen="+c.MaskedGreen+" unknown="+c.MaskedMissing);
        }
        internal static List<Report> Run(string[] args){
            DateTime end=DateTime.UtcNow;
            var until=args.FirstOrDefault(v=>v.StartsWith("--until=",StringComparison.Ordinal));
            if(until!=null&&!DateTime.TryParseExact(until.Substring(8),"yyyy-MM-dd'T'HH:mm:ss'Z'",CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal|DateTimeStyles.AssumeUniversal,out end))throw new ArgumentException("Expected --until=YYYY-MM-DDTHH:mm:ssZ");
            string root=Environment.GetEnvironmentVariable("CODEX_HOME");
            if(String.IsNullOrEmpty(root))root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex");
            root=Path.Combine(root,"sessions");
            var items=new List<Report>();
            new LogSource(root,r=>items.Add(r)).Poll();
            var rows=items.Where(r=>!r.Live&&!r.Partial&&r.Stats.Finished&&r.At.ToUniversalTime()<end).OrderBy(r=>r.At).ThenBy(r=>r.Id).ToList();
            var b=new Baseline();
            foreach(var r in rows)b.Review(r);
            var checks=rows.Where(r=>r.Pass+r.Fail>0||r.Result.Audit!=null&&r.Result.Audit.Passed+r.Result.Audit.Failed>0).ToList();
            Console.WriteLine("Completed="+rows.Count+" withEvidence="+checks.Count+" direct="+checks.Count(r=>r.Pass+r.Fail>0||
                r.Result.Audit!=null&&r.Result.Audit.Passed+r.Result.Audit.Failed>r.Result.Audit.Observed)+
                " command="+rows.Count(r=>r.Stats.CheckExit>=0)+" stale="+rows.Count(r=>r.Stats.Work!=null&&r.Stats.Work.Superseded>0)+
                " warnings="+rows.Count(LensApp.Warning)+" scored="+rows.Count(r=>r.Result.Risk>=0));
            var final=rows.Where(Judgment.Complete).ToArray();
            if(final.Length>0){
                var refs=final.Where(r=>r.Stats.NameMatches>0||r.Stats.CommitMatch||r.Stats.TagMatch).ToArray();
                Console.WriteLine("Complete answers="+final.Length+" alarm="+final.Count(LensApp.Suspect)+
                    " has confidence="+final.Count(r=>r.Result.Reliability>=0)+" mean="+final.Average(r=>r.Result.Reliability).ToString("F2",CultureInfo.InvariantCulture)+
                    " with references="+refs.Length+" additional="+refs.Except(checks).Count());
            }
            Console.WriteLine("All scores describe observations only. Backend model changes are not labeled.");
            if(rows.Count>0&&(args.Contains("--anchors")||args.Contains("--exercise")))Anchors(root,rows,args.Contains("--exercise"));
            return rows;
        }
    }
}
