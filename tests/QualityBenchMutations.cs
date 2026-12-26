using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Lens {
#if !V43
    internal sealed partial class TurnReader {
        // Optional benchmark only. The partial call is erased in a normal build.
        partial void CheckReplacements(SourceLedger ledger,DateTime at){
            if(!QualityBench.Mutations||at.ToUniversalTime()>=QualityBench.Cutoff||stats.Citations==0)return;
            string text=QualityBench.ReplaceHosts(reply);
            var altered=new Metrics();
            ledger.Match(text,prompt!=""?prompt:ambiguousInput?"":inputText,altered);
            QualityBench.CiteChanged[session+"/"+turn]=altered.Citations==0;
        }
    }
#endif
    internal static partial class QualityBench {
        internal static bool Mutations;
        internal static DateTime Cutoff;
        internal static readonly Dictionary<string,bool> CiteChanged=new Dictionary<string,bool>();
        static readonly Dictionary<string,Probe> probes=new Dictionary<string,Probe>();
        static readonly Regex UrlAuthority=new Regex(@"(?i)\b(https?://)[a-z0-9.-]+(:[0-9]{1,5})?");
        static readonly Regex PathSwap=new Regex(@"(?i)(\]\((?:<(?:[a-z]:[/\\]|file:///|/)[^<>?#\r\n]{1,565}?|(?:[a-z]:[/\\]|file:///|/)[^<>?#()\r\n]{1,565}?))(\.[a-z0-9]{1,12})(>?(?:#L?[0-9]+(?:-L?[0-9]+)?|:[0-9]+)?)(?=\))");
        static readonly Regex Numbers=new Regex(@"(?<![-0-9.,:/])([0-9]{1,6})(?![\d.,:/])");
        static readonly Regex Tokens=new Regex(@"(?<![-0-9.,:/])([1-9][0-9]{0,5})\s*(条|次|件|人|页|分钟|秒|项|台|组|张|天|元|行)(?![以前后中下上内外左右约])");
        internal static string ReplaceHosts(string text){var changed=UrlAuthority.Replace(text,m=>m.Groups[1].Value+"missing-44.invalid"+m.Groups[2].Value);
            if(changed==text||UrlAuthority.Matches(text).Count!=UrlAuthority.Matches(changed).Count||
                UrlAuthority.Replace(text,"")!=UrlAuthority.Replace(changed,""))throw new InvalidDataException("URL mutation");
            return changed;}
        sealed class Probe {
            internal bool? File=null,Link=null,Math=null;
            internal string Amount="";
        }
        static string AddOne(Match match){
            return (1+Int32.Parse(match.Value,CultureInfo.InvariantCulture)).ToString(CultureInfo.InvariantCulture);
        }
        static string Swap(string answer,bool type){
            const string marker="__no_such_artifact_44__";
            string alt=PathSwap.Replace(answer,m=>m.Groups[1].Value+(type?
                (m.Groups[2].Value==".bin"?".csv":".bin"):marker+m.Groups[2].Value)+m.Groups[3].Value);
            if(alt==answer){
                Console.WriteLine(type?"No type mutation":"No path mutation");
                throw new InvalidDataException("Path mutation");
            }
            if(PathSwap.Matches(answer).Count!=PathSwap.Matches(alt).Count||
                !type&&alt.Replace(marker,"")!=answer||
                type&&PathSwap.Replace(answer,m=>m.Groups[1].Value+m.Groups[3].Value)!=
                      PathSwap.Replace(alt,m=>m.Groups[1].Value+m.Groups[3].Value))
                throw new InvalidDataException("Path mutation");
            return alt;
        }
        static void CheckNegative(Report r,Observation o){
            if(!Mutations||o.Answer.Length>32000)return;
            var p=new Probe();probes[r.Id]=p;
            var a=o.Answer;
            var qty=Tokens.Match(a);
            if(qty.Success)p.Amount=qty.Value.Replace(" ","");
#if !V43
            var f=r.Stats;var c=f.Checks;
            if(f.Written>0){
                var wrong=Swap(a,false);
                p.File=wrong!=a&&DeliveryMetadata.Inspect(o,wrong)==0;
            }
            if(c!=null&&c.Checked[AnswerChecks.Link]>0&&c.Errors[AnswerChecks.Link]==0){
                var wrong=Swap(a,true);
                var b=new CheckBag();
                ReplyLinks.Assess(o.Prompt,wrong,new Metrics(),b);
                p.Link=b.Row.Errors[AnswerChecks.Link]>0;
            }
            if(f.Facts!=null&&f.Facts.Count>0&&f.Facts.Failed==0||c!=null&&c.Checked[AnswerChecks.Calculation]+c.Checked[AnswerChecks.Material]>0&&c.Failed==0){
                // Distort the displayed integers in place. This is a
                // sensitivity test, not a labeled assertion of wrongness.
                var wrong=Numbers.Replace(a,AddOne);
                if(wrong!=a){
                    var edited=LocalText.Inspect(o.Prompt,wrong);
                    var b=CheckBag.Inspect(new Metrics{Facts=edited},o.Prompt,wrong,false,false);
                    p.Math=edited!=null&&edited.Failed>0||b!=null&&b.Failed>0;
                }
            }
#endif
        }
        static string Hits(IEnumerable<bool?> counts){
            var v=counts.Where(i=>i.HasValue).ToArray();
            return v.Count(i=>i.Value)+"/"+v.Length;
        }
        static void MutateReport(Row[] rows){
            if(!Mutations)return;
            var tested=rows.Where(t=>probes.ContainsKey(t.R.Id)).Select(t=>probes[t.R.Id]).ToArray();
#if !V43
            Console.WriteLine("Changed originals: lostCitation="+Hits(rows.Where(t=>CiteChanged.ContainsKey(t.R.Id)).Select(t=>(bool?)CiteChanged[t.R.Id]))+
                " lostWrite="+Hits(tested.Select(p=>p.File))+" labelConflict="+Hits(tested.Select(p=>p.Link))+" numericSensitivity="+Hits(tested.Select(p=>p.Math)));
#endif
            // Preserve only the quantity and unit in memory. These new paired
            // tasks are synthetic, not judgments about the original replies.
            var values=tested.Where(t=>t.Amount!="").Select(t=>t.Amount).Distinct().Take(80).ToArray();
            var trials=new List<Trial>();
            foreach(string amount in values){
                string other=Numbers.Replace(amount,AddOne);
                if(other==amount)continue;
                string label="本次记录的样本量";
                trials.Add(new Trial("derived",label+"为"+amount+"。请简要汇报。",label+"是"+amount+"。",label+"是"+other+"。"));
            }
            if(trials.Count>0)Cases("syntheticHistoryQuantity",trials,null,false);
            probes.Clear();CiteChanged.Clear();
        }
    }
}
