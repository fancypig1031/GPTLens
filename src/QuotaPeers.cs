using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Lens {
    // Public observations use one unit throughout: equivalent uncached inputs
    // per one percentage point of GPT-6.3 Astra allowance. Never infer one plan from another.
    internal sealed class PeerSample {
        public string Plan,Author,Method;
        public int Minutes,Issue;
        public long Comment;
        public DateTime Day;
        public double Low,High,Value,Span;
        public bool Standard,Isolated,Aggregate,Historical;
        public string Seed="";
        public string Source {get{return Issue>0?"#"+Issue:Seed;}}
        public string Url {get{return Issue>0?"https://github.com/openai/codex/issues/"+Issue+
                (Comment>0?"#issuecomment-"+Comment:""):PeerSeeds.Link(Seed);}}
        public bool Strict {get{return !Historical&&Standard&&Isolated&&!Aggregate&&Span>=4;}}
        public static double Project(double uncached,double cached,double output,double share){
            return (uncached+.05*cached+5*output)/share;
        }
        public static string AuthorKey(string login){return Data.Hash("github:"+login.Trim().ToLowerInvariant());}
        public string Fingerprint {get{return Plan+"|"+Minutes+"|"+Math.Round(Span,4)+"|"+Math.Round(Value,2);}}
        public bool Valid(DateTime now){
            return PeerReport.Supported(Plan,Minutes)&&Day>=now.Date.AddDays(-PeerReport.Retention)&&Day<=now.Date&&
                Issue>=0&&Comment>=0&&(Issue>0||Seed!="")&&Regex.IsMatch(Author??"",@"\A[0-9A-F]{24}\z")&&
                (Method=="tokens"||Method=="prompt"||Method=="aggregate"||Method=="cost")&&
                Low>=100&&High<=50000000&&Low<=Value&&Value<=High&&Span>=0&&Span<=200&&
                (Seed!=""||Issue>0&&Span>=1&&Span<=100&&Low==High&&!Aggregate&&(Method=="tokens"||Method=="prompt"));
        }
    }

    internal sealed class PeerReport {
        public const int Retention=45;
        public PeerSample[] Rows=new PeerSample[0];
        public double Lower,Upper,Mid,Previous,Current;
        public int FreshCount,OldCount,Included;
        public bool Reliable,Falling;
        public DateTime Latest;
        public static bool Supported(string plan,int minutes){
            return minutes==300?plan=="plus":minutes==10080&&(plan=="plus"||plan=="prolite"||plan=="pro"||plan=="promax");
        }
        static bool Consistent(PeerSample[] items,double median){
            return items.Length>=3&&median>0&&Baseline.Median(items.Select(x=>Math.Abs(x.Value-median)))<=.15*median&&
                items.Count(x=>Math.Abs(x.Value-median)<=.2*median)>=Math.Ceiling(.75*items.Length);
        }
        public static PeerReport Build(IEnumerable<PeerSample> data,string plan,int minutes,DateTime utcNow){
            var eligible=data.Where(x=>x!=null&&x.Plan==plan&&x.Minutes==minutes&&x.Valid(utcNow))
                .OrderByDescending(x=>x.Day).ThenByDescending(x=>x.Strict).ThenByDescending(x=>x.Span)
                .ThenByDescending(x=>x.Issue).ThenByDescending(x=>x.Comment).ToList();
            // One author gets at most one vote. A repeated table is not an
            // additional account, even if published under a second username.
            var all=eligible.GroupBy(x=>x.Author).Select(g=>g.First())
                .GroupBy(x=>x.Fingerprint).Select(g=>g.First()).ToArray();
            if(all.Length==0)return null;
            var current=all.Where(x=>!x.Historical&&x.Day>=utcNow.Date.AddDays(-20)).ToArray();
            var pool=current.Length>0?current:all;
            var r=new PeerReport{Rows=all,Latest=all[0].Day,Included=current.Length,Lower=pool.Min(x=>x.Low),Upper=pool.Max(x=>x.High),
                Mid=Baseline.Median(pool.Select(x=>x.Value))};
            // Public discussion posts are generally only descriptive. For
            // alerts require two recent independent, explicitly isolated,
            // standard-speed cohorts and a shift larger than ordinary scatter.
            var strict=all.Where(x=>x.Strict).ToArray();
            var fresh=strict.Where(x=>x.Day>=utcNow.Date.AddDays(-6)).ToArray();
            var old=strict.Where(x=>x.Day<utcNow.Date.AddDays(-6)&&x.Day>=utcNow.Date.AddDays(-20)).ToArray();
            r.FreshCount=fresh.Length;r.OldCount=old.Length;
            r.Current=Baseline.Median(fresh.Select(x=>x.Value));
            r.Previous=Baseline.Median(old.Select(x=>x.Value));
            r.Reliable=Consistent(fresh,r.Current);
            r.Falling=r.Reliable&&Consistent(old,r.Previous)&&r.Current<=r.Previous*.75&&
                fresh.Count(x=>x.Value<=.8*r.Previous)>=Math.Ceiling(.75*fresh.Length);
            return r;
        }
        public string Position(double equivalent){
            double gap=(equivalent/Mid-1)*100;
            if(Math.Abs(gap)<.5)return "接近样本";
            return "较样本"+(gap<0?"低 ":"高 ")+Math.Abs(gap).ToString("0.#",CultureInfo.InvariantCulture)+"%";
        }
    }
}
