using System;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Lens {
    // Numeric wire format. No excerpts, user-defined labels, paths or embeddings.
    internal sealed class AnswerChecks {
        internal const int Material=0, Output=1, Calculation=2, Request=3, Document=4, Link=5, Earlier=6, Citation=7, Pages=8, Groups=9;
        internal static readonly string[] Labels={"材料数值","工具结果","数值复算","明确交付要求","文件记录","链接标注","前文状态","引文数值","PDF 页数"};
        public int[] Checked=new int[Groups],Errors=new int[Groups];
        public int Asked,Addressed,Carried,Missing,History,Selected;
        internal int Total{get{return Checked.Sum();}}
        internal int Failed{get{return Errors.Sum();}}
        internal int Grounded{get{return Checked[Material]+Checked[Output]+Checked[Document]+Checked[Earlier]+Checked[Citation]+Checked[Pages];}}
        internal bool Empty{get{return Total==0&&Asked==0&&History==0&&Selected==0;}}
        internal string Summary{get{
            if(Failed>0)return Labels[Array.FindIndex(Errors,x=>x>0)]+"不符";
            if(Total>0){
                if(Checked[Material]>0)return History>0?"与前文数值一致":"与给定数值一致";
                if(Checked[Pages]>0)return "PDF 页数与解析结果相符";
                if(Checked[Citation]>0)return "与引文数值相符";
                if(Checked[Earlier]>0)return "与前文状态相符";
                if(Checked[Output]>0)return "与工具结果一致";
                if(Checked[Calculation]>0)return "数值复算相符";
                if(Checked[Request]>0)return "明确交付要求相符";
                if(Checked[Document]>0)return "交付路径有读取记录";
                return "链接与标注一致";
            }
            return Asked==0?"":Coverage;
        }}
        internal string Coverage{get{return "回应 "+OpenTasks.Size(Addressed)+"/"+OpenTasks.Size(Asked)+" 类要求";}}
        internal string Detail{get{
            var v=new List<string>();
            for(int i=0;i<Groups;i++)if(Checked[i]>0)
                v.Add(Labels[i]+" "+(Checked[i]-Errors[i])+"/"+Checked[i]);
            return String.Join(" · ",v);
        }}
        internal bool Valid(){
            if(Checked==null||Errors==null||Checked.Length!=Groups||Errors.Length!=Groups)return false;
            for(int j=0;j<Groups;j++)if(Checked[j]<0||Checked[j]>8||Errors[j]<0||Errors[j]>Checked[j])return false;
            return (Asked&~OpenTasks.All)==0&&(Carried&~Asked)==0&&(Addressed&~Asked)==0&&
                   (Missing&~(Asked&~Addressed))==0&&History>=0&&History<=Checked[Material]&&Selected>=0&&Selected<=1;
        }
        internal static AnswerChecks FromWeb(object wire,int length,int ask){
            // The extension cannot claim command, local file or network receipts.
            var q=wire as object[];
            if(length<4||q==null||q.Length!=15||q.Any(v=>!(v is int)||(int)v<0))return null;
            var a=q.Cast<int>().ToArray();
            var r=new AnswerChecks{Asked=a[0],Addressed=a[1],Missing=a[2],Carried=a[11],History=a[12]};
            r.Checked[Earlier]=a[13];r.Errors[Earlier]=a[14];
            int[] kinds={Material,Calculation,Request,Link};
            for(int i=0;i<kinds.Length;i++){r.Checked[kinds[i]]=a[3+i*2];r.Errors[kinds[i]]=a[4+i*2];}
            if(!r.Valid()||r.Empty||r.History>r.Checked[Material]||ask<2&&(r.Asked!=0||r.Checked[Request]+r.Checked[Material]+r.Checked[Earlier]>0)||
                length<r.Total*3||(r.Checked[Material]-r.History)*3>ask||r.Checked[Link]>0&&length<4)return null;
            return r;
        }
    }

    // All raw values belong to a single evaluation and are gone before the
    // result can be archived. Contradictory repeated values never count twice.
    internal sealed class CheckBag {
        internal readonly AnswerChecks Row=new AnswerChecks();
        internal string Primary="";
        internal readonly HashSet<string> Fields=new HashSet<string>();
        readonly Dictionary<string,bool>[] seen=Enumerable.Range(0,AnswerChecks.Groups)
            .Select(i=>new Dictionary<string,bool>(StringComparer.OrdinalIgnoreCase)).ToArray();
        internal void Mark(int group,string key,bool ok){
            if(String.IsNullOrEmpty(key))return;
            var keys=seen[group];bool previous;
            if(keys.TryGetValue(key,out previous)){
                if(previous&&!ok){Row.Errors[group]++;keys[key]=false;}
                return;
            }
            if(keys.Count>=8)return;
            keys.Add(key,ok);
            Row.Checked[group]++;
            if(!ok)Row.Errors[group]++;
        }
        // Only a single, attributable and independently scored check can
        // enter its own historical series. Tool activity and wording cues
        // never become examples of correct or incorrect behavior.
        internal void GradedTask(Metrics m,string q){
            if(Row.Total!=1||Row.History!=0||m.CheckExit>=0||m.Facts!=null||m.Feedback!=0||q.Length<3||q.Length>1024||
               m.Goals!=null&&m.Goals.Length>0||m.Claims!=null||m.Compressed||MeasureFacts.Rewrite.IsMatch(q)||
               Regex.IsMatch(q,@"(?:错误|误算|判断正误|反例|举例|错题|故意|检错|对照|推翻|批改|故事|杜撰|示意|案例|出题|挑错|辩论|引述|造句|示范|帮我看看是不是|不正确|请检查以下)"))return;
            if(Row.Checked[AnswerChecks.Calculation]==1&&Regex.IsMatch(q,@"算|结果|数值|增长|降幅|核对|金额|比例|费用|耗时|用时|时长|延迟|价格|成本|单价|距离|内存|成功率|通过率|速率|变化|汇总|占比|总计|统计|折扣|覆盖率|准确率|百分|时间|长度|容量")){
                string key=seen[AnswerChecks.Calculation].Keys.First();
                string op=key.Split('|')[0];
                if(!new[]{"+","-","*","/","convert","delta","compare","column","choice","rate"}.Contains(op))return;
                m.AssessmentType="calculation/"+op;
                m.AssessmentId=Data.Hash("grade44|"+key);
            }else if(Row.Checked[AnswerChecks.Material]==1&&Primary!=""&&Regex.IsMatch(q,@"复述|汇报|报告|重述|给出|换算|总结|概括|回复|列出|汇总")){
                m.AssessmentType="material";m.AssessmentId=Primary;
            }
        }
        internal static AnswerChecks Inspect(Metrics m,string prompt,string answer,bool flat,bool codex,ExcerptPair[] excerpts=null){
            if(answer.Length<4||answer.Length>32000)return null;
            try{
                var q=LocalText.Prompt(prompt);
                if(q.Length>8192)q="";
                var bag=new CheckBag();
                OpenTasks.Assess(q,answer,flat,m,bag);
                bool copy=LocalText.QuotedTask(q);
                if(!copy){
                    MeasureFacts.Assess(q,answer,m,bag);
                    EarlierFacts.Assess(q,answer,m,bag);
                }
                if(!flat&&!copy){
                    ReplyLinks.Assess(q,answer,m,bag);
                    StructuredReply.Assess(q,answer,bag);
                }
                if(codex&&!copy&&m.Proof!=null)m.Proof.CompareObserved(m,answer,bag);
                if(codex&&!copy&&m.CitedPages>0&&excerpts!=null&&!MeasureFacts.Rewrite.IsMatch(q)){
                    foreach(var pair in excerpts.Take(2)){
                        if(pair==null||pair.Page==null||!pair.LocalClause)continue;
                        // Only the immediately preceding assertion qualifies.
                        // It must agree on the same unique key in the whole
                        // observed excerpt as well as in the selected sentence.
                        var given=MeasureFacts.Extract(pair.Source);
                        var claimed=MeasureFacts.Extract(pair.Claim);
                        foreach(var p in claimed.Values){
                            MeasureFacts.Value known,whole;
                            if(!given.Values.TryGetValue(p.Key,out known)||!pair.Page.Values.TryGetValue(p.Key,out whole)||
                               !known.Equal(whole)||known.Dim!=p.Value.Dim||bag.Fields.Contains(p.Key))continue;
                            bag.Mark(AnswerChecks.Citation,p.Key,known.Equal(p.Value));
                        }
                    }
                }
                if(codex&&m.PreviewFiles>0&&m.PreviewFiles<=8&&bag.Row.Checked[AnswerChecks.Document]==0&&
                    m.NameMatches==0&&m.ParsedDocuments==0&&(m.Goals==null||!m.Goals.Any(g=>!g.Command&&g.Result>0)))
                    for(int i=0;i<m.PreviewFiles;i++)bag.Mark(AnswerChecks.Document,"view/"+i,true);
                bag.GradedTask(m,q);
                return bag.Row.Empty?null:bag.Row;
            }catch(RegexMatchTimeoutException){return null;}
             catch(OverflowException){return null;}
             catch(UriFormatException){return null;}
        }

        // Keep the original family weights for requirements and displayed
        // arithmetic. A receipt or a label cannot be promoted to a passed test.
        internal static void Integrate(AnswerChecks v,Report r,Sample x,Decision d,List<string> good,List<string> bad,
                ref int extra,ref int failures){
            if(v==null||!v.Valid()||r.TestScore>=0)return;
            if(v.Asked!=0){
                string info=v.Coverage;
                if(v.Missing!=0)info+=" · 未覆盖 "+OpenTasks.Names(v.Missing);
                d.OpenNote=info;
            }
            if(v.Total==0)return;
            int labels=v.Checked[AnswerChecks.Link]-v.Errors[AnswerChecks.Link];
            // A matching display label is a weak internal receipt, never an
            // independent objective pass. A contradictory extension is actionable.
            for(int j=0;j<AnswerChecks.Groups;j++){
                int count=j==AnswerChecks.Link?v.Errors[j]:v.Checked[j];
                for(int k=0;k<count;k++)(k<v.Errors[j]?bad:good).Add(AnswerChecks.Labels[j]);
            }
            extra+=v.Total-labels;
            failures+=v.Failed;
            if(v.Errors[AnswerChecks.Material]+v.Errors[AnswerChecks.Output]+v.Errors[AnswerChecks.Calculation]+v.Errors[AnswerChecks.Earlier]+v.Errors[AnswerChecks.Citation]+v.Errors[AnswerChecks.Pages]>0)x.Issues|=TaskReview.Objective;
            if(v.Errors[AnswerChecks.Request]>0)x.Issues|=TaskReview.Contract;
            if(v.Failed>0)return; // A failed comparison cannot increase support for normality.
            int supplied=v.Checked[AnswerChecks.Material],observed=v.Checked[AnswerChecks.Output];
            int n=Math.Max(Math.Max(v.Checked[AnswerChecks.Earlier],v.Checked[AnswerChecks.Citation]),Math.Max(supplied,observed));
            double checks=Math.Max(n,.32*v.Checked[AnswerChecks.Calculation]);
            if(checks>0)d.Parts.Requirements=Math.Max(d.Parts.Requirements,1-Math.Exp(-Math.Sqrt(Math.Min(5,checks))/3));
            if(v.Checked[AnswerChecks.Request]>0)
                d.Parts.Requirements=Math.Max(d.Parts.Requirements,1-Math.Exp(-Math.Sqrt(Math.Min(3,v.Checked[AnswerChecks.Request])*.5)/2.25));
            // Link-label equality is an internal check only. It uses the
            // file channel with less weight than a name matched in a listing.
        }
    }
}
