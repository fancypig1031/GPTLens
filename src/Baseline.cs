using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace Lens {
    internal class Metrics {
        public string Mode="",Kind="other";
        public long FirstContext=-1;
        public long Input=-1,Cached=-1,Output=-1,Reason=-1,Visible=-1,First=-1,Generation=-1,Duration=-1;
        public int Calls,Question,Chars;
        public int CheckExit=-1;
        public string CheckType="",CheckTool="",Rule="";
        [ScriptIgnore] public string Workspace="",TaskKey="";
        [ScriptIgnore] public int Feedback,Steps;
        int checkPriority;
        WorkChecks track;
        Dictionary<string,object> current;
        public WorkSummary Work;
        public Declaration Claims;
        public FactReading Facts;
        public LocalReading Language;
        public AnswerChecks Checks;
        [ScriptIgnore] public string AssessmentType="",AssessmentId="";
        [ScriptIgnore] public QuestionTrail.View Context;
        [ScriptIgnore] public string ReplyTo="";
        // Only bounded counters and match flags persist with a record.
        public int NameMatches,ParsedDocuments,Written;
        public int Citations,CitedPages,Publishers,PreviewRead,PreviewFiles;
        [ScriptIgnore] public int NewTableMatches;
        [ScriptIgnore] public int LocalRules;
        public bool CommitMatch,TagMatch;
        internal void ObserveFiles(string command,string output){
            if(track==null||current==null)return;
            string status=current.Str("status").ToLowerInvariant();
            if(status=="failed"||status=="error")return;
            track.ObserveFiles(command,output,RootHint,current.Str("cwd"));
        }
        [ScriptIgnore] public string RootHint="";
        [ScriptIgnore] public TaskProof Proof;
        [ScriptIgnore] public CheckedGoal[] Goals;
        [ScriptIgnore] public int[] Criteria,Terms;
        [ScriptIgnore] public bool Compressed,FreshMessage;
        public int[] Profile;
        public bool FollowUp,LegacyScreen;
        internal void FileChange(Dictionary<string,object> item){
            if(track==null)track=new WorkChecks();
            track.Edit(item,RootHint);
        }
        public void CheckCommand(Dictionary<string,object> item){
            if(track==null)track=new WorkChecks();
            if(!track.Start(item))return;
            current=item;
            try{CommandChecks.Read(this,item);}finally{current=null;}
        }
        internal void ResetCheck(){CheckExit=-1;CheckType=CheckTool="";checkPriority=0;}
        internal void SetCheck(string type,string tool,int status,int priority,string directory="",string runner="",string args="",bool parseSummary=true){
            if(current!=null){
                RunEvidence observation=null;
                if(priority>=2){
                    observation=RunEvidence.Inspect(runner,args,type,parseSummary?current.Str("aggregated_output"):"",status);
                    if(observation.NoRun){
                        track.NoExecution(observation.Skipped);track.Skip(current,type);
                        return;
                    }
                }
                if(track.Skip(current,type))return;
                if(observation!=null&&(observation.ReportFailed||observation.Conflict))status=1;
                string raw=current.Str("cwd");
                string cwd=TaskProof.Normal(raw);
                bool unresolved=directory=="?"||raw!=""&&cwd=="";
                if(!unresolved&&directory!=""){
                    bool absolute=directory.StartsWith("/")||directory.Length>=2&&directory[1]==':';
                    cwd=absolute?directory:(cwd!=""?cwd:RootHint)+"/"+directory;
                }
                if(cwd.Length>1&&cwd[1]==':')cwd=cwd.ToUpperInvariant();
                string signature=tool;
                if(tool!=""&&cwd!="")tool=Data.Hash(cwd+"|"+tool);
                if(priority>=2&&(unresolved||!TaskProof.InProject(RootHint,cwd))){track.OtherProject(tool,status);return;}
                track.Record(type,tool,status,priority,signature,observation);
            }
            if(priority<checkPriority)return;
            if(priority==checkPriority&&CheckExit==1&&tool!=""&&tool!=CheckTool&&status==0)return;
            checkPriority=priority;CheckType=type;CheckTool=tool;CheckExit=status;
        }
        public bool Finished;
        public double Speed {get{return Generation>0&&Visible>0?Visible*1000.0/Generation:-1;}}
        public Metrics Copy(){
            var m=(Metrics)MemberwiseClone();
            if(track!=null)track.Snapshot(m);
            m.track=null;m.current=null;m.RootHint="";
            return m;
        }
        public static long Num(Dictionary<string,object> p,string name){
            object v=p.Get(name);
            if(!(v is int)&&!(v is long))return -1;
            long value=Convert.ToInt64(v);
            return value>=0&&value<10000000000000L?value:-1;
        }
        long Sum(long old,long delta){return delta<0||(Calls>0&&old<0)?-1:Math.Max(old,0)+delta;}
        public void Add(Dictionary<string,object> usage){
            if(Calls==0)FirstContext=Num(usage,"input_tokens");
            Input=Sum(Input,Num(usage,"input_tokens"));Cached=Sum(Cached,Num(usage,"cached_input_tokens"));
            Reason=Sum(Reason,Num(usage,"reasoning_output_tokens"));Output=Sum(Output,Num(usage,"output_tokens"));
            Calls++;
        }
        public static string Classify(string prompt){
            if(prompt=="")return "unknown";
            string q=prompt.Substring(0,Math.Min(prompt.Length,1800));
            if(Regex.IsMatch(q,@"代码|开发|编程|部署|调试|报错|修复|程序|脚本|重构|bug|python|javascript|typescript|compile|debug|implement",RegexOptions.IgnoreCase))return "code";
            if(Regex.IsMatch(q,@"翻译|润色|文案|改写|写作|文章|小说|translate|rewrite",RegexOptions.IgnoreCase))return "write";
            if(Regex.IsMatch(q,@"调研|比较|分析|搜索|查找|研究|对比|research|compare|analyze",RegexOptions.IgnoreCase))return "analysis";
            if(Regex.IsMatch(q,@"为什么|什么|怎么|如何|[?？]|explain|how to",RegexOptions.IgnoreCase))return "question";
            return "other";
        }
        public static string TaskName(string k){
            switch(k){case "code":return "编程";case "write":return "写作翻译";case "analysis":return "分析检索";
                case "question":return "问答";case "test":return "五项自测";case "check":return "约束校验";case "unknown":return "未读到问题";default:return "通用";}
        }
    }

    internal class Decision {
        public string Verdict="证据不足",Reason="",Explanation="",Group="",Tone="neutral";
        public string Standard="",Relative="",Recent="";
        public int Count,Pool,Risk=-1,Reliability=-1;
        public string SupportText="",RiskText="";
        public string Trend="",TrendNote="";
        public bool Decline,Suspect;
        public string Basis="";
        internal string OpenNote="",FeedbackFor="",EarlyBasis="",EarlyTip="";
        internal int Causal=-1;
        internal readonly Judgment Parts=new Judgment();
        internal bool LocalApplied;
        public int RecentMisses;
        public BehaviorReading Behavior;
        public Verification Audit;
        public SignalReading Signals=new SignalReading();
        public string Level {get{return Reliability<0?"—":Reliability+"/100";}}
        public string Score {get{return Risk<0?"":Risk+"/100";}}
        public bool Nearby;
        public List<Sample> Peers=new List<Sample>();
        public List<Sample> Reference=new List<Sample>();
        public void Set(string status,string reason,string tone){
            Verdict=status;Reason=reason;Tone=tone;
        }
    }
    // No conversation text, titles, file paths or raw IDs enter the baseline.
    internal sealed class Sample {
        public string Key,Source,Model,Mode,Kind;
        public string Scope="",Session="";
        public string TaskKey="",Origin="",LabelFor="";
        public int Load,Tools,Context,Depth,Family,Forecast,Label;
        public bool Ineligible;
        public int[] Rules;
        public int Kept,Issues,Topics;
        public bool Reset,Verified,Vote;
        public int[] Profile;
        public WorkSummary Work;
        public string Series="";
        public int Outcome=-1;
        public long Time;
        public int Ask,Size,Calls,Test,Passed,Failed;
        public bool FormatOnly;
        public double Reason,Output,Visible,First,Speed;
        public Sample(){}
        public Sample(Report r){
            var m=r.Stats;
            Key=Data.Hash(r.Id);Time=r.At.ToUniversalTime().Ticks;
            // Group by the user's requested conditions. A reported model
            // name may be unreliable and cannot reset or boost the baseline.
            Source=r.Source;Model=Data.Key(r.Selection??"");Mode=m.Mode;Kind=m.Kind;
            Ask=m.Question;Size=m.Chars;Calls=m.Calls;Test=r.TestScore;Passed=r.Pass;Failed=r.Fail;
            Session=r.SessionKey;
            Scope=Source=="Codex"?(m.Workspace!=""?m.Workspace:Session):"";
            Work=m.Work;Profile=m.Profile;
            TaskSignals.Describe(r,this);
            FormatOnly=r.FormatOnly;
            if(!r.Live&&!r.Partial&&!r.FormatOnly){
                if(Test>=0){Series="test/"+m.Rule;Outcome=Test;}
                else if(Passed+Failed>0){Series="rule/"+m.Rule;Outcome=Failed>0?0:5;}
                else if(m.CheckExit>=0&&r.Source=="Codex"&&m.CheckTool!=""&&(Work==null||Work.Comparable&&Work.Superseded==0)){
                    // Compare the entire suite. Which command remained red
                    // must not change the identity of a multi-check task.
                    string group=Work==null?m.CheckType+"/"+m.CheckTool:Work.Suite;
                    Series="command/"+Scope+"/"+group;Outcome=m.CheckExit==0?5:0;
                }else if(!Ineligible&&m.AssessmentType!=""&&m.AssessmentId!=""&&m.Feedback==0&&TaskKey!=""&&
                         Model!=""&&Model!="auto"&&m.Checks!=null&&m.Checks.Total==1&&m.CheckExit<0&&
                         r.Status!="需复核"&&r.Status!="疑似重复"&&(r.Source=="Codex"?m.Finished:m.FreshMessage)){
                    Series="review/"+m.AssessmentType;Outcome=m.Checks.Failed>0?0:5;
                    // Merging the same operands or field and amount matters
                    // even when the user rewrote the prompt between retries.
                    Origin=m.AssessmentId;
                }
            }
            Reason=m.Reason;Output=m.Output;Visible=m.Visible;First=m.First;Speed=m.Speed;
        }
        public double Length {get{return Visible>0?Visible:Size;}}
    }
    internal sealed class Baseline {
        readonly Dictionary<string,Sample> rows=new Dictionary<string,Sample>();
        readonly string file;
        public string Storage="";
        public int Total {get{return rows.Count;}}
        public int Count(string source){return rows.Values.Count(x=>x.Source==source);}
        public Baseline(string store=null){
            file=store;
            if(file==null||!File.Exists(file))return;
            try{
                var raw=ProtectedData.Unprotect(File.ReadAllBytes(file),null,DataProtectionScope.CurrentUser);
                var samples=new JavaScriptSerializer{MaxJsonLength=8388608}.Deserialize<Sample[]>(Encoding.UTF8.GetString(raw));
                foreach(var s in samples)if(s.Time>=DateTime.UtcNow.AddDays(-90).Ticks&&(s.Source=="桌面"||s.Source=="网页"))rows[s.Key]=s;
            }catch{Storage="聊天基线无法读取，暂用内存"; }
        }
        public void ClearChat(){
            foreach(var k in rows.Values.Where(x=>x.Source!="Codex").Select(x=>x.Key).ToList())rows.Remove(k);
            Storage="";Save();
        }
        void Save(){
            if(file==null||Storage!="")return;
            try{
                var list=rows.Values.Where(s=>s.Source=="桌面"||s.Source=="网页").OrderByDescending(x=>x.Time).Take(2000).ToArray();
                var bytes=Encoding.UTF8.GetBytes(new JavaScriptSerializer{MaxJsonLength=8388608}.Serialize(list));
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                File.WriteAllBytes(file+".tmp",ProtectedData.Protect(bytes,null,DataProtectionScope.CurrentUser));
                if(File.Exists(file))File.Replace(file+".tmp",file,null,true);
                else File.Move(file+".tmp",file);
            }catch{Storage="无法保存聊天基线，暂用内存";}
        }
        public static double Median(IEnumerable<double> values){
            var a=values.Where(v=>v>=0).OrderBy(v=>v).ToArray();
            return a.Length==0?-1:(a[(a.Length-1)/2]+a[a.Length/2])/2;
        }
        // Two gates: a substantial drop from the median and an unusual rank.
        static bool Low(double value,IEnumerable<double> data,double floor){
            double[] a=data.Where(x=>x>=0).ToArray();
            double mid=Median(a);
            return a.Length>=5&&value>=0&&mid>=floor&&value<mid*.35&&a.Count(x=>x<=value)<=a.Length*.2;
        }
        static double Ratio(int a,int b,int padding){return (Math.Max(a,b)+padding)/(double)(Math.Min(a,b)+padding);}
        static bool Similar(Sample a,Sample b){
            if(!TaskSignals.Compatible(a,b))return false;
            if(a.Kind=="test"||a.Kind=="check")return a.Kind==b.Kind&&a.Series==b.Series;
            if(b.Kind=="test"||b.Kind=="check"||b.Kind=="unknown"||a.Kind=="unknown")return false;
            if(a.Calls>0&&b.Calls>0&&((a.Calls==1)!=(b.Calls==1)||Ratio(a.Calls,b.Calls,1)>4))return false;
            return Ratio(a.Ask,b.Ask,36)<=4;
        }
        static bool CanLearn(Report r){
            return !r.Live&&!r.Partial&&r.Stats.Chars>0&&r.Source!="手动"&&
                (r.Source!="Codex"||r.Stats.Finished)&&!r.Fallback;
        }
        public void Review(Report r){
            var x=new Sample(r);
            Sample prior;
            if(rows.TryGetValue(x.Key,out prior)){
                x.Time=prior.Time;
                if(r.Source!="Codex")r.At=new DateTime(x.Time,DateTimeKind.Utc).ToLocalTime();
            }
            var d=r.Result=new Decision();
            var pool=rows.Values.Where(s=>s.Key!=x.Key&&s.Time<x.Time&&s.Time>=x.Time-TimeSpan.FromDays(90).Ticks&&
                s.Source==x.Source&&s.Model==x.Model&&s.Mode==x.Mode).OrderByDescending(s=>s.Time).ToList();
            TaskSignals.Link(r,x,d,rows.Values);
            var close=pool.Where(s=>Similar(x,s)).ToList();
            d.Signals.Filtered=pool.Count(s=>s.Kind==x.Kind&&!TaskSignals.Compatible(x,s));
            var same=close.Where(s=>x.Kind==s.Kind).ToList();
            d.Nearby=same.Count<5&&close.Count>same.Count;
            d.Peers=(d.Nearby?close:same).Take(30).ToList();
            d.Count=d.Peers.Count;d.Pool=pool.Count;
            if(d.Count<3&&pool.Count>=3&&x.Kind!="test"&&x.Kind!="check")d.Reference=pool.Where(s=>s.Kind!="test"&&s.Kind!="check").Take(30).ToList();
            d.Group=Metrics.TaskName(x.Kind)+(d.Nearby?" · 已放宽任务类别":" · 同类任务");
            var matched=TaskSignals.Independent(x,d,pool);
            var checkedRows=matched.Take(11).Where(s=>s.Time>=x.Time-TimeSpan.FromDays(7).Ticks).ToList();
            AbilityTrend.Compare(x,d,matched);
            Evaluate(r,x,d,checkedRows);
            Risk.Calculate(r,x,d,checkedRows);
            ExplainAvailableEvidence(r,d);
            AbilityTrend.Summarize(r,x,d);
            BehaviorReview.Assess(r,x,d,pool);
            TaskReview.Assess(r,x,d,rows.Values,pool);
            d.Parts.Finish(r,x,d,checkedRows);
            TaskSignals.Calibrate(r,x,d,pool,rows);
            Judgment.WithLanguage(r);
            if(CanLearn(r)){
                rows[x.Key]=x;
                if(rows.Count>8000)foreach(var k in rows.Values.OrderBy(v=>v.Time).Take(500).Select(s=>s.Key).ToArray())rows.Remove(k);
                if(x.Source!="Codex"&&(prior==null||prior.Model!=x.Model||prior.Size!=x.Size||prior.Test!=x.Test||prior.Profile==null&&x.Profile!=null||prior.Vote!=x.Vote||prior.Issues!=x.Issues||
                    prior.TaskKey!=x.TaskKey||prior.Label!=x.Label||prior.LabelFor!=x.LabelFor||prior.Family!=x.Family||
                    prior.Forecast!=x.Forecast||prior.Depth!=x.Depth||prior.Kept!=x.Kept||prior.Topics!=x.Topics||prior.Reset!=x.Reset||!(prior.Rules??new int[0]).SequenceEqual(x.Rules??new int[0])))Save();
            }else if((r.Partial||r.Fallback)&&prior!=null){rows.Remove(x.Key);if(x.Source!="Codex")Save();}
        }
        static void ExplainAvailableEvidence(Report r,Decision d){
            if(r.Live||r.Partial)return;
            if(d.Verdict=="正常"&&d.Risk>0){
                d.Set("有风险信号",d.RiskText.Replace("风险依据  ·  ",""),"warn");return;
            }
            if(d.Tone=="alert"||d.Tone=="warn")return;
            if(r.RequestDiff||r.Mixed){
                d.Set("需核对型号",r.Mixed?"这轮有多个成功请求型号，点开看各项记录":"成功请求与回复标记不同，尚不能判定降档","warn");return;
            }
            if(r.Pass+r.Fail>0||r.Stats.CheckExit>=0)return;
            if(r.Stats.Reason<0&&r.Stats.Output<0&&!r.HasRequest)return;
            if(d.Risk<0)return;
            if(d.Risk==0&&d.Count>=5&&r.Stats.Output>=0&&r.Stats.Reason>=0){
                d.Set("正常","与 "+d.Count+" 条相似回复相比，推理与输出未同时偏低。","neutral");return;
            }
            if(d.Risk>0&&d.Verdict!="用量波动"&&d.Verdict!="需要复核"){
                d.Set("有风险信号",d.RiskText.Replace("风险依据  ·  ","")+"。点开核对具体依据。","warn");return;
            }
        }
        static void Evaluate(Report r,Sample x,Decision d,List<Sample> checkedRows){
            var peers=d.Peers;
            bool dropped=r.Fallback||r.Detail.StartsWith("疑似降档");
            bool repeat=r.Status=="疑似重复";
            bool shortAnswer=Low(x.Length,peers.Where(s=>(s.Visible>0)==(x.Visible>0)).Select(s=>s.Length),80);
            bool less=Low(x.Reason,peers.Select(s=>s.Reason),20);
            bool smallOutput=Low(x.Output,peers.Select(s=>s.Output),160);
            var tests=peers.Where(s=>s.Test>=0&&!s.FormatOnly).ToList();
            double testBase=Median(tests.Select(s=>(double)s.Test));
            bool testDrop=!x.FormatOnly&&x.Test>=0&&tests.Count>=3&&testBase-x.Test>=2;
            bool verified=x.Test>=0||x.Failed+x.Passed>0;
            // Fixed criteria, independent of the user's previous median.
            // Do not turn the current answer into its own historical control.
            var window=verified&&!r.Partial&&!r.Live?new[]{x}.Concat(checkedRows):checkedRows;
            var lastChecks=window.Take(3).ToList();
            var lastTests=window.Where(s=>s.Test>=0&&!s.FormatOnly).Take(3).ToList();
            int badTests=lastTests.Count(s=>s.Test<=3);
            int badChecks=lastChecks.Count(s=>s.Failed>0);
            bool weakTests=lastTests.Count>=2&&badTests>=2;
            bool weakChecks=lastChecks.Count==3&&badChecks>=2;
            if(lastChecks.Count>0)d.Recent="近 7 天最近 "+lastChecks.Count+" 次可核验回复，"+badChecks+" 次未完全通过。";
            if(lastTests.Count>0)d.Recent+="最近 "+lastTests.Count+" 次有效自测，"+badTests+" 次低于 4/5。";
            d.Standard=r.Live?"等待完成":r.Partial?"回复不完整":r.MetadataOnly?"仅有消息元数据，尚未校验正文":x.FormatOnly?"格式未通过，内容未评分":x.Test>=0?"固定自测 "+x.Test+"/5":
                r.Fail>0?"明确要求未通过":r.Pass>0?"本条可核验项通过":repeat?"异常重复":r.Status=="需复核"?"发现可疑内容":
                r.Stats.CheckExit>=0?r.Stats.CheckType+"命令"+(r.Stats.CheckExit==0?"正常退出":"返回错误"):"仅检查文本异常，未验证事实";
            d.Relative=d.Count<5?"相似样本不足":less&&(shortAnswer||smallOutput)?"推理和输出同时偏低":
                x.Reason<0&&x.Output<0?"仅有文本统计":"未见组合异常";
            if(testDrop)d.Relative="较自测中位数下降至少 2 分";
            var notes=new List<string>();
            if(less)notes.Add("推理用量显著偏低");
            if(smallOutput)notes.Add("整轮输出显著偏少");
            if(shortAnswer)notes.Add("最终回复显著偏短");
            if(testBase>=0)notes.Add("自测基线 "+testBase.ToString("0.#")+"/5");
            if(x.Model=="")notes.Add("缺少模型标记，只与同来源未标记记录比较");
            if(d.Nearby)notes.Add("同类不足 5 条，加入了输入规模、调用次数相近的其他任务");
            if(d.Count<5)notes.Add("可比样本不足 5 条，不触发用量异常判断");
            d.Explanation=String.Join("。",notes);
            if(r.Live){d.Set("正在生成","回复完成后自动判断","live");return;}
            if(r.Partial){d.Set("证据不足","回复中断或内容不完整，已排除出基线","neutral");return;}
            if(r.Identity.Conflict&&r.Fail==0&&!dropped&&!repeat&&r.Status!="需复核"){
                d.Set("型号有冲突","不同来源的模型 ID 不一致，点开查看","warn");return;
            }
            if(x.FormatOnly){d.Set(weakChecks?"持续未达标":"格式异常","未能解析自测答案，不能据此认定所有题都错","warn");return;}
            if((weakTests&&x.Test>=0&&x.Test<=3)||(weakChecks&&r.Fail>0)){
                d.Set("持续未达标",weakTests?"多次自测低于 4/5，历史均值不会抵消失分":"最近 3 次可核验回复至少 2 次未通过","alert");return;
            }
            if(r.Fail>0){d.Set("校验异常",x.Test>=0?"本次自测 "+x.Test+"/5，单次失分不足以判定下降":"本条有可核验的错误，点开查看原因","warn");return;}
            if(dropped){d.Set(r.Fallback?"明确回退":"疑似降档","路由或型号出现变化，能力下降尚无定论","warn");return;}
            if(repeat){d.Set("需要复核","多段内容重复，可能与任务要求有关","warn");return;}
            if(r.Status=="需复核"){d.Set("需要复核",r.Detail.Split('\n').Last(),"warn");return;}
            if(r.Stats.CheckExit>0){
                string why=x.Work!=null&&x.Work.Sets>1?x.Work.Sets+" 组检查有 "+x.Work.Failed+" 组失败后未见通过":
                    "最近一次可识别的"+r.Stats.CheckType+"命令失败，需核实原因";
                d.Set("需要复核",why,"warn");return;
            }
            if(r.Pass>0){d.Set(x.Test>=0?"自测通过":"本条校验通过",weakTests||weakChecks?"本次通过，但近期仍有多次失分":x.Test>=0?"本次固定标准 5/5，未见降智迹象":"通过可核验项，其余内容未验证","ok");return;}
            if(weakTests||weakChecks){
                d.Set("近期多次失分","本条缺少独立证据，近期有持续未达标记录","warn");return;
            }
            if(r.Stats.CheckExit<0&&less&&(shortAnswer||smallOutput)){
                d.Set("需要复核","推理与输出同时偏低，缺少实测结果","neutral");return;
            }
            if(r.Stats.CheckExit==0){d.Set("正常","最近一次"+r.Stats.CheckType+"命令通过，内容未核验","neutral");return;}
            if(d.Count<5){d.Set("证据不足","缺少可验证答案，仅有 "+d.Count+" 条相似记录","neutral");return;}
            if(x.Reason<0&&x.Output<0){
                d.Set("证据不足",shortAnswer?"回复偏短，缺少独立质量证据":"只有文本特征，缺少可核验的能力指标","neutral");return;
            }
            d.Set("无法确认",less?"仅推理用量偏低，缺少独立证据":shortAnswer?"仅回答偏短，缺少独立证据":"与历史相近，缺少独立的质量证据","neutral");
        }
    }
}
