using System;
using System.Collections.Generic;

namespace Lens {
    // Reviewed, dated fallback observations. None of these examples by itself
    // authorizes an alert. Refreshes do not change the age of a measurement.
    internal static class PeerSeeds {
        internal static string Link(string source){
            switch(source){
                case "ModelDial":return "https://modeldial.com/subscriptions/codex";
                case "社区":return "https://community.openai.com/t/pro-100-needs-a-before-and-after-usage-calculator-my-astra-logs-show-why/1435598";
                case "Isomoes":return "https://isomoes.github.io/zh/blog/tools/chatgpt-codex-plan-value/";
                case "10nx":return "https://10nx.app/blog/what-my-100-codex-plan-covered/";
                case "Reddit":return "https://www.reddit.com/r/codex/comments/1yqx9pm/i_used_281_million_tokens_in_2_days_with_gpt63/";
                default:return "";
            }
        }
        static PeerSample Row(string name,int day,string plan,int minutes,double share,double value){
            return new PeerSample{Seed=name,Author=Data.Hash("ref:"+name),Day=new DateTime(2026,12,day,0,0,0,DateTimeKind.Utc),
                Plan=plan,Minutes=minutes,Span=share,Method="tokens",Low=value,High=value,Value=value};
        }
        static PeerSample Group(string plan,double low,double high,double center){
            var r=Row("GitHub",17,plan,10080,0,center);
            r.Low=low;r.High=high;r.Author=PeerSample.AuthorKey("thomasahle");
            r.Issue=67942;r.Comment=7813369771L;r.Aggregate=true;r.Method="aggregate";return r;
        }
        public static IEnumerable<PeerSample> Read(){
            var report=Row("社区",17,"prolite",10080,1.53944,
                PeerSample.Project(281683+26769,32190773+329531,47560+1863,1.50211+.03733));
            // The same figures also appear in openai/codex #68526.
            report.Author=PeerSample.AuthorKey("stofancy");yield return report;
            var isolated=Row("Isomoes",15,"prolite",10080,2,PeerSample.Project(736133,24615733,140379,2));
            isolated.Isolated=true;yield return isolated;
            var prior=Row("10nx",13,"prolite",10080,41,PeerSample.Project(10740000,738090000,1620000,41));
            prior.Historical=true;yield return prior;
            var reddit=Row("Reddit",1,"prolite",10080,20,PeerSample.Project(3279264,266803304,636274,20));
            reddit.Historical=true;yield return reddit; // month known, day unavailable, archive only
            foreach(int minutes in new[]{300,10080}){
                double pct=minutes==300?142:23;
                var plus=Row("ModelDial",12,"plus",minutes,pct,22.73/8*1000000/pct);
                plus.Method="cost";plus.Historical=true;yield return plus;
            }
            // Verified complete run from 12/25. Cache entries for the same
            // source take precedence. In particular a quota-limited comments
            // request should not erase an already reviewed public result.
            var dec23=Row("GitHub",23,"prolite",10080,1.208,PeerSample.Project(188990,27810000,25308,1.208));
            dec23.Issue=69997;dec23.Comment=7990216778L;dec23.Method="prompt";
            dec23.Author="B23741F6919513F98306D765";yield return dec23;
            var dec16=Row("GitHub",16,"prolite",10080,50,PeerSample.Project(8462840,281195086,1305999,50));
            dec16.Issue=68496;dec16.Isolated=true;dec16.Author="BB27D902A61FDE618F039854";yield return dec16;
            var dec17=Row("GitHub",17,"plus",300,32,PeerSample.Project(144374,10020000,24929,32));
            dec17.Issue=68839;dec17.Author="B60B047BAEF1C9E7E8AB7AB3";yield return dec17;
            yield return Group("pro",2300000,3300000,2780000);
            yield return Group("promax",6000000,6700000,6350000);
        }
    }
}
