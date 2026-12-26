using System;
using System.Collections.Generic;
using System.Linq;

namespace Lens {
    // This accumulator belongs to one decision. It never goes into the
    // baseline: a previous confidence score is not a new observation.
    internal sealed class Judgment {
        internal double Rule,Requirements,Command,Structure,Usage,Prior,First;
        internal bool Abnormal;
        internal int ProjectMisses;

        internal static bool Complete(Report r){
            return r!=null&&ProjectArchive.Completed(r)&&!r.MetadataOnly&&r.Stats.Chars>0;
        }
        // Diminishing returns for complementary evidence, not a probability.
        // Inputs from the same event must already be grouped before this call.
        static double Join(double a,double b){return a+(1-a)*b;}
        static double Files(Metrics m,out string label){
            label="";
            if(m.Goals==null)return 0;
            int explicitCount=0,linked=0,edits=0;
            foreach(var goal in m.Goals){
                if(goal.Command||goal.Result<=0)continue;
                if(!goal.Observed)explicitCount++;
                else if(goal.Name=="改动声明有文件事件")edits++;
                else linked++;
            }
            if(explicitCount>0){
                label="文件要求已满足";
                return 1-Math.Exp(-Math.Sqrt(Math.Min(6,explicitCount))/2.35);
            }
            if(linked>0){
                label="文件记录相符";
                return .26*(1-Math.Exp(-Math.Sqrt(linked)));
            }
            if(edits>0){label="有文件改动";return .055;}
            return 0;
        }
        double Execution(Metrics m,out string label){
            label="";
            var w=m.Work;
            if(m.CheckExit!=0||Command<=0||w!=null&&(w.Overflow||w.Expected||w.Conflicts>0||w.Failed>0))return 0;
            label=m.CheckType+(m.CheckType.EndsWith("检查")?"已通过":"命令通过");
            if(w==null||w.Sets==0)return Command;
            if(w.Sets<=w.Superseded)return 0;
            double value=Command;
            // A real report is stronger than an exit code. Count cases only
            // within this group, exclude skips and saturate large suites.
            if(w.Reported>0&&w.PassedCases>0&&w.FailedCases==0){
                double volume=Math.Log(1.0+w.PassedCases);
                double run=w.PassedCases/(w.PassedCases+(double)w.SkippedCases);
                value=Math.Max(value,.36+.24*volume/(volume+3)*run);
                label=w.PassedCases+" 项测试通过";
            }
            if(w.BuildPass>0&&w.TestPass>0)value=Join(value,.08);
            if(w.Superseded>0)value*=Math.Sqrt(1.0-w.Superseded/(double)w.Sets);
            return value;
        }
        static bool Objective(Sample x){
            return x.Series=="rule/sum"||x.Series=="rule/date"||x.Test>=0&&!x.FormatOnly;
        }
        // Reference-free floor for chronically poor results. These are three
        // distinct, machine-gradable answers, never reruns of a failed build.
        static bool RepeatedMiss(Sample x,List<Sample> previous){
            if(!Objective(x)||x.Ineligible||x.Outcome<0||x.Outcome>1||previous.Count<2||x.TaskKey=="")return false;
            var keys=new HashSet<string>();
            TaskSignals.Unique(x,keys);
            return previous.Take(2).All(y=>y.Series==x.Series&&y.Outcome>=0&&y.Outcome<=1&&
                y.Time<x.Time&&y.Time>=x.Time-TimeSpan.TicksPerDay*7&&!y.Ineligible&&
                !String.IsNullOrEmpty(y.TaskKey)&&TaskSignals.Unique(y,keys));
        }
        static string Failure(Report r,Decision d){
            var m=r.Stats;
            if(m.Facts!=null&&m.Facts.Failed>0)return m.Facts.Reason;
            if(m.Checks!=null&&m.Checks.Failed>0)return m.Checks.Summary;
            if(m.Claims!=null&&m.Claims.Conflict>0)return m.Claims.Problem+"与记录不符";
            if(m.Work!=null&&m.Work.Conflicts>0)return "退出码与报告冲突";
            if(r.FormatOnly)return "自测格式不符";
            if(r.Fail>0)return r.TestScore>=0?"本次自测 "+r.TestScore+"/5":
                m.Rule=="sum"?"算式结果有误":m.Rule=="date"?"日期结果有误":m.Rule=="json"?"JSON 不符合要求":"本条要求未满足";
            if(d.Audit!=null&&d.Audit.Failed>0)return d.Audit.Broken>0?"前文要求未满足":d.Audit.FailedNames+"未通过";
            if(m.CheckExit>0)return m.CheckType+"未通过";
            if(r.Status=="疑似重复")return "正文重复";
            if(r.Status=="需复核")return "正文有异常";
            return "";
        }
        internal void Finish(Report r,Sample x,Decision d,List<Sample> previous){
            if(!Complete(r)){
                d.Reliability=-1;
                return;
            }
            var m=r.Stats;
            bool direct=x.Series.StartsWith("rule/")&&x.Series!="rule/language"&&x.Series!="rule/limit"||x.Test>=0&&!x.FormatOnly;
            // CUSUM is deliberately sensitive. Sparse misses can change our
            // confidence without being a standalone degradation alarm.
            bool drift=direct&&d.Signals.Shift&&d.Signals.Losses>=5;
            bool repeated=RepeatedMiss(x,previous);
            d.Suspect=d.Verdict=="疑似降智"||d.Verdict=="确认降智"||drift||repeated||ProjectMisses>0;
            string failure=Failure(r,d),executionName,fileName;
            double constraint=Math.Max(Rule,Requirements);
            if(m.Goals!=null&&m.Goals.Any(v=>!v.Command&&!v.Observed&&v.Result<0))
                constraint=Math.Max(constraint,1-Math.Exp(-1/2.35));
            double execution=Execution(m,out executionName);
            double file=Files(m,out fileName);
            if(m.ParsedDocuments>0){
                double receipt=.26*(1-Math.Exp(-Math.Sqrt(m.ParsedDocuments)));
                if(receipt>file){file=receipt;fileName="PDF 链接有解析记录";}
            }
            // A name with a size in a listing is weaker than a path matched
            // to an edit. Keep only the strongest such receipt per group.
            if(m.NameMatches>0){
                double corroboration=.16*(1-Math.Exp(-Math.Sqrt(m.NameMatches)));
                if(corroboration>file){file=corroboration;fileName="文件名与清单相符";}
            }
            if(m.Written>0&&m.Written<=8){
                double receipt=.26*(1-Math.Exp(-Math.Sqrt(m.Written)));
                if(receipt>file){file=receipt;fileName="链接文件在本轮写入";}
            }
            var review=m.Checks;
            if(review!=null&&review.Failed==0){
                // A matching label can be authored by the same response.
                // Require an observed path for positive delivery evidence.
                var read=review.Checked[AnswerChecks.Document];
                double receipt=.26*(1-Math.Exp(-Math.Sqrt(read)));
                if(receipt>file){file=receipt;fileName="交付路径有读取记录";}
            }
            double revision=m.CommitMatch?.24:m.TagMatch?.15:0;
            // An unidentified image in this turn is activity only. Its exact
            // path, when available, has already been considered above.
            // Count distinct hosts, bounded by the number of matched links.
            // Seeing a search result is weaker than retrieving page lines.
            double citation=m.Citations<=0||m.Publishers<=0?0:
                (m.CitedPages>0?.26:.16)*(1-Math.Exp(-Math.Sqrt(Math.Min(m.Publishers,m.CitedPages>0?m.CitedPages:m.Citations))));
            double history=Math.Max(Prior,execution>0?First:0);
            // A correct fragment cannot raise confidence in the rest of
            // this reply by reusing earlier correct fragments.
            if(x.Series.StartsWith("review/")&&!d.Suspect)history=0;
            double indirect=Join(Structure,Usage);
            var b=d.Behavior;
            if(b!=null&&b.Shift||d.Risk>0&&constraint+execution==0)indirect*=.55;
            if(b!=null&&b.FirstDrop)history*=.5;
            // Verification evidence is directional. A failed test cannot
            // strengthen "no decline". In a suspected decline, passing files,
            // fast generation and normal prose cannot support the alert.
            var names=new List<string>();
            if(d.Suspect){
                d.Basis=d.Decline&&d.RecentMisses==3?"近 3 次同类核验均失分":
                    d.Verdict=="疑似降智"&&d.Decline?"同类失分且多项目同时异常":
                    repeated?"3 道不同的客观题连续失分":
                    ProjectMisses>0?ProjectMisses+" 个项目出现不同的核验错误":"同类任务持续失分";
                if(ProjectMisses>0){
                    // A cross-project cluster can overlap the history. Use its
                    // effective support as a floor, not another independent vote.
                    constraint=Math.Max(constraint,1-Math.Exp(-Math.Sqrt(Math.Min(6,ProjectMisses))/2));
                    if(!d.Decline&&!drift&&!repeated)history=0;
                }
                names.Add(d.Basis);
                execution=file=indirect=revision=citation=0;
            }else{
                if(execution>0)names.Add(executionName);
                if(constraint>0&&r.Fail==0&&failure=="")names.Add(r.TestScore>=0?"自测 "+r.TestScore+"/5":m.Facts!=null?m.Facts.Reason:review!=null&&review.Total>review.Checked[AnswerChecks.Link]?review.Summary:"明确要求通过");
                if(citation>0)names.Add(m.CitedPages>0?"引用有网页正文记录":"引用与检索结果相符");
                if(file>0)names.Add(fileName);
                if(revision>0)names.Add(m.CommitMatch?"提交号相符":"版本标签相符");
                if(failure!="")d.Basis=failure.Length<=16?failure:"部分明确要求未满足";
                else if(names.Count>0)d.Basis=String.Join(" · ",names.Take(2));
                else if(d.OpenNote!="")d.Basis=d.OpenNote+"，未核实正误";
                else if(b!=null&&b.Reference>=6)d.Basis="正文与 "+b.Reference+" 条同类回复对照";
                else if(Usage>0)d.Basis="正文和同类用量对照";
                else d.Basis=Structure>0?"仅检查正文结构":"仅有正文，缺少可核验结果";
            }
            if(history>0)names.Add(previous.Count>0?Math.Min(9,previous.Count)+" 次同类核验":"首次通过记录");
            if(indirect>0)names.Add(Structure>0&&Usage>0?"正文及用量对照":Usage>0?"同类用量对照":"正文结构");
            double main=Join(Join(Math.Max(constraint,citation),execution),Join(file,revision));
            double score=Join(Join(main,history),indirect);
            if(!d.Suspect&&failure!=""){
                names.Insert(0,failure);
                // A lone miss can be highly certain as a fact while offering
                // little support for either direction of a performance trend.
                score=Math.Min(.32,score*.55);
                if(r.Status=="需复核"||r.Status=="疑似重复")score=Math.Min(score,(history+Usage)*.55);
                if(m.Claims!=null&&m.Claims.Conflict>0||m.Work!=null&&m.Work.Conflicts>0)score*=.65;
            }
            if(!d.Suspect&&d.Signals.Shift)score*=.7;
            if(!d.Suspect&&(main==0||review!=null&&review.Total>review.Checked[AnswerChecks.Link]&&review.Grounded==0&&review.Checked[AnswerChecks.Request]==0&&m.Facts==null&&
                r.Pass==0&&m.CheckExit<0&&m.NameMatches==0&&m.ParsedDocuments==0&&m.Written==0&&citation==0&&revision==0&&(m.Goals==null||m.Goals.Length==0)))
                score=Math.Min(.36,score);
            d.Reliability=(int)Math.Round(Math.Min(.96,score)*100);
            d.SupportText=names.Count==0?d.Basis:String.Join(" · ",names);
            if(d.OpenNote!="")d.SupportText+="\n"+d.OpenNote;
            if(review!=null&&review.Total>0)d.SupportText+="\n"+review.Detail;
        }

        // May run after the base decision. Never feed a classifier output
        // back into the historical labels or promote it into a red verdict.
        internal static void WithLanguage(Report r){
            var d=r.Result;var m=r.Stats;var a=m.Language;
            if(a==null||d.LocalApplied||!a.Valid()||!Complete(r)||d.Reliability<0)return;
            d.LocalApplied=true;
            string note=a.Summary;
            bool failed=r.Fail>0||m.CheckExit>0||d.Audit!=null&&d.Audit.Failed>0||
                        m.Claims!=null&&m.Claims.Conflict>0||m.Work!=null&&m.Work.Conflicts>0;
            if(!d.Suspect&&!failed&&!r.Fallback){
                bool direct=r.Pass>0||m.CheckExit>=0||d.Audit!=null&&d.Audit.Passed>0||
                    m.NameMatches>0||m.CommitMatch||m.TagMatch||m.ParsedDocuments>0||m.Written>0||m.Citations>0||m.PreviewFiles>0;
                if(a.Concern||a.Copied){
                    d.Reliability=(int)Math.Round(d.Reliability*(direct?.87:.68));
                    d.Basis=note;
                }else if(a.Confirmed&&m.Facts==null){
                    double evidence=1-Math.Exp(-Math.Sqrt(a.Supported+a.CitedAgreement)/6.0);
                    // A corroborated citation cannot double-count its own URL.
                    if(a.CitedAgreement>0&&m.Citations>0)evidence=Math.Max(0,evidence-.26*(1-Math.Exp(-Math.Sqrt(m.Publishers))));
                    d.Reliability=(int)Math.Round(Math.Min(direct?.96:.36,Join(d.Reliability/100.0,evidence))*100);
                    if(!direct)d.Basis=note;
                }else if(!direct&&(a.Hits>0||a.Required!=0)){
                    // A thematic match by itself is not a correctness check.
                    d.Basis=(d.OpenNote!=""?d.OpenNote:note)+"，未核实正误";
                }
            }
            d.SupportText+=(String.IsNullOrEmpty(d.SupportText)?"":"\n")+"本机复核 · "+note;
        }
    }
}
