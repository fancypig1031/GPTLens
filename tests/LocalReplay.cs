using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.IO;
using System.Diagnostics;

namespace Lens {
    partial class Tests {
        sealed class Trial {
            internal Report Raw,Before;
            internal LocalWork Work;
            internal LocalReading True,Swap,Cross;
            internal bool HasSwap,HasCross;
            internal bool Old {get{return Checks(Before);}}
            internal bool Direct {get{return Checks(Raw);}}
            internal bool Topic {get{return True!=null&&True.Hits>0;}}
            internal bool Strong {get{return True!=null&&True.Grounded>0;}}
            internal static bool Checks(Report r){
                var a=r.Result.Audit;var m=r.Stats;
                return r.Pass+r.Fail>0||a!=null&&a.Passed+a.Failed>0||m.NameMatches>0||m.CommitMatch||m.TagMatch||m.ParsedDocuments>0||m.Citations>0||m.PreviewRead>0||m.Written>0;
            }
        }
        static void ReplayTotals(string label,List<Trial> rows){
            var n=rows.Where(t=>!t.Old).ToList();
            var p=n.Where(t=>t.HasSwap).ToList();
            var qa=rows.Where(t=>t.Raw.Stats.Kind=="analysis"||t.Raw.Stats.Kind=="question").ToList();
            Console.WriteLine(label+" total="+rows.Count+" rulesEvidence="+rows.Count(t=>t.Old)+" withActivity="+rows.Count(t=>t.Direct)+
                " pdf="+rows.Count(t=>t.Raw.Stats.ParsedDocuments>0)+" numeric="+rows.Count(t=>t.Raw.Stats.Facts!=null)+" numberErrors="+rows.Count(t=>t.Raw.Stats.Facts!=null&&t.Raw.Stats.Facts.Failed>0)+
                " modelRead="+rows.Count(t=>t.True!=null)+" additionalTopics="+rows.Count(t=>!t.Direct&&t.Topic)+" combined="+rows.Count(t=>t.Direct||t.Topic)+
                " independentUnits="+n.Count(t=>t.Strong)+" material="+rows.Sum(t=>t.True==null?0:t.True.Compared)+
                " supported="+rows.Count(t=>t.True!=null&&t.True.Supported>0)+" statements="+rows.Sum(t=>t.True==null?0:t.True.InternalChecks)+
                " concerns="+rows.Count(t=>t.True!=null&&t.True.Concern)+" clipped="+rows.Count(t=>t.True!=null&&t.True.Clipped));
            Console.WriteLine("  Q&A="+qa.Count+" direct="+qa.Count(t=>t.Direct)+" topicUnion="+qa.Count(t=>t.Direct||t.Topic)+
                " paired="+p.Count+" pass="+p.Count(t=>t.Topic)+" swapPass="+p.Count(t=>t.Swap!=null&&t.Swap.Hits>0)+
                " both="+p.Count(t=>t.Topic&&t.Swap!=null&&t.Swap.Hits>0)+" anchored="+p.Count(t=>t.Strong)+
                " swapAnchored="+p.Count(t=>t.Swap!=null&&t.Swap.Grounded>0)+" multi="+p.Count(t=>t.True!=null&&t.True.Grounded>=2)+
                " swapMulti="+p.Count(t=>t.Swap!=null&&t.Swap.Grounded>=2));
            var cross=n.Where(t=>t.HasCross).ToList();
            Console.WriteLine("  crossPairs="+cross.Count+" originalMatches="+cross.Count(t=>t.Topic)+
                " crossProjectMatches="+cross.Count(t=>t.Cross!=null&&t.Cross.Hits>0)+
                " obligations="+rows.Count(t=>t.True!=null&&t.True.Required!=0)+" omissions="+rows.Count(t=>t.True!=null&&t.True.Required!=t.True.Addressed)+
                " changedScores="+rows.Count(t=>t.Raw.Result.Reliability!=t.Before.Result.Reliability));
            foreach(var pass in new[]{false,true}){
                var batch=rows.Select(t=>pass?t.Raw:t.Before).ToList();
                var scores=batch.Select(t=>t.Result.Reliability).OrderBy(s=>s).ToList();
                Console.WriteLine((pass?"  dual":"  rules")+" avg="+scores.Average().ToString("F2",CultureInfo.InvariantCulture)+
                    " med="+scores[scores.Count/2]+" max="+scores.Last()+" singleDigits="+scores.Count(s=>s<10&&s>=0)+
                    " alert="+batch.Count(LensApp.Suspect)+" warnings="+batch.Count(LensApp.Warning));
            }
        }
        internal static void LocalReplay(string[] args){
            if(args.Length<2)throw new ArgumentException("Model pack parent required.");
            var end=DateTime.UtcNow;
            string until=args.FirstOrDefault(v=>v.StartsWith("--until=",StringComparison.Ordinal));
            if(until!=null&&!DateTime.TryParseExact(until.Substring(8),"yyyy-MM-dd'T'HH:mm:ss'Z'",CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal|DateTimeStyles.AssumeUniversal,out end))throw new ArgumentException("Invalid UTC end");
            string home=Environment.GetEnvironmentVariable("CODEX_HOME");
            if(String.IsNullOrEmpty(home))home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex");
            var reports=new List<Report>();
            var raw=new Dictionary<string,LocalWork>();
            var log=new LogSource(Path.Combine(home,"sessions"),r=>reports.Add(r));
            log.CollectLocal=(r,o)=>{
                if(r.At.ToUniversalTime()>=end||!Judgment.Complete(r))return;
                var w=LocalWork.Make(r,o);
                if(w!=null)raw[r.Id]=w;
                else raw.Remove(r.Id);
            };
            log.Poll();
            var rows=reports.Where(r=>Judgment.Complete(r)&&r.At.ToUniversalTime()<end).OrderBy(r=>r.At).ThenBy(r=>r.Id).ToArray();
            Console.WriteLine("Count="+rows.Length+" cohort="+Data.Hash(String.Join("|",rows.Select(r=>Data.Hash(r.Id)).OrderBy(k=>k))));
            if(rows.Length==0)throw new InvalidDataException("No eligible local replies.");
            var b1=new Baseline();var b2=new Baseline();
            var history=new List<Trial>();var durations=new List<double>();
            using(var judge=new LocalJudge(new ModelPack(Path.GetFullPath(args[1])),true)){
                foreach(var r in rows){
                    // Compare local modes here. For real version comparisons
                    // tests/Compare.ps1 compiles each complete source tree.
                    var old=r.Copy();old.Stats.Language=null;
                    b1.Review(old);
                    var t=new Trial{Raw=r,Before=old};
                    if(raw.TryGetValue(r.Id,out t.Work)){
                        var w=t.Work;var clock=Stopwatch.StartNew();
                        t.True=judge.Read(w.Prompt,w.Answer,w.Clipped,w.Inherited,w.Focus,w.Sources);
                        durations.Add(clock.Elapsed.TotalMilliseconds);
                        r.Stats.Language=t.True;
                        var candidates=history.Where(a=>a.Work!=null&&a.Work.Prompt!=w.Prompt&&a.Work.Answer!=w.Answer&&
                            a.Raw.At<r.At&&a.Raw.Stats.Workspace==r.Stats.Workspace);
                        var swap=candidates.LastOrDefault(a=>a.Raw.Thread==r.Thread)??candidates.LastOrDefault();
                        if(swap!=null&&!t.Old){
                            t.HasSwap=true;t.Swap=judge.Read(w.Prompt,swap.Work.Answer,w.Clipped||swap.Work.Clipped,w.Inherited);
                        }
                        var cross=history.LastOrDefault(a=>a.Work!=null&&a.Work.Prompt!=w.Prompt&&a.Work.Answer!=w.Answer&&
                            a.Raw.At<r.At&&a.Raw.Stats.Workspace!=""&&r.Stats.Workspace!=""&&a.Raw.Stats.Workspace!=r.Stats.Workspace);
                        if(cross!=null&&!t.Old){
                            t.HasCross=true;t.Cross=judge.Read(w.Prompt,cross.Work.Answer,w.Clipped||cross.Work.Clipped,w.Inherited);
                        }
                    }
                    b2.Review(r);history.Add(t);
                }
                ChallengeHistory(judge,history.Select(t=>t.Work).Where(w=>w!=null));
            }
            if(history.Count>=2){
                ReplayTotals("early",history.Take(history.Count/2).ToList());
                ReplayTotals("later",history.Skip(history.Count/2).ToList());
            }
            ReplayTotals("combined",history);
            if(durations.Count>0){
                durations.Sort();
                Console.WriteLine("Model milliseconds per reply median="+Math.Round(durations[durations.Count/2],1)+
                    " p95="+Math.Round(durations[(durations.Count-1)*95/100],1)+" max="+Math.Round(durations.Last(),1));
            }
            Console.WriteLine("Weak topic checks and swapped controls do not measure downgrade accuracy.");
        }
    }
}
