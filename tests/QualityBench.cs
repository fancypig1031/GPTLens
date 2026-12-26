using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Diagnostics;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Lens {
    // This standalone entry point also compiles with a frozen 4.3 source
    // tree and -define:V43. It deliberately does not simulate an older
    // baseline by removing selected fields from a post-upgrade report.
    internal static partial class QualityBench {
        internal sealed class Row{
            internal Report R;
            internal LocalWork Job;
            internal bool External=false,Direct,WithLinks,Facet=false,Goal=false,Confirmed,Core=false;
            internal int Immediate,Rules=0,Single=0,Calls=0;
            internal bool Matched;
            internal bool QA{get{return R.Stats.Kind=="analysis"||R.Stats.Kind=="question";}}
            internal bool Evidence {get{return Direct||External;}}
        }
        internal static bool Existing(Report r){
            var a=r.Result.Audit;var m=r.Stats;
            return r.Pass+r.Fail>0||a!=null&&a.Passed+a.Failed>0||m.NameMatches>0||m.CommitMatch||m.TagMatch||m.ParsedDocuments>0;
        }
        internal static bool Flag(Report r){
            var a=r.Result.Audit;var m=r.Stats;
            return r.Fail>0||a!=null&&a.Failed>0||m.Claims!=null&&m.Claims.Conflict>0||
                m.Facts!=null&&m.Facts.Failed>0||m.Language!=null&&(m.Language.Concern||m.Language.Copied)||
                r.Status=="需复核"||r.Status=="疑似重复";
        }
        internal static string Home(){
            string home=Environment.GetEnvironmentVariable("CODEX_HOME");
            return String.IsNullOrEmpty(home)?Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex"):home;
        }
        static string Mean(IEnumerable<int> v){return v.Average().ToString("F2",CultureInfo.InvariantCulture);}
        static void Summary(string group,IEnumerable<Row> section){
            var rows=section.ToArray();if(rows.Length==0)return;
            var scores=rows.Select(t=>t.Immediate).OrderBy(s=>s).ToArray();
            Console.WriteLine(group+" total="+scores.Length+" mean="+Mean(scores)+" median="+scores[scores.Length/2]+
                " max="+scores.Last()+" single="+scores.Count(v=>v<10)+" direct="+rows.Count(t=>t.Direct)+
                " core="+rows.Count(t=>t.Core)+" matched="+rows.Count(t=>t.Matched)+" withFileTimes="+rows.Count(t=>t.Evidence)+" withLinkOnly="+rows.Count(t=>t.WithLinks)+
                " withFocus="+rows.Count(t=>t.WithLinks||t.Facet)+" modelReads="+rows.Count(t=>t.R.Stats.Language!=null)+
                " modelCompare="+rows.Count(t=>t.R.Stats.Language!=null&&t.R.Stats.Language.Compared+t.R.Stats.Language.InternalChecks>0)+
                " materialOK="+rows.Count(t=>t.Confirmed)+" flagged="+rows.Count(t=>Flag(t.R))+" suspected="+rows.Count(t=>LensApp.Suspect(t.R))+
                " calibrated="+rows.Count(t=>t.R.Result.Signals.Adjustment!=0)+" feedback="+rows.Count(t=>t.R.Result.Signals.Feedback!=0));
#if !V43
            Console.WriteLine("  withFiles="+rows.Count(t=>t.R.Stats.Written>0)+" citations="+rows.Count(t=>t.R.Stats.Citations>0)+" pages="+rows.Count(t=>t.R.Stats.CitedPages>0)+" views="+rows.Count(t=>t.R.Stats.PreviewRead>0)+" linkedViews="+rows.Count(t=>t.R.Stats.PreviewFiles>0)+" withChecks="+rows.Count(t=>t.R.Stats.Checks!=null&&t.R.Stats.Checks.Total>0)+
                " subtotal="+String.Join("/",Enumerable.Range(0,AnswerChecks.Groups).Select(i=>rows.Count(t=>t.R.Stats.Checks!=null&&t.R.Stats.Checks.Checked[i]>0)))+
                " failures="+String.Join("/",Enumerable.Range(0,AnswerChecks.Groups).Select(i=>rows.Count(t=>t.R.Stats.Checks!=null&&t.R.Stats.Checks.Errors[i]>0)))+
                " intent="+rows.Count(t=>t.Goal)+" related="+rows.Count(t=>t.Facet)+" missed="+rows.Count(t=>t.R.Stats.Checks!=null&&t.R.Stats.Checks.Missing!=0)+
                " rulesAvg="+Mean(rows.Select(t=>t.Rules))+" singleAvg="+Mean(rows.Select(t=>t.Single))+" changedByModels="+rows.Count(t=>t.Immediate!=t.Rules)+
                " modelInvoked="+rows.Count(t=>t.Calls>0)+" calls="+rows.Sum(t=>t.Calls));
#endif
        }
        internal static void Replay(string[] args){
            var timer=Stopwatch.StartNew();
            var end=DateTime.ParseExact("2026-12-25T14:54:04Z","yyyy-MM-dd'T'HH:mm:ss'Z'",CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal|DateTimeStyles.AssumeUniversal);
            var until=args.FirstOrDefault(x=>x.StartsWith("--until="));
            if(until!=null)end=DateTime.ParseExact(until.Substring(8),"yyyy-MM-dd'T'HH:mm:ss'Z'",CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal|DateTimeStyles.AssumeUniversal);
            Mutations=args.Contains("--extra");Cutoff=end;
            var current=new List<Report>();var raw=new Dictionary<string,LocalWork>();
            var log=new LogSource(Path.Combine(Home(),"sessions"),r=>current.Add(r));
            log.CollectLocal=(r,o)=>{
                if(r.At.ToUniversalTime()>=end||!Judgment.Complete(r))return;
                CheckNegative(r,o);
                var w=LocalWork.Make(r,o);
                if(w!=null)raw[r.Id]=w;else raw.Remove(r.Id);
            };
            log.Poll();
            var rows=current.Where(r=>Judgment.Complete(r)&&r.At.ToUniversalTime()<end).OrderBy(r=>r.At).ThenBy(r=>r.Id)
                .Select(r=>new Row{R=r,Job=raw.ContainsKey(r.Id)?raw[r.Id]:null}).ToArray();
            Console.WriteLine("History count="+rows.Length+" sample="+Data.Hash(String.Join("|",rows.Select(t=>Data.Hash(t.R.Id)).OrderBy(k=>k)))+" scanMs="+timer.ElapsedMilliseconds);
            if(rows.Length==0)throw new InvalidDataException();
            var pack=new ModelPack(ModelPack.DefaultRoot);var full=new Baseline();
#if !V43
            var basic=new Baseline();var lite=new Baseline();
            using(var single=new LocalJudge(pack,false)){
                foreach(var x in rows){
                    var r=x.R.Copy();basic.Review(r);x.Rules=r.Result.Reliability;
                    var w=x.Job;r=x.R.Copy();
                    if(w!=null)r.Stats.Language=Read(single,w);
                    lite.Review(r);x.Single=r.Result.Reliability;
                }
            }
#endif
            var ms=new List<double>();
            using(var judge=new LocalJudge(pack,true)){
                foreach(var t in rows){
                    var r=t.R;var w=t.Job;var m=r.Stats;
                    if(w!=null){
                        var s=Stopwatch.StartNew();
                        m.Language=Read(judge,w);
                        ms.Add(s.Elapsed.TotalMilliseconds);
                    }
                    full.Review(r);
                    var a=r.Result.Audit;var lang=m.Language;
                    t.Immediate=r.Result.Reliability;
                    t.Direct=Existing(r);t.Core=t.Matched=t.Direct;
                    t.Confirmed=lang!=null&&lang.Confirmed;
#if !V43
                    var v=m.Checks;
                    t.Goal=v!=null&&v.Asked!=0;t.Facet=v!=null&&v.Addressed!=0;
                    t.External=m.Written>0;
                    t.Matched|=m.Citations>0||t.External||m.PreviewFiles>0;
                    t.Direct|=m.Citations>0||m.PreviewRead>0;
                    t.WithLinks=t.Evidence||v!=null&&v.Checked[AnswerChecks.Link]>0;
                    t.Calls=lang==null?0:lang.Inferences;
#else
                    t.WithLinks=t.Direct;
#endif
                }
            }
            Summary("all",rows);Summary("first",rows.Take(rows.Length/2));Summary("later",rows.Skip(rows.Length/2));Summary("qa",rows.Where(t=>t.QA));Summary("low",rows.Where(t=>t.Immediate<10));
            MutateReport(rows);
            ms.Sort();
            if(ms.Count>0)Console.WriteLine("ms P50="+ms[ms.Count/2].ToString("F1")+" P95="+ms[(ms.Count-1)*95/100].ToString("F1")+" max="+ms.Max().ToString("F1"));
            // Optional in-memory comparison by ordinal within a hashed cohort.
            // Contains no text, project names, paths or identifiers.
            if(args.Contains("--ordinal"))Console.WriteLine("ordinal="+String.Join(" ",rows.Select(t=>
                t.Immediate+"."+(t.Direct?1:0)+(t.External?1:0)+(t.WithLinks?1:0)+(t.QA?1:0)+(t.Facet?1:0)+(Flag(t.R)?1:0)+(t.Matched?1:0)+(t.Core?1:0))));
        }
        internal static LocalReading Read(LocalJudge judge,LocalWork w){
#if V43
            return judge.Read(w.Prompt,w.Answer,w.Clipped,w.Inherited);
#else
            return judge.Read(w.Prompt,w.Answer,w.Clipped,w.Inherited,w.Focus,w.Sources);
#endif
        }
        internal static int Main(string[] args){
            try{
                Process.GetCurrentProcess().PriorityClass=ProcessPriorityClass.BelowNormal;
                System.Threading.Thread.CurrentThread.CurrentCulture=CultureInfo.InvariantCulture;
                Console.OutputEncoding=Encoding.UTF8;
                if(args.Contains("--quality-replay"))Replay(args);
                else RunCases(args);
                return 0;
            }catch(Exception ex){Console.Error.WriteLine("Benchmark failed "+ex.GetType().Name+(ex.Message=="URL mutation"||ex.Message=="Path mutation"?" "+ex.Message:""));return 1;}
        }
        static partial void RunCases(string[] args);
    }
}
