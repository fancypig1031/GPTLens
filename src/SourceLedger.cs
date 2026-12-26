using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Lens {
    internal sealed class ExcerptPair {
        public string Source="",Claim="";
        internal MeasureFacts.FieldSet Page;
        internal bool LocalClause;
    }
    // Only final result fields of the local search tool are used.
    // No arguments, cookies, raw URLs or snippets enter stored reports.
    internal sealed class SourceLedger {
        static readonly Regex Result=LocalText.Re(@"(?m)^(?!L[0-9]+:)[^\r\n]{0,400}?\((?<url>https?://[^\s<>\r\n]{4,720})\)[ \t]*\r?\n[^\r\n]{0,96}\[wordlim:\s*\d+\][^\n]{0,360}");
        static readonly Regex ReplyLink=LocalText.Re(@"(?<!!)\[[^\[\]\r\n]{1,160}\]\(<?(?<url>https?://[^\s<>]{4,730}?)>?\)(?=[^a-z0-9/_?]|$)|(?:^|[ \t（<【])(?<url>https?://[^\s<>）】)\]，。；]{4,730})");
        static readonly Regex Page=LocalText.Re(@"(?m)^L[0-9]{1,7}:\s*");
        static readonly Regex Problem=LocalText.Re(@"(?:internal error|not accessible via|refused to open|failed to (?:fetch|load|open)|url .* is not safe|error fetching|no matching lines|no results found|cannot open|blocked by robots|access denied|could not open)");
        static readonly Regex Strip=LocalText.Re(@"(?s)\x60{3}.*?(?:\x60{3}|$)|~{3}.*?(?:~{3}|$)|(?m:^[ \t]*>[^\n]*)");
        static readonly Regex StripInline=LocalText.Re(@"!?\[[^\]\r\n]{0,170}\]\([^\r\n)]{1,750}\)|https?://[^\s，。；）]{1,700}|【[^】]{1,120}】|[*#\x60\[\]|]");
        static readonly Regex Tokens=LocalText.Re(@"[a-z][a-z0-9+_.-]{1,30}|[0-9]+(?:\.[0-9]+)?|[\u4e00-\u9fff]{2,}");
        static readonly Regex Split=LocalText.Re(@"[\r\n。；！？]+|(?<=[a-z0-9]\.)\s+(?=[A-Z])");
        static readonly Regex Viewed=LocalText.Re(@"(?:已|我|也|还|并|逐页|重新|实际|分别|都|做了|完成|已做|本地|渲染后|对照|用).{0,26}(?:看过|看了|核对|检查|查看|目视|复核|抽查|过了一遍|确认|验收|审阅|预览|做了视觉检查).{0,22}(?:渲染|截图|图片|预览|画面|视觉|页面|排版|样图|页|界面)|(?:截图|渲染图|预览图|图片|逐页|版式|视觉|排版|页面|画面|样图).{0,20}(?:核对过|看过|看了|查看了|检查了|检查过|复核过|逐页检查|做了检查|做过检查|做了复核|已检查|已核对|已复核)");
        static readonly Regex Negative=LocalText.Re(@"不会|未能|没有|并未|没看|未做|没做|未做过|不能|无法|尚未|未通过|还没|接下来|下一步|示例|举例|以后|可以|建议|如果|请你|请先|你可|需要|应该|计划|路径|将会|会做|[?？]|不代表");
        sealed class Row {internal string Host,Text;internal bool Full;internal MeasureFacts.FieldSet Fields;}
        readonly Dictionary<string,Row> entries=new Dictionary<string,Row>();
        readonly HashSet<string> views=new HashSet<string>();
        const int MaxSize=64000;
        int size;
        internal static string Key(string url,out string domain){
            domain="";
            Uri value;
            if(url.Length>730||!Uri.TryCreate(url,UriKind.Absolute,out value)||!String.IsNullOrEmpty(value.UserInfo)||
               !(value.Scheme=="https"||value.Scheme=="http")||value.HostNameType!=UriHostNameType.Dns||
               !value.Host.Contains(".")||url.Contains("\\")||url.Contains("\n"))return "";
            domain=Data.Hash(value.DnsSafeHost.ToLowerInvariant());
            // Preserve query and path case. Fragments are document anchors.
            string normalized=value.GetLeftPart(UriPartial.Path);
            var query=value.Query.TrimStart('?').Split('&').Where(v=>v!=""&&v!="utm_source=chatgpt.com").ToArray();
            return Data.Hash("source44|"+normalized+(query.Length==0?"":"?"+String.Join("&",query)));
        }
        internal void Observe(Dictionary<string,object> item,string root){
            try{
                if(item.Str("type")=="ImageView"){
                    string p=TaskProof.Normal(item.Str("path"));
                    if(!String.IsNullOrEmpty(root)&&item.Str("status")!="failed"&&item.Str("status")!="error"&&p.Length>=5&&p[1]==':'&&p[2]=='/'&&TaskProof.InProject(root,p)&&
                       Regex.IsMatch(p,@"\.(png|jpe?g|webp|bmp)$",RegexOptions.IgnoreCase)&&views.Count<96)
                        views.Add(Data.Hash(p.ToUpperInvariant()));
                    return;
                }
                var result=item.Obj("result");
                if(item.Str("type")!="McpToolCall"||item.Str("server")!="codex_apps"||
                    item.Str("tool")!="search_service.web_run"||item.Str("status")!="completed"||
                    result==null||!false.Equals(result.Get("isError")))return;
                var values=result.Get("content") as object[];
                if(values==null)return;
                foreach(var c in values.OfType<Dictionary<string,object>>().Take(48))
                    if(c.Str("type")=="text")Add(c.Str("text"));
            }catch(RegexMatchTimeoutException){}catch(UriFormatException){}catch(ArgumentException){}catch(OverflowException){}
        }
        void Add(string text){
            if(text.Length<24||text.Length>180000||!text.Contains("wordlim:"))return;
            var references=Result.Matches(text).Cast<Match>().Take(64).ToArray();
            for(int i=0;i<references.Length;i++){
                var match=references[i];
                int start=match.Index+match.Length;
                int stop=i+1==references.Length?text.Length:references[i+1].Index;
                var body=text.Substring(start,Math.Min(14000,stop-start)).Trim();
                if(Problem.IsMatch(match.Value)||Problem.IsMatch(LocalText.Cut(body,400)))continue;
                string host;
                string key=Key(match.Groups["url"].Value,out host);
                if(key==""||entries.Count>=192&&!entries.ContainsKey(key))continue;
                bool page=Page.IsMatch(body);
                Row prior;
                if(entries.TryGetValue(key,out prior)&&prior.Full&&!page)continue;
                if(prior!=null)size-=prior.Text.Length;
                string subset="";MeasureFacts.FieldSet fields=null;
                if(page&&size<MaxSize){
                    var lines=Page.Replace(body,"");
                    if(stop-start<=14000&&!Regex.IsMatch(lines,@"(?i)truncated|output cut|省略部分")&&lines.Any(Char.IsDigit))
                        fields=MeasureFacts.Extract(lines);
                    var samples=Split.Split(StripInline.Replace(lines," ")).Select(t=>t.Trim()).Where(t=>t.Length>=8&&t.Length<=200)
                        .Where(t=>!t.Contains("http")&&!t.Contains("Login")&&!t.StartsWith("Image:")).Take(50);
                    subset=LocalText.Cut(String.Join("\n",samples),Math.Min(MaxSize-size,3200));
                }
                size+=subset.Length;entries[key]=new Row{Full=page,Text=subset,Host=host,Fields=fields};
            }
        }
        static HashSet<string> Words(string line){
            var words=new HashSet<string>();
            foreach(Match hit in Tokens.Matches(line.ToLowerInvariant())){
                var w=hit.Value;
                if(w[0]>=0x4e00){
                    for(int j=1;j<w.Length;j++)words.Add(w.Substring(j-1,2));
                }else if(!Regex.IsMatch(w,@"^(to|the|is|of|and|you|for|or|that|an|in|on|as|at|it|with|from)$"))words.Add(w);
            }
            return words;
        }
        static ExcerptPair Candidate(string passage,string source){
            if(source==""||passage=="")return null;
            var lines=Split.Split(StripInline.Replace(passage," ")).Select(t=>t.Trim()).Where(t=>t.Length>=6&&t.Length<=180).Reverse().Take(3).ToArray();
            double best=0;ExcerptPair pair=null;
            var raw=source.Split('\n').Select(t=>new{S=t,Keys=Words(t)}).ToArray();
            string adjacent=Split.Split(StripInline.Replace(passage," ")).Select(t=>t.Trim()).LastOrDefault(t=>t!="")??"";
            foreach(string claim in lines){
                var terms=Words(claim);if(terms.Count<2)continue;
                foreach(var entry in raw){
                    int shared=terms.Count(entry.Keys.Contains);
                    if(shared<2||!terms.Any(w=>w.Length>=2&&entry.Keys.Contains(w)&&w.Any(Char.IsLetter)))continue;
                    double score=shared/Math.Sqrt((4.0+terms.Count)*(4+entry.Keys.Count));
                    if(score>best){best=score;pair=new ExcerptPair{Claim=claim,Source=entry.S,LocalClause=claim==adjacent};}
                }
            }
            return pair;
        }
        internal ExcerptPair[] Match(string answer,string prompt,Metrics stats){
            stats.CitedPages=stats.Citations=stats.Publishers=stats.PreviewRead=stats.PreviewFiles=0;
            if(answer.Length>24000||entries.Count==0&&views.Count==0)return null;
            try{
                string text=Strip.Replace(answer,"");
                if(views.Count>0){
                    bool says=Regex.Split(text,@"[。\n；！]").Take(160).Any(t=>t.Length<230&&!Negative.IsMatch(t)&&Viewed.IsMatch(t));
                    stats.PreviewFiles=TaskProof.ViewedPaths(views,text);
                    if(says||stats.PreviewFiles>0)stats.PreviewRead=views.Count;
                }
                if(entries.Count==0)return null;
                var matched=new HashSet<string>();var domains=new HashSet<string>();var list=new List<ExcerptPair>();
                int i=0;
                foreach(Match m in ReplyLink.Matches(text).Cast<Match>().Take(64)){
                    string host;var url=m.Groups["url"].Value.TrimEnd('.',',',';');
                    string key=Key(url,out host);Row hit;
                    if(!entries.TryGetValue(key,out hit)||prompt.Contains(url)||!matched.Add(key))continue;
                    domains.Add(hit.Host);
                    if(hit.Full)stats.CitedPages++;
                    if(list.Count>=2||hit.Text==""||i++>=8)continue;
                    int pos=Math.Max(0,m.Index-290);
                    var pair=Candidate(text.Substring(pos,m.Index-pos),hit.Text);
                    if(pair!=null){pair.Page=hit.Fields;list.Add(pair);}
                }
                stats.Citations=matched.Count;stats.Publishers=domains.Count;
                return list.Count==0?null:list.ToArray();
            }catch(RegexMatchTimeoutException){}catch(ArgumentException){}catch(UriFormatException){}
            stats.CitedPages=stats.Citations=stats.Publishers=stats.PreviewRead=stats.PreviewFiles=0;
            return null;
        }
    }
}
