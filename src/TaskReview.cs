using System;
using System.Collections.Generic;
using System.Linq;

namespace Lens {
    // Persist only counts and application-defined labels in the project view.
    internal sealed class Verification {
        public int FileEvents,Discounted,Passed,Failed,Pending,Carried,Broken,Remembered,Projects,Aligned,Kinds,Observed,ObservedPass;
        public bool Reminder,Compressed,Cluster;
        public string Summary="",FailedNames="",PendingNames="",CarriedNames="",ProjectNote="",Reasked="";
        public Verification(){}
    }

    internal static class TaskReview {
        internal const int Objective=1,Contract=2,Memory=4,Artifact=8,Execution=16;
        static readonly string[] RuleNames={"language","json","table","block","limit","lines"};
        static string Name(string rule){
            switch(rule){
                case "sum":return "算式";case "date":return "日期";case "list":return "列表";
                case "exact":return "指定文本";case "keyword":return "字词";
                default:return "明确要求";
            }
        }
        static string Labels(List<string> values){
            return String.Join("、",values.GroupBy(v=>v).Select(g=>g.Key+(g.Count()>1?" × "+g.Count():"")));
        }
        internal static void AddRisk(Decision d,int value,string reason){
            if(d.Risk<=0)d.RiskText="风险依据  ·  "+reason;
            else if(!d.RiskText.Contains(reason))d.RiskText+="、"+reason;
            d.Risk=Math.Max(d.Risk,value);
        }
        static int Inherited(Sample[] history,int j,out bool kept){
            kept=false;
            foreach(var s in history){
                if(s.Rules!=null&&s.Rules.Length==6){
                    if(s.Rules[j]!=0)return Math.Max(0,s.Rules[j]);
                    if(j==1&&(s.Rules[2]==1||s.Rules[3]==1)||(j==2||j==3)&&s.Rules[1]>0)return 0;
                }
                if((s.Kept&(1<<j))!=0)kept=true;
                if(s.Reset)break;
            }
            return 0;
        }
        public static void Assess(Report r,Sample x,Decision d,IEnumerable<Sample> all,List<Sample> pool){
            if(r.Live||r.Partial||r.MetadataOnly||r.Source=="手动"||r.Source=="Codex"&&!r.Stats.Finished||r.Stats.Chars<=0)return;
            var m=r.Stats;var f=m.Criteria;
            var result=new Verification{Compressed=m.Compressed};
            x.Reset=m.Compressed;
            var good=new List<string>();var bad=new List<string>();var unknown=new List<string>();
            var carried=new List<string>();
            int units=0,extra=0,newFailures=0;
            bool included=false,actionFailure=false;
            if(r.Fail>0&&!r.FormatOnly&&r.Stats.Rule!="language"&&r.Stats.Rule!="limit"){
                x.Issues|=r.TestScore>=0||m.Rule=="sum"||m.Rule=="date"?Objective:Contract;
            }
            if(m.CheckExit>0&&m.Work!=null&&m.Work.Comparable&&m.Work.Edits>0&&m.Work.Excluded==0||
                d.Behavior!=null&&d.Behavior.FirstDrop)x.Issues|=Execution;
            if(f!=null&&f.Length==TaskCriteria.Size&&r.TestScore<0){
                var history=String.IsNullOrEmpty(r.Thread)||x.Reset?new Sample[0]:
                    all.Where(s=>s.Session==x.Session&&s.Source==x.Source&&s.Key!=x.Key&&s.Time<x.Time&&
                    s.Time>=x.Time-7L*TimeSpan.TicksPerDay).OrderByDescending(s=>s.Time).Take(20).ToArray();
                if(f.Skip(TaskCriteria.Later).Take(6).Any(v=>v!=0))x.Rules=f.Skip(TaskCriteria.Later).Take(6).ToArray();
                result.Reminder=f[TaskCriteria.Reminder]==1&&history.Length>0;
                x.Topics=f[TaskCriteria.Known];
                if(f[TaskCriteria.Question]!=0){
                    int provided=0;
                    foreach(var entry in history){provided|=entry.Topics;if(entry.Reset)break;}
                    int repeated=provided&f[TaskCriteria.Question]&~x.Topics;
                    result.Reasked=String.Join("、",TaskCriteria.Topics.Where((name,i)=>(repeated&(1<<i))!=0));
                }
                for(int j=0;j<6;j++){
                    int need=f[TaskCriteria.Here+j];
                    if(need<0)continue;
                    bool old=need==0,kept=false;
                    if(old&&((j==2||j==3)&&f[TaskCriteria.Here+1]>0||
                       j==1&&(f[TaskCriteria.Here+2]==1||f[TaskCriteria.Here+3]==1)))continue;
                    if(old)need=Inherited(history,j,out kept);
                    if(need<=0)continue;
                    int state=TaskCriteria.Result(f,j,need);
                    bool original=!old&&m.Rule==RuleNames[j]&&r.Pass+r.Fail>0;
                    if(original){state=r.Fail>0?-1:1;included=true;}
                    string name=TaskCriteria.Names[j];
                    if(old){
                        carried.Add(name);result.Carried++;
                        if(state>0)x.Kept|=1<<j;
                        if(state<0){result.Broken++;if(kept)result.Remembered++;}
                    }
                    if(state==0){unknown.Add(name);continue;}
                    if(!original)extra++;
                    if(state>0)good.Add(name);
                    else{
                        bad.Add(name);
                        if(!original)newFailures++;
                        if(j!=0&&j!=4)x.Issues|=old?Memory:Contract;
                    }
                    units+=j==0||j==4?1:2;
                }
                if(!x.Reset&&m.Terms!=null&&m.Terms.Length==3){
                    int n=m.Terms[0],miss=m.Terms[1];
                    for(int i=0;i<n;i++){
                        carried.Add("固定字词");
                        if(i<miss)bad.Add("固定字词");else good.Add("固定字词");
                    }
                    result.Carried+=n;result.Broken+=miss;result.Remembered+=m.Terms[2];
                    extra+=n;units+=2;newFailures+=miss;
                    if(miss>0)x.Issues|=Memory;
                }
                int words=f[TaskCriteria.Terms]+f[TaskCriteria.Missing];
                if(words>0){
                    for(int i=0;i<f[TaskCriteria.Terms];i++)good.Add("字词");
                    for(int i=0;i<f[TaskCriteria.Missing];i++)bad.Add("字词");
                    bool first=m.Rule=="keyword"&&r.Pass+r.Fail>0;
                    included|=first;
                    extra+=Math.Max(0,words-(first?1:0));
                    newFailures+=Math.Max(0,f[TaskCriteria.Missing]-(first&&r.Fail>0?1:0));
                    if(f[TaskCriteria.Missing]>0)x.Issues|=Contract;
                    units+=2;
                }
                if(!included&&r.Pass+r.Fail>0){
                    if(r.Fail>0)bad.Add(Name(m.Rule));else good.Add(Name(m.Rule));
                    units+=2;
                }
            }
            // Constraints parsed twice (e.g. strict JSON) form one check.
            // Command and file observations are accounted for separately.
            if(extra>0&&units>0)d.Parts.Requirements=1-Math.Exp(-Math.Sqrt(units/2.0)/2.25);
            var fact=m.Facts;
            if(fact!=null&&fact.Count>0&&r.TestScore<0){
                for(int i=0;i<fact.Fields;i++)(i<fact.FieldErrors?bad:good).Add("材料数值");
                for(int i=0;i<fact.Ratios;i++)(i<fact.RatioErrors?bad:good).Add("比例复算");
                extra+=fact.Count;newFailures+=fact.Failed;
                if(fact.Failed>0)x.Issues|=Objective;
                // Recomputing a displayed fraction verifies the arithmetic,
                // not the two underlying values. Reused sources do not stack.
                double support=1-Math.Exp(-Math.Sqrt(Math.Min(5,fact.Fields+.32*fact.Ratios))/3);
                d.Parts.Requirements=Math.Max(d.Parts.Requirements,support);
            }
            CheckBag.Integrate(m.Checks,r,x,d,good,bad,ref extra,ref newFailures);
            if(m.Goals!=null&&r.Source=="Codex"){
                foreach(var goal in m.Goals){
                    if(goal.Observed){
                        result.Observed++;
                        if(!goal.Command)result.FileEvents++;
                        if(goal.Result>0){good.Add(goal.Name);result.ObservedPass++;}else if(goal.Result<0)bad.Add(goal.Name);
                        continue;
                    }
                    if(goal.Result==0){unknown.Add(goal.Name);continue;}
                    extra++;units+=goal.Command?1:2;
                    if(goal.Result>0)good.Add(goal.Name);
                    else{
                        bad.Add(goal.Name);
                        if(!goal.Command){newFailures++;actionFailure=true;x.Issues|=Artifact;}
                    }
                }
            }
            result.Passed=good.Count;result.Failed=bad.Count;result.Pending=unknown.Count;
            result.CarriedNames=Labels(carried);result.FailedNames=Labels(bad);result.PendingNames=Labels(unknown);
            var notes=new List<string>();
            if(good.Count>0)notes.Add("通过  "+Labels(good));
            if(bad.Count>0)notes.Add("未通过  "+result.FailedNames);
            if(unknown.Count>0)notes.Add("缺证  "+result.PendingNames);
            result.Summary=String.Join("\n",notes);
            x.Verified=good.Count+bad.Count>result.Observed||
                m.CheckExit>=0&&m.Work!=null&&m.Work.Comparable||r.TestScore>=0;
            if(m.Compressed||result.Reminder||result.Reasked!=""||result.Carried>0||m.Goals!=null||extra>0||unknown.Count>0||x.Rules!=null)
                d.Audit=result;
            if(extra>0){
                if(d.Behavior!=null)d.Behavior.TextOnly=false;
                if(newFailures>0){
                    int risk=actionFailure?56:result.Remembered>0?52:units<=1?26:44;
                    AddRisk(d,risk,result.Broken>0?"前文约束未满足":"验收未通过");
                }else if(bad.Count==0&&unknown.Count==0&&d.Risk<0){
                    d.Risk=0;d.RiskText="已核验项通过，其他内容未评估。";
                }
            }

            bool protect=d.Decline||r.Fallback||r.Mixed||r.RequestDiff||r.Identity.Conflict||d.Tone=="alert"||
                d.Verdict=="疑似降档"||d.Verdict=="首次通过率下降";
            if(!protect&&bad.Count==0&&unknown.Count>0&&good.Count<=result.Observed&&d.Risk==0&&r.Pass==0){
                d.Risk=-1;d.RiskText="尚无对应的最终验收记录。";
            }
            if(!protect&&newFailures>0){
                string why=String.Join("、",bad.Distinct().Take(3))+"要求未满足";
                if(bad.Contains("文件保护")||bad.Contains("只读要求"))why="改动了要求保留原样的文件";
                if(bad.Contains("禁止删除"))why="删除了要求保留的文件";
                d.Set(result.Remembered>0?"疑似遗忘约束":result.Broken>0?"前文约束未满足":"验收未通过",why,"warn");
            }else if(!protect&&bad.Count==0&&d.Tone!="warn"&&(r.Pass+r.Fail==0||unknown.Count>0)&&
                     d.Verdict!="返工后通过"&&d.Verdict!="重试后通过"&&d.Verdict!="表达特征变化"){
                if(unknown.Count>0&&(m.Goals!=null||good.Count>0)){
                    d.Set(good.Count>result.Observed?"部分已验收":"验收缺少记录",
                        String.Join("、",unknown.Distinct().Take(2))+"缺少最终记录，未计失分","neutral");
                }else if(extra>0&&unknown.Count==0){
                    d.Set("可核验项通过","已核对 "+(good.Count-result.Observed)+" 项要求，其他内容未验证","ok");
                }
            }
            if(!protect&&result.Reasked!=""&&bad.Count==0&&d.Tone!="warn"&&r.Pass+r.Fail==0&&m.CheckExit<0)
                d.Set("重复询问","前文已提供"+result.Reasked+"，也可能是在澄清","neutral");
            if(m.Work!=null&&m.Work.Conflicts>0){
                x.Vote=false;
                if(!protect)d.Set("执行记录冲突","命令退出状态与测试或构建报告不一致","warn");
                AddRisk(d,34,"执行记录冲突");
            }
            if(m.Claims!=null&&m.Claims.Conflict>0){
                bool execution=m.Claims.Problem=="测试声明"||m.Claims.Problem=="构建声明";
                x.Issues|=execution?Execution:Artifact;
                if(!protect)d.Set("完成声明冲突",m.Claims.Problem+"与本轮最终记录不符","warn");
                AddRisk(d,Math.Min(62,42+6*m.Claims.Conflict),"完成声明冲突");
            }else if(!protect&&m.Claims!=null&&m.Claims.Missing>0&&m.Claims.Confirmed==0&&
                d.Tone!="warn"&&m.CheckExit<0&&result.Failed+result.Passed==0&&
                (m.Work==null||m.Work.Superseded==0&&m.Work.Preflight==0)){
                d.Set("声明待核对","缺少与完成声明相符的最终记录，未计失分","neutral");
                if(d.Risk==0)d.Risk=-1;
            }
            ProjectEvidence.Assess(r,x,d,pool,result);
        }
    }
}
