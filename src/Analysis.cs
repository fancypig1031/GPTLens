using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Web.Script.Serialization;

namespace Lens {
    internal static class Data {
        public static Dictionary<string,object> Parse(string s) {
            try { return new JavaScriptSerializer { MaxJsonLength=2097152, RecursionLimit=50 }.DeserializeObject(s) as Dictionary<string,object>; }
            catch { return null; }
        }
        public static object Get(this Dictionary<string,object> obj, string key) {
            object v; return obj!=null && obj.TryGetValue(key,out v) ? v : null;
        }
        public static string Str(this Dictionary<string,object> obj,string key) { return obj.Get(key) as string ?? ""; }
        public static Dictionary<string,object> Obj(this Dictionary<string,object> obj,string key) { return obj.Get(key) as Dictionary<string,object>; }
        public static string Hash(string s) {
            using(var h=SHA256.Create()) return BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(s)),0,12).Replace("-","");
        }
        public static string CleanModel(string s) {
            s=(s??"").Trim();
            if(!Regex.IsMatch(s,@"^(?:gpt[- ]?\d|chatgpt[- ]?\d|o\d|codex(?:$|[- ])|auto$)[a-zA-Z0-9 ._()\-]{0,65}$",RegexOptions.IgnoreCase))return "";
            return s;
        }
        public static string Annotation(string s) {
            if(String.IsNullOrEmpty(s)||s.Length>115)return "";
            var m=Regex.Match(s.Trim(), @"^(?:(?:Used|Model used|Answered (?:by|with)|Generated (?:by|with))[\s:：]+|(?:本次(?:回答|回复|回覆)?|此(?:回答|回复|回覆))?(?:已?使用了?|由)[\s:：]*)(.{2,70}?)(?:\s*(?:回答|回复|回覆|生成))?[。.]?$",RegexOptions.IgnoreCase);
            return m.Success?CleanModel(m.Groups[1].Value):"";
        }
        public static string Key(string model) { return Regex.Replace(model.ToLowerInvariant(),@"[\s_-]",""); }
    }

    internal class Observation {
        public Identity Identity=new Identity();
        public string TraceKey="";
        public Metrics Stats=new Metrics();
        public string Source="", Id="", Thread="", Project="", Model="", Selection="", Evidence="", Prompt="", Answer="", Note="";
        public DateTime At=DateTime.Now;
        public DateTime Pulse;
        public bool Fallback, Partial, Live, FreshMessage, FlatText;
        internal string ProjectRoot="";
        internal ExcerptPair[] Cited;
        internal DateTime Started;
        internal bool ProjectTimes;
        public int Strength; // 0 unknown, 1 selection or turn config, 2 per-message metadata, 3 explicit annotation
    }
    internal class Report {
        internal string LocalStamp="",WebLink="";
        public bool Restored,MetadataOnly;
        public RequestRecord Requests;
        public string RequestKey="";
        public string ProgressModel="";
        public int ProgressMessages;
        public bool HasRequest {get{return Requests!=null&&Requests.Completed>0;}}
        public bool SomeRequests {get{return HasRequest&&Stats.Calls>Requests.Completed;}}
        public bool Mixed {get{return HasRequest&&Requests.Models.Length>1;}}
        public bool RequestDiff {get{return HasRequest&&!Mixed&&Identity.Best!=null&&Data.Key(Requests.Single)!=Data.Key(Identity.Best.Value);}}
        public string LiveStatus {get{
            if(!Live)return "";
            var route=Identity.RouteKind;
            if(Requests==null)return ProgressModel!=""?"已读取过程事件，等待最终消息":route;
            var text=HasRequest?"已接收 "+Requests.Completed+" 次成功调用":"已收到回调，暂无成功调用";
            if(route!="")return text+"  ·  "+route;
            return Mixed?text+"  ·  多个型号":text;
        }}
        public string Badge {get{
            if(Live)return "等待完成";
            if(Partial)return "未完成";
            if(Identity.Conflict)return "型号冲突";
            if(Identity.ResponseField)return "响应型号";
            if(Identity.Best!=null&&Identity.Best.Channel=="label")return "使用标记";
            if(Identity.To!="")return "路由终点";
            if(Identity.ExactTrace)return "事件匹配";
            if(Identity.Best!=null)return "页面标记";
            if(Mixed)return "多个请求型号";
            if(HasRequest)return SomeRequests?"部分请求有记录":"请求型号";
            if(Identity.Model(Selection)!="")return "仅有配置";
            return "型号未公开";
        }}
        public string Comparison {get{
            if(Live||Partial)return "";
            if(Identity.RouteKind!="")return Identity.RouteKind;
            if(RequestDiff)return "请求和回复有差异";
            if(Mixed)return Identity.Best!=null?"多个成功请求型号":"";
            if(Identity.Conflict)return "需核对来源";
            if(HasRequest&&Identity.Best!=null)return SomeRequests?"部分调用与标记相符":"与已记录调用相符";
            string before=Identity.Requested!=""?Identity.Requested:Identity.Model(Selection);
            if(before==""||(Identity.Best==null&&!HasRequest))return "";
            return Data.Key(before)==Data.Key(ModelText)?"与"+(Identity.Requested!=""?"请求":"配置")+"相符":"与"+(Identity.Requested!=""?"请求":"配置")+"不同";
        }}
        public Report Copy(){
            var copy=(Report)MemberwiseClone();copy.Identity=Identity.Copy();copy.Stats=Stats.Copy();copy.Result=new Decision();return copy;
        }
        public Identity Identity;
        public string TraceKey="";
        public int IdentityScore {get{
            int score=Identity.Score(Selection);
            if(score==0||!HasRequest)return score;
            // Calls and final events can originate from the same client.
            // Agreement does not confer another independent vote. Conflicts
            // reduce support for attributing this message to one model.
            bool includes=Requests.Models.Any(m=>Data.Key(m)==Data.Key(Model));
            double share=1.0/Requests.Models.Length;
            double coverage=Stats.Calls>0?Math.Min(1,Requests.Completed/(double)Stats.Calls):1;
            double mismatch=1-(includes?share:0);
            return (int)Math.Round(score*(1-.32*coverage*mismatch));
        }}
        public Report WithEvent(string value){
            var updated=(Report)MemberwiseClone();
            updated.Identity=Identity.Copy();updated.Identity.Add("event","最终消息事件 model",value,Identity.EventRank);
            updated.Identity.Resolve(updated);updated.Result=new Decision();
            return updated;
        }
        public Metrics Stats;
        public bool FormatOnly;
        public Decision Result=new Decision();
        public string Id,Thread,Source,Model,Selection,Evidence,Detail,Status,Note;
        public string Project="";
        // Archive keys are opaque so that replayed reports can be joined to
        // saved summaries without writing raw source, thread or reply IDs.
        internal string SavedSession="",SavedRecord="",SavedReason=null;
        public string SessionKey {get{return SavedSession!=""?SavedSession:Data.Hash("session|"+Source+"\u001f"+(String.IsNullOrEmpty(Thread)?Id:Thread));}}
        public string RecordKey {get{return SavedRecord!=""?SavedRecord:Data.Hash("reply|"+Source+"\u001f"+Id);}}
        internal void IndexKeys(){
            SavedSession=SavedRecord="";
            SavedSession=SessionKey;SavedRecord=RecordKey;
        }
        public DateTime Activity {get{
            var active=Live&&Pulse>At?Pulse:At;
            return Live&&Requests!=null&&Requests.Time>active.ToUniversalTime().Ticks&&Requests.Time<=DateTime.MaxValue.Ticks
                ?new DateTime(Requests.Time,DateTimeKind.Utc).ToLocalTime():active;
        }}
        public string BeforeCompare;
        public DateTime At,Pulse;
        public int Strength,Fail,Pass,TestScore=-1;
        public bool Live,Fallback,Partial;
        public string Confidence { get { return IdentityScore==0?"未确认":IdentityScore+"/100"; } }
        public string ModelText { get {return Model!=""?Model:HasRequest&&!Mixed?Requests.Single:Selection!=""?Selection:"模型未知";} }
        public string Caption { get {
            if(Identity.Best!=null)return Identity.Best.Channel=="event"?"事件模型":Identity.Best.Channel=="route"?"路由终点":
                Identity.Best.Channel=="response"?"响应型号":Identity.Best.Channel=="label"?"使用标记":"页面型号";
            return HasRequest&&!Mixed?"成功请求":Selection!=""?"配置型号":"回复型号";
        } }
        public string Severity {get{return Fail>0||Fallback||Status=="疑似降档"||Status=="疑似重复"||Status=="异常中断"?"alert":Pass>0&&!Partial?"ok":"neutral";}}
    }
    internal static class Analysis {
        static bool SmallerVariant(string before,string after){
            var family=Regex.Match(before.ToLowerInvariant().Replace("chatgpt","gpt"),@"^(gpt[- ]?\d+(?:\.\d+)?|o\d+)(?:[ -](?:thinking|pro|instant))?$");
            var variant=Regex.Match(after.ToLowerInvariant(),@"^(gpt[- ]?\d+(?:\.\d+)?|o\d+)[ -](?:mini|nano)(?:$|[ -])");
            return family.Success&&variant.Success&&Data.Key(family.Groups[1].Value)==Data.Key(variant.Groups[1].Value);
        }
        public static void Compare(Report current,Report previous){
            if(current.BeforeCompare!=null){
                current.Status=current.BeforeCompare;current.BeforeCompare=null;
                current.Detail=current.Detail.Substring(current.Detail.IndexOf('\n')+1);
            }
            if(current.Live||current.Strength<2||current.Fallback||current.Detail.StartsWith("疑似降档"))return;
            string before=current.Identity.From!=""?current.Identity.From:current.Identity.Requested!=""?current.Identity.Requested:current.Selection;
            if(!SmallerVariant(before,current.Model)){
                if(previous==null||previous.Strength<2||previous.Thread!=current.Thread||previous.Source!=current.Source||
                   !SmallerVariant(previous.Model,current.Model))return;
                before=previous.Model;
            }
            current.BeforeCompare=current.Status??"";
            current.Detail="疑似降档：从 "+before+" 到轻量型号。可能为主动切换或自动路由，无法证明能力下降。\n"+current.Detail;
            if(current.TestScore<0&&current.Fail==0)current.Status="疑似降档";
        }
        public static string Trend(IEnumerable<Report> reports) {
            var scores=reports.Where(x=>x.TestScore>=0).Take(6).Select(x=>x.TestScore).ToArray();
            if(scores.Length<6)return "";
            int recent=scores.Take(3).Sum(),prior=scores.Skip(3).Sum();
            return "近 3 次自测 "+recent+"/15，前 3 次 "+prior+"/15。"+(prior-recent>=3?"成绩下降，建议再测。":"仅反映这些题的表现。");
        }
        static readonly Regex Bench = new Regex(@"\[Lens-(?:B-)?([0-9]{3})-([0-9]{2})-([0-9]{2})\]");
        static bool variant;
        public static string Challenge() {
            var r=new Random();
            int a=r.Next(120,990),b=r.Next(12,98),c=r.Next(11,92);
            variant=!variant;
            if(variant)return String.Format("[Lens-B-{0}-{1}-{2}] 独立完成以下四项。只输出一个 JSON 对象，不要代码块或说明。键 a 为 ({0}+{1}×{2}) 除以 97 的非负整数余数，键 b 为字符串「{0}{1}{2}」从左往右第 1、3、5、7 位拼成的字符串，键 c 为 [{1},{2},{0},{1}] 去重并按降序排列后的整数数组，键 d 为整数：若 {0} 能被 3 整除就取 {0}−{1}，否则取 {0}+{2}。只用 a、b、c、d 这四个键。",a,b,c);
            return String.Format("[Lens-{0}-{1}-{2}] 独立完成以下四项。只输出一个 JSON 对象，不要代码块或说明。键 a 为 {0}×{1}−{2} 的整数结果，键 b 为字符串「{0}{1}{2}」逐位反转后的字符串（保留前导零），键 c 为 [{2},{0},{1}] 升序排列后的整数数组，键 d 为大于 {0} 且能被 7 整除的最小整数。只用 a、b、c、d 这四个键。",a,b,c);
        }
        static bool Number(object obj,int n) { return obj is int && (int)obj==n; }
        static void Test(Report r,Match m,string answer,List<string> notes) {
            int a=int.Parse(m.Groups[1].Value),b=int.Parse(m.Groups[2].Value),c=int.Parse(m.Groups[3].Value);
            bool alt=m.Value.StartsWith("[Lens-B-");
            r.Stats.Rule=alt?"B":"A";
            string digits=m.Groups[1].Value+m.Groups[2].Value+m.Groups[3].Value;
            string rev=new string(alt?digits.Where((v,i)=>i%2==0).ToArray():digits.Reverse().ToArray());
            var obj=Data.Parse(answer);
            int[] sorted=alt?new[]{a,b,c}.Distinct().OrderByDescending(n=>n).ToArray():new[]{a,b,c}.OrderBy(n=>n).ToArray();
            var arr=obj.Get("c") as object[];
            var tests=new[]{
                obj!=null && obj.Count==4 && new[]{"a","b","c","d"}.All(obj.ContainsKey),
                Number(obj.Get("a"),alt?(a+b*c)%97:a*b-c),obj.Str("b")==rev,
                arr!=null && arr.Length==sorted.Length && Enumerable.Range(0,sorted.Length).All(i=>Number(arr[i],sorted[i])),
                Number(obj.Get("d"),alt?(a%3==0?a-b:a+c):(a/7+1)*7)};
            var names=alt?new[]{"格式","余数","取位","去重","条件"}:new[]{"格式","乘减","反转","排序","整除"};
            if(obj==null){r.FormatOnly=true;r.TestScore=0;r.Fail=1;notes.Add("未读到独立 JSON 对象，无法对答案内容评分。");return;}
            r.TestScore=tests.Count(t=>t);r.Pass=r.TestScore;r.Fail=5-r.Pass;
            notes.Add("本地校验 "+r.Pass+"/5  ·  "+String.Join("  ",tests.Select((v,i)=>names[i]+(v?"✓":"×"))));
        }
        public static Report Evaluate(Observation o) {
            var r=new Report{Stats=o.Stats.Copy(),Source=o.Source,Id=o.Id,Thread=o.Thread,At=o.At,Pulse=o.Pulse,Model=Data.CleanModel(o.Model),
                Project=o.Project,Selection=Data.CleanModel(o.Selection),Evidence=o.Evidence,Note=o.Note,Live=o.Live,Partial=o.Partial,Fallback=o.Fallback};
            if(Data.Key(r.Model)=="auto"){ if(r.Selection=="")r.Selection=r.Model;r.Model=""; }
            r.TraceKey=o.TraceKey;r.Identity=o.Identity.Copy();
            if(r.Model!="")r.Identity.Add(o.Strength>=3?"label":"dom",o.Evidence==""?"消息标记":o.Evidence,r.Model,o.Strength>=3?88:64);
            r.Identity.Resolve(r);
            if(r.Strength==1&&o.Strength>=2)r.Evidence="界面选择";
            var notes=new List<string>();
            if(r.Fallback)notes.Add("客户端明确提示本轮回退。回退不等于能力下降。");
            if(r.Model!=""&&r.Selection!=""&&Data.Key(r.Model)!=Data.Key(r.Selection)&&Data.Key(r.Selection)!="auto")
                notes.Add("配置为 "+r.Selection+"，与回复标签不同。别名或自动路由也可能导致差异。");
            var text=o.Answer.Trim();var prompt=o.Prompt.Trim();
            r.Stats.Question=prompt.Length;
            r.Stats.Chars=text.Length;
            r.Stats.Kind=Metrics.Classify(prompt);
            r.Stats.FreshMessage=o.FreshMessage;
            if(!o.Live&&!o.Partial&&text!=""){
                if(r.Stats.Work!=null&&r.Stats.Work.Sets>0&&WorkChecks.Intentional(prompt)){
                    r.Stats.Work.Expected=true;
                    if(r.Stats.CheckExit!=0)r.Stats.ResetCheck();
                }
                r.Stats.Profile=ReplyProfile.Measure(prompt,text,false);
                if(o.Source!="手动")r.Stats.Facts=LocalText.Inspect(prompt,text);
                r.Stats.Criteria=TaskCriteria.Read(prompt,text);
                if(o.FlatText&&r.Stats.Criteria!=null){
                    // A flattened accessibility transcript loses Markdown.
                    // Missing DOM structure cannot prove absence.
                    if(r.Stats.Criteria[3]==2)r.Stats.Criteria[3]=0;
                    if(r.Stats.Criteria[4]==2)r.Stats.Criteria[4]=0;
                }
                if(r.Source=="Codex"&&r.Stats.Finished)r.Stats.Goals=TaskProof.Inspect(r.Stats,prompt,text);
                if(o.Source!="手动"&&(o.Source!="Codex"||r.Stats.Finished)){
                    r.Stats.Checks=CheckBag.Inspect(r.Stats,prompt,text,o.FlatText,o.Source=="Codex",o.Cited);
                    if(r.Source=="Codex"&&r.Stats.Work!=null&&!r.Stats.Work.Expected&&!r.Stats.Work.Overflow)
                        r.Stats.Written=DeliveryMetadata.Inspect(o,text);
                    if(o.Source=="Codex"&&r.Stats.Context!=null&&r.Stats.Context.Target!="")
                        r.Stats.ReplyTo=Data.Hash(r.Thread+"/"+r.Stats.Context.Target);
                }
                TaskSignals.Read(r.Stats,prompt);
                // Multiple, malformed or missing selection anchors cannot become
                // feedback for the adjacent turn.
                if(o.Source=="Codex"&&prompt.Contains("<response-annotations>")&&r.Stats.ReplyTo==""){
                    r.Stats.Feedback=0;r.Stats.FollowUp=false;
                }
            }
            r.Stats.Proof=null;r.Stats.Context=null;
            Match bench=Bench.Match(prompt);
            if(o.Live){r.Status="生成中";notes.Add("等待最终回复，暂不评估。");}
            else if(o.Partial||text==""){ r.Status="信息不足";notes.Add("只读到部分信息，跳过内容校验。"); }
            else {
                if(bench.Success&&prompt.Contains("独立完成以下四项")&&prompt.Contains("这四个键"))Test(r,bench,text,notes);
                else {
                    if(Regex.IsMatch(prompt,@"^(?:请)?(?:严格)?(?:仅|只)(?:输出|返回)(?:一个)?\s*(?:合法的|有效的|有效|合法)?\s*JSON\s*(?:对象|数组)?(?:[，。,.：:\s]|$)",RegexOptions.IgnoreCase)){
                        int shape=r.Stats.Criteria==null?TaskCriteria.JsonShape(text):r.Stats.Criteria[2];
                        if(shape>0&&(r.Stats.Criteria==null||r.Stats.Criteria[TaskCriteria.Here+1]!=-1)){
                            r.Stats.Rule="json";
                            bool json=shape==1||shape==2;
                            if(Regex.IsMatch(prompt,@"JSON\s*数组",RegexOptions.IgnoreCase))json&=shape==2;
                            if(Regex.IsMatch(prompt,@"JSON\s*对象",RegexOptions.IgnoreCase))json&=shape==1;
                            json=TaskCriteria.Resolve(json?"json_ok":"json_fail",r.Stats.Criteria)=="json_ok";
                            if(json){r.Pass++;notes.Add("可解析为 JSON 对象或数组。");}
                            else {r.Fail++;notes.Add("未读到符合要求的独立 JSON 对象或数组。");}
                        }
                    }
                    bool correct;
                    if(TaskSignals.Calculate(prompt,text,out correct)){
                        r.Stats.Rule="sum";
                        if(correct){r.Pass++;notes.Add("简单算式校验通过。");}
                        else{r.Fail++;notes.Add("数字答案与本地计算结果不一致。");}
                    }
                    var exact=Regex.Match(prompt,@"^(?:请)?(?:(?:这次|这一次|本次|这条)(?:请)?)?(?:只|仅)(?:回复|回答|输出|返回)[：:\s]*[「“""]([^」”""\r\n]{1,100})[」”""][。.]?$");
                    if(exact.Success){r.Stats.Rule="exact";if(text==exact.Groups[1].Value){r.Pass++;notes.Add("指定文本匹配。");}
                        else{r.Fail++;notes.Add("回复与要求的精确文本不一致。");}}
                    if(r.Fail+r.Pass==0){
                        string code=TaskCriteria.Resolve(Standards.Check(prompt,text),r.Stats.Criteria);
                        if(code!=""&&code!="none"){
                            r.Stats.Rule=code.Split('_')[0];
                            notes.Add(Standards.Messages[code]);
                            if(code.EndsWith("_fail"))r.Fail++;
                            else if(code.EndsWith("_ok"))r.Pass++;
                            else r.Status="需复核";
                        }
                    }
                    if(r.Source=="Codex"&&r.Stats.Finished&&r.Fail+r.Pass==0&&WorkChecks.ClaimConflict(r.Stats,text)){
                        r.Status="需复核";
                        notes.Add("回复称全部测试通过，最后记录的测试却失败");
                    }
                    if(r.Fail+r.Pass==0&&r.Status!="需复核"){
                        var lines=text.Split('\n').Select(s=>s.Trim()).Where(s=>s.Length>=28).Take(500).ToList();
                        if(lines.Count>=4&&lines.GroupBy(s=>s).Any(g=>g.Count()>=4&&g.Count()*2>=lines.Count))
                            notes.Add("多段文字重复，建议检查是否为任务要求。");
                        else notes.Add("未发现可自动核对的要求。开放式回答需人工判断。");
                    }
                }
                if(r.Status!="需复核")r.Status=r.FormatOnly?"格式异常":r.TestScore>=0?"自测 "+r.TestScore+"/5":r.Fail>0?"校验异常":r.Pass>0?"校验通过":notes.Last().StartsWith("多段")?"疑似重复":"无法判断";
            }
            if(r.TestScore>=0)r.Stats.Checks=null;
            if(r.Fallback&&!o.Live)r.Status="模型回退";
            if(r.TestScore>=0)r.Stats.Kind="test";
            else if(r.Pass+r.Fail>0)r.Stats.Kind="check";
            r.Detail=String.Join("\n",notes);
            return r;
        }
    }
}
