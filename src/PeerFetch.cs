using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace Lens {
    internal sealed class PeerFetch {
        public readonly List<PeerSample> Found=new List<PeerSample>();
        public int Documents,Requests;
        public bool Incomplete,Failed;
        public DateTime Retry;
        internal static DateTime NextAllowed(string wait,string reset,DateTime now){
            long seconds;DateTime until=DateTime.MinValue;
            if(Int64.TryParse(reset,NumberStyles.None,CultureInfo.InvariantCulture,out seconds)&&seconds>0&&seconds<=253402300700L)
                until=new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc).AddSeconds(seconds);
            if(Int64.TryParse(wait,NumberStyles.None,CultureInfo.InvariantCulture,out seconds)&&seconds>0&&seconds<31536000)
                until=new[]{until,now.AddSeconds(seconds)}.Max();
            else{
                DateTime header;
                if(DateTime.TryParseExact(wait,"r",CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal|DateTimeStyles.AdjustToUniversal,out header)&&header>until)
                    until=header;
            }
            return until>now?until.AddSeconds(30):now.AddHours(2);
        }
        bool Limit(WebException error,DateTime now){
            Incomplete=true;
            using(var response=error.Response as HttpWebResponse){
                if(response==null)return true;
                int status=(int)response.StatusCode;
                if(status==403||status==429){
                    Retry=NextAllowed(response.Headers["Retry-After"],response.Headers["X-RateLimit-Reset"],now);
                    return true;
                }
                return status!=404&&status!=410;
            }
        }
        const int MaxBytes=1800000;
        static string Read(string url,CancellationToken cancel){
            if(!url.StartsWith("https://api.github.com/",StringComparison.Ordinal))throw new InvalidDataException();
            cancel.ThrowIfCancellationRequested();
            // The standalone .NET 4 compiler can opt the process into legacy
            // protocol defaults. Preserve system defaults and newer TLS.
            if((int)ServicePointManager.SecurityProtocol!=0&&((int)ServicePointManager.SecurityProtocol&0x3c00)==0)
                ServicePointManager.SecurityProtocol=(SecurityProtocolType)3072;
            var request=(HttpWebRequest)WebRequest.Create(url);
            request.AllowAutoRedirect=false;request.UseDefaultCredentials=false;
            request.UserAgent="GPTLens-public-samples/4.4";
            request.Accept="application/vnd.github+json";
            request.AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate;
            request.Timeout=10000;request.ReadWriteTimeout=9000;
            using(cancel.Register(request.Abort))
            using(var response=(HttpWebResponse)request.GetResponse()){
                if(response.StatusCode!=HttpStatusCode.OK||response.ContentLength>MaxBytes||
                    !response.ContentType.StartsWith("application/json",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException();
                using(var input=response.GetResponseStream())
                using(var body=new MemoryStream()){
                    int read;var bytes=new byte[16384];
                    while((read=input.Read(bytes,0,bytes.Length))>0){
                        cancel.ThrowIfCancellationRequested();
                        if(body.Length+read>MaxBytes)throw new InvalidDataException();
                        body.Write(bytes,0,read);
                    }
                    return Encoding.UTF8.GetString(body.GetBuffer(),0,(int)body.Length);
                }
            }
        }
        object[] Get(string path,bool array,CancellationToken cancel,Func<string,CancellationToken,string> transport){
            cancel.ThrowIfCancellationRequested();
            Requests++;
            string json=transport("https://api.github.com/"+path,cancel);
            if(String.IsNullOrWhiteSpace(json)||json.Length>MaxBytes)throw new InvalidDataException();
            var doc=Data.Parse(array?"{\"items\":"+json+"}":json);
            var items=doc.Get("items") as object[];
            if(items==null||items.Length>60||!array&&(!(doc.Get("total_count") is int)||!(doc.Get("incomplete_results") is bool)))
                throw new InvalidDataException();
            if(!array&&(bool)doc.Get("incomplete_results"))Incomplete=true;
            return items;
        }
        static string Search(string field,DateTime date,string terms){
            string query="repo:openai/codex is:issue in:"+field+" "+terms+" created:>="+date.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
            return "search/issues?q="+Uri.EscapeDataString(query)+"&sort=updated&order=desc&per_page=40";
        }
        void Process(Dictionary<string,object> post,int id,bool comment,DateTime now){
            string match="https://api.github.com/repos/openai/codex/issues/"+id;
            if(comment?post.Str("issue_url")!=match:post.Str("url")!=match||post.Get("pull_request")!=null)return;
            var user=post.Obj("user");
            DateTime date;
            if(user.Str("type")!="User"||!DateTime.TryParse(post.Str("created_at"),CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal|DateTimeStyles.AdjustToUniversal,out date))return;
            long cid=comment?Metrics.Num(post,"id"):0;
            if(comment&&cid<=0)return;
            Documents++;
            var sample=PeerParser.Parse(post.Str("body"),user.Str("login"),id,cid,date,now);
            if(sample!=null)Found.Add(sample);
        }
        public static PeerFetch Run(DateTime now,CancellationToken cancel,Func<string,CancellationToken,string> transport=null){
            var f=new PeerFetch();
            var get=transport??Read;
            var from=now.Date.AddDays(-30);
            // Identical public searches on every machine. Nothing from a
            // session, plan, workspace or local log forms part of the URL.
            try{
                foreach(var row in f.Get(Search("body",from,"\"6.3\" \"weekly\" \"uncached\""),false,cancel,get)
                            .OfType<Dictionary<string,object>>()){
                    long number=Metrics.Num(row,"number");
                    if(number>0&&number<=Int32.MaxValue)f.Process(row,(int)number,false,now);
                }
            }catch(WebException ex){cancel.ThrowIfCancellationRequested();f.Limit(ex,now);f.Failed=true;return f;}
            try{
                // Check the core bucket before requesting issue comments. The
                // search endpoint has its own independent rate limit.
                f.Requests++;
                var limits=Data.Parse(get("https://api.github.com/rate_limit",cancel)).Obj("resources").Obj("core");
                if(Metrics.Num(limits,"remaining")==0){
                    f.Retry=NextAllowed(null,Metrics.Num(limits,"reset").ToString(CultureInfo.InvariantCulture),now);
                    f.Incomplete=true;return f;
                }
                var candidates=f.Get(Search("comments",from,"\"6.3\" \"weekly\" \"uncached\""),false,cancel,get)
                    .OfType<Dictionary<string,object>>().Where(x=>x.Str("repository_url")=="https://api.github.com/repos/openai/codex"&&
                        Metrics.Num(x,"comments")>0&&x.Get("pull_request")==null)
                    .Select(x=>Metrics.Num(x,"number")).Where(n=>n>0&&n<=Int32.MaxValue).Distinct().Take(8).ToList();
                foreach(int id in candidates.Select(x=>(int)x)){
                    try{
                        string path="repos/openai/codex/issues/"+id+"/comments?per_page=50";
                        foreach(var row in f.Get(path,true,cancel,get).OfType<Dictionary<string,object>>())
                            f.Process(row,id,true,now);
                    }catch(WebException ex){cancel.ThrowIfCancellationRequested();if(f.Limit(ex,now))break;}
                    catch(InvalidDataException){f.Incomplete=true;}
                }
            }catch(WebException ex){cancel.ThrowIfCancellationRequested();f.Limit(ex,now);}
            catch(InvalidDataException){f.Incomplete=true;}
            cancel.ThrowIfCancellationRequested();
            return f;
        }
    }

    internal sealed class PeerCache {
        public DateTime LastTry,LastSuccess,Retry;
        public bool Partial,Failed,Disabled,StorageError;
        bool migrated;
        public int Checked;
        public PeerSample[] Saved=new PeerSample[0];
        readonly string file;
        public PeerCache(string path,DateTime now){
            file=path;
            if(path==null||!File.Exists(path))return;
            try{
                if(new FileInfo(file).Length>262144)throw new InvalidDataException();
                var doc=Data.Parse(File.ReadAllText(file,Encoding.UTF8));
                bool legacy=doc.Str("format")=="quota-peers-1";
                if(!legacy&&doc.Str("format")!="quota-peers-2")throw new InvalidDataException();
                Disabled=doc.Get("disabled") is bool&&(bool)doc["disabled"];
                LastTry=ReadUtc(doc,"attempt",now);
                LastSuccess=ReadUtc(doc,"success",now);
                Retry=ReadUtc(doc,"retry",now.AddDays(30));
                Checked=(int)Metrics.Num(doc,"count");
                Failed=LastTry>LastSuccess;
                Partial=(bool)doc.Get("partial");
                migrated=legacy&&Partial;
                var list=new List<PeerSample>();
                foreach(var obj in (doc.Get("rows") as object[]).Take(256).OfType<Dictionary<string,object>>()){
                    var s=new PeerSample{Issue=checked((int)Metrics.Num(obj,"issue")),Comment=Metrics.Num(obj,"comment"),
                        Plan=obj.Str("plan"),Minutes=checked((int)Metrics.Num(obj,"minutes")),Method=obj.Str("method"),
                        Author=obj.Str("author"),Day=ReadUtc(obj,"day",now),Span=Convert.ToDouble(obj.Get("span"),CultureInfo.InvariantCulture),
                        Value=Convert.ToDouble(obj.Get("value"),CultureInfo.InvariantCulture),Standard=(bool)obj.Get("standard"),Isolated=(bool)obj.Get("isolated")};
                    if(legacy)s.Value/=100;
                    s.Low=s.High=s.Value;
                    if(s.Valid(now))list.Add(s);
                }
                Saved=list.ToArray();
            }catch{StorageError=true;Disabled=true;}
        }
        static DateTime ReadUtc(Dictionary<string,object> doc,string key,DateTime now){
            long ticks;
            if(!Int64.TryParse(doc.Str(key),NumberStyles.None,CultureInfo.InvariantCulture,out ticks)||
                ticks<0||ticks>now.AddMinutes(5).Ticks)return DateTime.MinValue;
            return new DateTime(ticks,DateTimeKind.Utc);
        }
        public void Save(){
            if(file==null)return;
            try{
                var doc=new {format="quota-peers-2",disabled=Disabled,attempt=LastTry.Ticks.ToString(CultureInfo.InvariantCulture),
                    success=LastSuccess.Ticks.ToString(CultureInfo.InvariantCulture),count=Checked,partial=Partial,
                    retry=Retry.Ticks.ToString(CultureInfo.InvariantCulture),
                    rows=Saved.Select(x=>new{issue=x.Issue,comment=x.Comment,plan=x.Plan,minutes=x.Minutes,method=x.Method,
                    author=x.Author,day=x.Day.Ticks.ToString(CultureInfo.InvariantCulture),value=x.Value,span=x.Span,
                    standard=x.Standard,isolated=x.Isolated}).ToArray()};
                string json=new JavaScriptSerializer().Serialize(doc);
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                File.WriteAllText(file+".tmp",json,new UTF8Encoding(false));
                if(File.Exists(file))File.Replace(file+".tmp",file,null,true);else File.Move(file+".tmp",file);
                StorageError=false;
            }catch{StorageError=true;}
        }
        public bool Due(DateTime now,bool manual){
            if(!manual&&Disabled||now<Retry)return false;
            return (now-LastTry).TotalMinutes>=(manual||migrated||Retry!=DateTime.MinValue?1:Failed?120:Partial?360:1440);
        }
        public void Finish(PeerFetch result,DateTime now){
            migrated=false;LastTry=now;Failed=result==null||result.Failed;Retry=result==null?DateTime.MinValue:result.Retry;
            if(!Failed){
                LastSuccess=now;Checked=result.Documents;Partial=result.Incomplete;
                Saved=result.Found.Concat(Saved).Where(x=>x.Valid(now)&&x.Seed=="")
                    .GroupBy(x=>new{x.Issue,x.Comment,x.Plan,x.Minutes}).Select(g=>g.First())
                    .OrderByDescending(x=>x.Day).Take(256).ToArray();
            }
            Save();
        }
        public PeerReport For(string plan,int minutes,DateTime now){
            var r=PeerReport.Build(Saved.Concat(PeerSeeds.Read()),plan,minutes,now);
            if(r!=null&&(Failed||Partial||now-LastSuccess>TimeSpan.FromDays(2)))r.Reliable=r.Falling=false;
            return r;
        }
    }
}
