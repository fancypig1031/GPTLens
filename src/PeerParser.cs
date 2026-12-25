using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Lens {
    // Only accept all four counters from a single table and observation
    // column. Numbers from unrelated paragraphs must never be combined.
    internal static class PeerParser {
        static Match MatchText(string text,string pattern){
            return Regex.Match(text,pattern,RegexOptions.CultureInvariant|RegexOptions.IgnoreCase,TimeSpan.FromMilliseconds(80));
        }
        static bool Has(string text,string pattern){return MatchText(text,pattern).Success;}
        static double Number(string value,bool share){
            var m=MatchText(value,@"^(?<n>(?:[0-9]{1,3}(?:,[0-9]{3})+|[0-9]{1,12})(?:\.[0-9]{1,12})?)\s*(?<unit>k|m|b|million|%|pp)?$");
            if(!m.Success)return -1;
            double v;
            if(!Double.TryParse(m.Groups["n"].Value,NumberStyles.AllowThousands|NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture,out v))return -1;
            string unit=m.Groups["unit"].Value.ToLowerInvariant();
            if(share)return unit==""||unit=="%"||unit=="pp"?v:-1;
            if(unit=="pp"||unit=="%")return -1;
            v*=unit=="k"?1e3:unit=="m"||unit=="million"?1e6:unit=="b"?1e9:1;
            return v<=1e11&&v==Math.Round(v)?v:-1;
        }
        static string Plan(string s){
            var plans=new List<string>();
            if(Has(s,@"\b(?:chatgpt plus|plus (?:plan|subscriber|account)|plan[: =]+plus)\b"))plans.Add("plus");
            foreach(var amount in new[]{"100","200","500"}){
                string plan=amount=="100"?"prolite":amount=="200"?"pro":"promax";
                if(Has(s,@"\bpro[ \t(\-:]*\$?"+amount+@"\b|\$"+amount+@"(?:/month)?\s+pro\b")||
                    (amount!="200"&&Has(s,@"\b"+plan+@"\b")))plans.Add(plan);
            }
            return plans.Count==1?plans[0]:"";
        }
        static int FieldKind(string label){
            if(Has(label,@"^uncached (?:input|tokens)\b"))return 0;
            if(Has(label,@"^(?:cached input|cache reads?)\b"))return 1;
            if(Has(label,@"^(?:total )?output\b")&&!Has(label,@"excl|non.reason|ratio|cost|share"))return 2;
            if(Has(label,@"(?:weekly|5h|five.hour|5.hour)")&&Has(label,@"%|consum|used|usage|points|debit")&&
                    !Has(label,@"remaining|left|reset|estimate|projection"))return 3;
            return -1;
        }
        static int Period(string s){
            bool weekly=Has(s,@"\b(?:weekly|week|10080.min)"),shortWindow=Has(s,@"\b(?:5h|(?:5|five)[ -]hour)");
            return weekly==shortWindow?0:weekly?10080:300;
        }
        static double HeaderShare(string s){
            var m=MatchText(s,@"\bat (?:the (?:first )?)?([0-9]{1,3}(?:\.[0-9]+)?)\s*%\s*(?:weekly usage|observation|(?:of )?(?:the )?(?:week|5h|five.hour|5.hour))");
            return m.Success&&!Has(s,@"left|remaining")?Number(m.Groups[1].Value,true):-1;
        }
        static PeerSample Make(double[] n,string context,int period,string plan,int issue,long comment,
                string author,DateTime published,DateTime utcNow,string label){
            if(!PeerReport.Supported(plan,period)||n.Length!=4||n[0]<0||n[1]<0||n[2]<=0||n[3]<1||n[3]>100)return null;
            double full=PeerSample.Project(n[0],n[1],n[2],n[3]);
            bool exact=Has(context,@"\b(?:standard (?:speed|mode)|speed[: =]+standard|fast (?:mode )?(?:off|disabled))\b");
            bool isolated=Has(context,@"\b(?:codex (?:only|exclusively)|only (?:used )?codex|no other (?:activity|usage)|no (?:other )?chat(?:gpt)? (?:activity|usage|at all))\b");
            DateTime day=published.Date;
            var m=MatchText(label,@"\b20\d\d-\d\d-\d\d\b");
            DateTime measured=DateTime.MinValue;
            bool dated=m.Success&&DateTime.TryParseExact(m.Value,"yyyy-MM-dd",CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal|DateTimeStyles.AdjustToUniversal,out measured);
            if(dated){
                if(measured>published.Date.AddDays(1))return null;
                day=measured;
            }
            var r=new PeerSample{Plan=plan,Author=PeerSample.AuthorKey(author),Issue=issue,Comment=comment,
                Day=day,Minutes=period,Method=Has(label,@"per (?:user )?prompt")?"prompt":"tokens",
                Low=full,Value=full,High=full,Span=n[3],Standard=exact,Isolated=isolated};
            if(!dated||r.Method=="prompt")r.Standard=false;
            return r.Valid(utcNow)?r:null;
        }

        static PeerSample Table(List<string[]> rows,string body,string plan,int issue,long comment,
                string author,DateTime published,DateTime now){
            if(rows.Count<2)return null;
            var header=rows[0];int width=header.Length;
            if(width<2||width>16||rows.Any(r=>r.Length!=width))return null;
            var keys=header.Select(FieldKind).ToArray();
            if(Enumerable.Range(0,4).All(i=>keys.Count(k=>k==i)==1)){
                int period=Period(header[Array.IndexOf(keys,3)]);
                var row=rows.Last();
                if(Has(row[0],@"before|hypothetical|example|projected|estimate"))return null;
                var values=Enumerable.Range(0,4).Select(i=>Number(row[Array.IndexOf(keys,i)],i==3)).ToArray();
                return Make(values,body,period,plan,issue,comment,author,published,now,String.Join(" ",header)+" "+row[0]);
            }
            var data=rows.Skip(1).Where(x=>FieldKind(x[0])>=0).ToArray();
            if(Enumerable.Range(0,3).Any(i=>data.Count(x=>FieldKind(x[0])==i)!=1)||data.Length>4)return null;
            var fields=data.ToDictionary(x=>FieldKind(x[0]));
            int col=width-1;
            if(Has(header[col],@"^(?:change|ratio|delta|difference|Δ|% change)$"))col--;
            if(col<1||Has(header[col],@"before|estimate|projection|assumed|prior"))return null;
            var numbers=new[]{Number(fields[0][col],false),Number(fields[1][col],false),Number(fields[2][col],false),-1d};
            string shareField=fields.ContainsKey(3)?fields[3][0]:header[0];
            int window=Period(shareField);
            if(fields.ContainsKey(3)){
                int perPrompt=fields.Values.Count(r=>Has(r[0],@"per (?:user )?prompt"));
                if(perPrompt!=0&&perPrompt!=4)return null;
                if(!Has(fields[3][col],@"(?:%|pp)$")&&!Has(shareField,@"%|points"))return null;
                numbers[3]=Number(fields[3][col],true);
            }else{
                numbers[3]=HeaderShare(header[0]);
                if(window==0&&numbers[3]>=1)window=Period(body);
            }
            return Make(numbers,body,window,plan,issue,comment,author,published,now,shareField+" "+header[col]);
        }
        internal static PeerSample Parse(string raw,string login,int issue,long comment,DateTime published,DateTime utcNow){
            if(String.IsNullOrEmpty(raw)||raw.Length>65536||issue<=0||comment<0||
                !Has(login??"",@"\A[A-Za-z0-9-]{1,39}\z")||published.Date>utcNow.Date||
                published.Date<utcNow.Date.AddDays(-PeerReport.Retention))return null;
            try{
                var s=raw.Replace("\u0060","").Replace("**","").Replace("\r","").Trim();
                if(!Has(s,@"\bgpt[- ]6\.3[- ]astra\b")||!Has(s,@"\buncached\b")||
                    Has(s,@"\b(?:ultra[- ]?fast|priority (?:tier|speed)|fast (?:mode )?(?:on|enabled|speed)|(?:using|used|enabled) fast|mixed (?:speed|model)s?)\b"))return null;
                var plan=Plan(s);if(plan=="")return null;
                var rows=new List<string[]>();PeerSample result=null;
                foreach(string line in (s+"\n").Split('\n')){
                    string l=line.Trim();
                    if(l.Length<=768&&l.StartsWith("|")&&l.EndsWith("|")&&l.Length>=5){
                        var cells=l.Substring(1,l.Length-2).Split('|').Select(x=>x.Trim()).ToArray();
                        if(rows.Count<65&&cells.Length<=16&&cells.All(c=>c.Length<=180))rows.Add(cells);
                        else return null;
                    }else if(rows.Count>0){
                        var r=Table(rows,s,plan,issue,comment,login,published,utcNow);
                        if(r!=null){if(result!=null)return null;result=r;}
                        rows.Clear();
                    }
                }
                if(result!=null)return result;
                // A compact list with explicit adjacent figures and both edges.
                var list=MatchText(s,@"(?m)^[*-] (?:Approximately )?([0-9.,]+(?: million)?) cached input tokens\.?\n[*-] (?:Approximately )?([0-9.,]+(?: million)?) uncached input tokens\.?\n[*-] (?:Approximately )?([0-9.,]+(?: million)?) output tokens\.?\n[*-] (weekly|five.hour|5.hour) allowance consumption increased from (\d{1,2})% to (\d{1,2})%");
                if(!list.Success)return null;
                var g=list.Groups;
                return Make(new[]{Number(g[2].Value,false),Number(g[1].Value,false),Number(g[3].Value,false),
                    Number(g[6].Value,true)-Number(g[5].Value,true)},s,Period(g[4].Value),plan,issue,comment,login,published,utcNow,"");
            }catch(RegexMatchTimeoutException){return null;}
        }
    }
}
