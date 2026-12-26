using System;
using System.Collections.Generic;
using System.Linq;

namespace Lens {
    // No circular voting. A scope's vote is always derived from its own
    // local outcomes, never from the joint verdict or an earlier risk score.
    internal static class ProjectEvidence {
        internal const int Minutes=30;
        internal static void Assess(Report r,Sample x,Decision d,List<Sample> pool,Verification a){
            bool codex=x.Source=="Codex";
            if(!codex&&x.Source!="网页"&&x.Source!="桌面")return;
            if(codex?(string.IsNullOrEmpty(r.Stats.Workspace)||x.Mode==""):
                (!r.Stats.FreshMessage||String.IsNullOrEmpty(r.Thread)))return;
            if(x.TaskKey==""||x.Model==""||x.Model=="auto"||r.Mixed||r.RequestDiff||r.Identity.Conflict||r.Fallback||x.Reset||
                r.FormatOnly||r.Stats.Work!=null&&(r.Stats.Work.Conflicts>0||r.Stats.Work.Expected||r.Stats.Work.Excluded>0||r.Stats.Work.Overflow||r.Stats.Work.Superseded>0))return;
            x.Vote=x.Verified||x.Issues!=0;
            if(!x.Vote)return;
            string unit=codex?x.Scope:x.Session;
            Func<Sample,string> group=v=>codex?v.Scope:v.Session;
            var active=new[]{x}.Concat(pool.TakeWhile(v=>x.Time-v.Time<=TimeSpan.TicksPerMinute*Minutes)
                .Where(v=>v.Vote&&!String.IsNullOrEmpty(v.TaskKey)&&!String.IsNullOrEmpty(group(v))&&group(v)!=unit))
                .GroupBy(group).Select(g=>g.First()).ToArray();
            if(active.Length<2)return;
            // A copied task and one shared runner fault cannot cast two votes.
            // Keep all scopes in the denominator, including healthy ones.
            var known=new HashSet<string>();
            var flagged=active.Where(t=>t.Issues!=0&&TaskSignals.Unique(t,known)).ToArray();
            a.Discounted=active.Count(t=>t.Issues!=0)-flagged.Length;
            int mask=0;
            foreach(var t in flagged)mask|=t.Issues;
            int kinds=0;
            for(int v=mask;v!=0;v&=v-1)kinds++;
            a.Projects=active.Length;a.Aligned=flagged.Length;a.Kinds=kinds;
            string noun=codex?"项目":"会话";
            a.ProjectNote="近 30 分钟同来源、选择和模式，按"+(codex?"工作目录":"新消息所在会话")+"去重，每个只计最近一次可核验结果。";
            if(a.Discounted>0)a.ProjectNote+="合并 "+a.Discounted+" 次相同任务或相同报错。";
            d.Audit=a;
            if(x.Issues==0||flagged.Length<3||flagged.Length*3<active.Length*2||kinds<2)return;
            // Shared test infrastructure alone is not evidence of a model
            // incident. Demand direct errors in at least two different scopes.
            if(flagged.Count(t=>(t.Issues&~TaskReview.Execution)!=0)<2)return;
            a.Cluster=true;
            a.ProjectNote+="至少两类信号重合。共同环境或任务变化也可能造成异常。";
            if(!codex)return; // conversation IDs are not verified projects
            // A narrow cross-project exception to the historical trend gate:
            // three independent current failures, including a directly graded
            // answer, a different explicit instruction and a file violation.
            // A failed runner, a repeated cause or style alone never qualify.
            const int maskDirect=TaskReview.Objective|TaskReview.Contract|TaskReview.Artifact;
            var direct=flagged.Where(v=>v.Verified&&(v.Issues&maskDirect)!=0).ToArray();
            if(direct.Length>=3&&direct.Length*4>=active.Length*3&&direct.Any(v=>v.Key==x.Key)&&
                direct.Any(v=>(v.Issues&TaskReview.Objective)!=0)&&
                direct.Any(v=>(v.Issues&TaskReview.Contract)!=0&&v.Outcome==0)&&
                direct.Any(v=>(v.Issues&TaskReview.Artifact)!=0)){
                d.Parts.ProjectMisses=direct.Length;
                a.ProjectNote+="客观题、明确指令和文件操作均有独立失分。";
            }
            if(d.Risk>0){
                d.RiskText+="、同期多项目异常（辅助）";
                int extra=Math.Min(7,flagged.Length+kinds);
                d.Risk=Math.Min(100,d.Risk+extra);
            }
            // A two-miss trend may use corroboration only when the other
            // observations did not already contribute to the trend test.
            if(d.Decline&&d.Verdict=="同类表现下降"&&d.RecentMisses==2&&
               flagged.Count(v=>group(v)!=unit&&v.Series!=x.Series&&(v.Issues&~TaskReview.Execution)!=0)>=2){
                d.Set("疑似降智","同类表现下降，另有多个项目在不同检查中失分","alert");
                a.ProjectNote+="另有两个不同项目的独立检查支持本轮趋势。";
            }
            if(!d.Decline&&d.Tone!="alert"&&(d.Verdict=="需要复核"||d.Verdict=="校验异常"||d.Verdict=="有风险信号"||d.Verdict=="验收未通过")){
                string local=d.Reason;
                d.Set("多项目异常",flagged.Length+" 个"+noun+"同期异常 · "+local,"warn");
            }
        }
    }
}
