using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Web.Script.Serialization;

namespace Lens {
    partial class Tests {
        static void ToggleEvidence(LensApp view){
            var button=ArchiveButton(view.UI<StackPanel>("Panel"),"evidence-toggle");
            Verify(button!=null,"evidence disclosure control is available");
            ClickProjectButton(button);
        }
        static Report Scored(Report r){
            new Baseline().Review(r);
            return r;
        }
        static Report FinishedFixture(bool file,bool check,bool structure,bool changeAgain=false,bool conflict=false){
            var m=new Metrics{RootHint="C:/Fixture"};
            if(file)m.FileChange(Receipt("edit","main.cs"));
            if(check)m.CheckCommand(Ran("unit",0,"pytest -q","=== 16 passed in 1.5s ===",cwd:"C:/Fixture"));
            if(changeAgain)m.FileChange(Receipt("edit2","main.cs"));
            var prompt=(structure?"只输出 JSON 对象，":"")+(file?"修改 main.cs，":"")+"运行测试";
            var answer=structure?"{\"ok\":true}":conflict?"本轮 17 项测试全部通过。":"工作已完成。";
            var r=Light(10,answer,m,prompt);r.Project="订单服务";r.At=DateTime.Now.AddMinutes(-2);
            return Scored(r.WithEvent("gpt-6.3-astra"));
        }
        static Report ReferenceTurn(string cmd,string stdout,string answer,string prompt="核对版本和产物",int status=0,
            string cwd="C:/Fixture",bool editAfter=false,string outcome="completed"){
            var stats=new Metrics{RootHint="C:/Fixture"};
            stats.CheckCommand(Ran("reference",status,cmd,stdout,status:outcome,cwd:cwd));
            if(editAfter)stats.FileChange(Receipt("edited","output.zip"));
            return Scored(Light(8,answer,stats,prompt));
        }
        static void ReferenceTests(){
            const string hash="0abc1238aabb2211cc4433004111abcd092735f4";
            const string cmd="git rev-parse HEAD",reply="已提交 \x60"+"0abc123"+"\x60。";
            var yes=ReferenceTurn(cmd,hash,reply);
            var no=ReferenceTurn(cmd,hash,"已提交 0abc124。");
            Verify(yes.Stats.CommitMatch&&!no.Stats.CommitMatch&&yes.Result.Reliability>no.Result.Reliability,"only a matching commit prefix boosts support");
            Verify(ReferenceTurn("git commit -m fix","[main 0abc123] fix",reply).Stats.CommitMatch,"completed git commit");
            Verify(!ReferenceTurn(cmd,hash,"提交 0abc1239。").Stats.CommitMatch,"the entire claimed abbreviation must match");
            Verify(!ReferenceTurn(cmd,hash,reply,prompt:"看看提交 0abc123").Stats.CommitMatch,"repeating the user-provided value is not a new fact");
            Verify(!ReferenceTurn(cmd,hash,reply,status:1).Stats.CommitMatch&&!ReferenceTurn(cmd,hash,reply,outcome:"failed").Stats.CommitMatch,"failed commands and inconsistent status are ignored");
            Verify(!ReferenceTurn(cmd,hash,reply,cwd:"C:/OtherProject").Stats.CommitMatch,"unrelated workspaces are not supporting evidence");
            Verify(!ReferenceTurn(cmd,hash,reply,editAfter:true).Stats.CommitMatch,"discard previous references on later edits");
            Verify(!ReferenceTurn(cmd+"; Write-Output '"+hash+"'",hash,reply).Stats.CommitMatch&&
                !ReferenceTurn("Get-Content release.log",hash,reply).Stats.CommitMatch,"an echo or transcript is not a receipt");
            Verify(ReferenceTurn("git describe --tags --exact-match","v1.2.3","版本 1.2.3 已就绪").Stats.TagMatch,"reported tag matches the version in the response");
            Verify(!ReferenceTurn("git describe --tags","v1.2.3-8-g0abc123","版本 1.2.3 已就绪").Stats.TagMatch,"not exactly the tag");
            const string query="Get-Item output.zip | Select-Object Name,Length";
            const string listing="Name Length\n---- ------\noutput.zip 82734\nout.exe 99128";
            var one=ReferenceTurn(query,listing,"文件 \x60output.zip\x60。");
            var repeated=ReferenceTurn(query,listing,"文件 \x60output.zip\x60。\n文件 \x60output.zip\x60。");
            var two=ReferenceTurn(query,listing,"文件 \x60output.zip\x60 和 [out.exe](C:/Fixture/out.exe)。");
            Verify(one.Stats.NameMatches==1&&repeated.Stats.NameMatches==1&&two.Stats.NameMatches==2,"distinct non-empty files only");
            Verify(!one.Result.Suspect&&one.Result.Audit==null&&one.Result.Reliability<25,"a matching name alone cannot validate an explicit delivery");
            Verify(ReferenceTurn(query,listing.Replace("82734","0"),"文件 output.zip。").Stats.NameMatches==0,"zero-byte artifact not credited");
            Verify(ReferenceTurn(query,"output.zip 900","文件 output.zip。").Stats.NameMatches==0,"no size table header, no credit");
            Verify(ReferenceTurn(query,listing,"文件 output.zip。",editAfter:true).Stats.NameMatches==0,"stale listing ignored");
            Verify(ReferenceTurn(query,listing,"文件 output.zip。",cwd:"C:/FixtureOther").Stats.NameMatches==0,"sibling folder prefix does not qualify");
            Verify(ReferenceTurn(query,"FullName Length\nC:/Other/output.zip 12","文件 output.zip。").Stats.NameMatches==0,"full path outside project ignored");
            var combined=new Metrics{RootHint="C:/Fixture"};
            combined.CheckCommand(Ran("ref",0,cmd,hash,cwd:"C:/Fixture"));
            combined.CheckCommand(Ran("list",0,query,listing,cwd:"C:/Fixture"));
            var joined=Scored(Light(9,reply+" 文件 output.zip。",combined));
            Verify(joined.Stats.NameMatches==1&&joined.Stats.CommitMatch&&joined.Result.Reliability>yes.Result.Reliability,"commit and listing support one conclusion");
            var json=new JavaScriptSerializer();
            string record=json.Serialize(new ProjectArchive.Item(joined));
            Verify(!record.Contains("output.zip")&&!record.Contains("0abc123")&&!record.Contains("Fixture")&&
                !record.Contains("82734")&&!record.Contains("rev-parse")&&!record.Contains("ref/"),"reference text, path and digests never enter the archive");
        }
        // Exhaustive eight-response continuations after ten correct answers.
        // Weights model independent outcomes, not observed customer error rates.
        static void SummaryStudy(){
            var good=Enumerable.Range(0,18).Select(n=>Passive(n,true)).ToArray();
            var bad=Enumerable.Range(0,18).Select(n=>Passive(n,false)).ToArray();
            var rates=new[]{.1,.6};
            var results=new double[2,3];
            for(int seq=0;seq<256;seq++){
                var history=new Baseline();
                int misses=0;bool earlier=false,sensitive=false,now=false;
                for(int t=0;t<18;t++){
                    bool fail=t>=10&&(seq&(1<<(t-10)))!=0;
                    if(fail)misses++;
                    var item=(fail?bad:good)[t].Copy();
                    history.Review(item);
                    earlier|=item.Result.Verdict=="疑似降智";
                    now|=LensApp.Suspect(item);
                    sensitive|=now||item.Result.Signals.Shift;
                }
                for(int k=0;k<rates.Length;k++){
                    double weight=Math.Pow(rates[k],misses)*Math.Pow(1-rates[k],8-misses);
                    if(earlier)results[k,0]+=weight;
                    if(sensitive)results[k,1]+=weight;
                    if(now)results[k,2]+=weight;
                }
            }
            Verify(results[0,2]<.007&&results[0,2]<results[0,1]&&results[1,2]>results[1,0],"warm synthetic series improves sensitivity while limiting sporadic alerts");
            for(int k=0;k<rates.Length;k++)
                Console.WriteLine("Synthetic 10 correct, then 8 independent trials at {0:F0}% error, any alert old {1:F4}% sensitive {2:F4}% current {3:F4}%",
                    rates[k]*100,results[k,0]*100,results[k,1]*100,results[k,2]*100);
        }
        static void SummaryTests(){
            SummaryStudy();
            ReferenceTests();
            Verify(Check("请计算 1 加 2 等于多少？","2 + 1 = 3。").Pass==1&&Check("1+2","答案是4").Fail==1,"unambiguous equations and short numeric answers are verifiable");
            Verify(Check("7 减 2","2-7=-5").Pass==0&&Check("123+2只要数字","答案是125").Pass==0,"wrong expression or extra text does not earn a pass");
            Verify(Check("2026-12-25是周几","不是星期四").Fail==0&&Check("2026-12-25是周几","可能是周五").Pass==0,"negation and uncertainty are not scored as an asserted date");
            Verify(Check("３+４","７").Fail==0&&Check("۳+۴","۷").Pass==0,"unrecognized digit alphabets cannot throw or count as failures");
            var exit=CheckedRun(1,"pytest -q","");
            var report=FinishedFixture(false,true,false);
            var files=FinishedFixture(true,false,false);
            var both=FinishedFixture(true,true,false);
            var all=FinishedFixture(true,true,true);
            var stale=FinishedFixture(true,true,false,true);
            var conflict=FinishedFixture(true,true,false,false,true);
            Verify(report.Result.Reliability>exit.Result.Reliability&&report.Stats.Work.PassedCases==16,"a concrete test report strengthens one command result");
            Verify(files.Result.Reliability>0&&both.Result.Reliability>Math.Max(report.Result.Reliability,files.Result.Reliability),"file and execution outcomes both contribute");
            Verify(all.Result.Reliability>both.Result.Reliability&&all.Result.Reliability<100,"another independent requirement adds bounded support");
            Verify(stale.Stats.CheckExit<0&&stale.Result.Reliability<both.Result.Reliability,"a post-test edit invalidates verification credit");
            Verify(conflict.Stats.Claims!=null&&conflict.Stats.Claims.Conflict>0&&conflict.Result.Reliability<both.Result.Reliability,"contradictory claims cannot earn independent support");
            var echoed=CheckedRun(1,"pytest -q","=== 16 passed in 1.5s ===",0,"16 项测试通过。");
            var repeat=new Metrics();
            for(int i=1;i<=5;i++)repeat.CheckCommand(Ran("t"+i,0,"pytest -q","=== 16 passed in 1.5s ==="));
            var same=Scored(Light(10,"16 项测试通过。",repeat,"运行测试"));
            Verify(report.Result.Reliability==echoed.Result.Reliability&&echoed.Result.Reliability==same.Result.Reliability,"one report, its echo and reruns count only once");
            var skip=CheckedRun(1,"pytest -q","=== 6 skipped in 1.5s ===");
            Verify(skip.Result.Reliability<exit.Result.Reliability,"a skipped suite provides no command support");
            var mixed=CheckedRun(1,"pytest -q","=== 16 passed, 84 skipped in 1.5s ===");
            Verify(mixed.Result.Reliability<report.Result.Reliability,"ignored tests cannot improve confidence");
            var fail=CheckedRun(1,"pytest -q","=== 2 failed in 1s ===",1);
            Verify(LensApp.Headline(fail)=="未见降智"&&fail.Result.Reliability<report.Result.Reliability&&LensApp.Warning(fail),"an isolated failed suite is an archived fact, not a model trend");
            var normal=new LensApp(true);normal.Accept(all);
            Render(normal,"summary");
            Verify(normal.UI<TextBlock>("Verdict").Text=="未见降智"&&normal.UI<TextBlock>("Type").Text=="置信度  "+all.Result.Level&&
                normal.UI<TextBlock>("Reason").Visibility==Visibility.Collapsed&&normal.window.FindName("RiskScore")==null&&normal.window.FindName("ModelState")==null,"only one conclusion and confidence above the fold");
            Verify(normal.UI<StackPanel>("ProjectBox").Visibility==Visibility.Collapsed,"single healthy completed project is not duplicated");
            ClickProjectButton(normal.UI<Button>("Projects"));
            Verify(normal.UI<StackPanel>("ProjectBox").Visibility==Visibility.Visible,"single completed project remains a click away");
            ClickProjectButton(normal.UI<Button>("Projects"));
            ClickProjectButton(normal.UI<Button>("Mini"));Render(normal,"summary-mini");
            Verify(normal.UI<TextBlock>("Brand").Text=="未见降智"&&normal.UI<TextBlock>("State").Text=="置信度 "+all.Result.Level,"compact mode matches full window");
            ClickProjectButton(normal.UI<Button>("Mini"));
            normal.Open("details");Render(normal,"summary-details");
            Verify(DetailsText(normal).Contains("判断依据")&&DetailsText(normal).Contains("16 项测试通过")&&DetailsText(normal).Contains("调用模型"),"details carry receipts and model, not a second decision");
            Verify(!DetailsText(normal).Contains("测试报告"),"advanced metrics are hidden until requested");
            ToggleEvidence(normal);
            Verify(DetailsText(normal).Contains("测试报告")&&DetailsText(normal).Contains("任务验收"),"expanded evidence belongs to this reply");
            ToggleEvidence(normal);
            Verify(!DetailsText(normal).Contains("测试报告"),"evidence closes without another status");
            foreach(var source in new[]{"网页","桌面","Codex"}){
                var s=Scored(Light(1,"一则简短回复。",null,"说个故事",source));
                Verify(LensApp.Headline(s)=="未见降智"&&s.Result.Reliability>=0&&s.Result.Reliability<20,"short answers get one low-support label on "+source);
                var missing=s.Copy();missing.MetadataOnly=true;Scored(missing);
                Verify(LensApp.Headline(missing)=="等待正文"&&missing.Result.Reliability<0,"no score for metadata on "+source);
                var gone=s.Copy();gone.Partial=true;Scored(gone);
                Verify(LensApp.Headline(gone)=="回复中断"&&gone.Result.Reliability<0,"incomplete reply not assessed on "+source);
                var running=s.Copy();running.Live=true;running.At=DateTime.Now;Scored(running);
                Verify(LensApp.Headline(running)=="正在生成"&&running.Result.Reliability<0,"no score during generation on "+source);
            }
            foreach(var queries in new[]{new[]{"1+2","请计算 02 + 001 等于多少？只要数字","算一下2+1="},
                new[]{"2026年12月1日是星期几？","请问2026/12/01周几","2026-12-1周几？"}}){
                var ids=queries.Select(q=>{var m=new Metrics();TaskSignals.Read(m,q);return m.TaskKey;});
                Verify(ids.Distinct().Count()==1,"alternate phrasings of a fixed problem are dependent");
            }
            var pendingView=new LensApp(true);
            var pending=Passive(20,false);
            pending.Stats.Finished=false;
            pendingView.Accept(pending);
            Verify(pendingView.UI<TextBlock>("Verdict").Text=="正在生成"&&pendingView.UI<TextBlock>("Type").Text==""&&
                pending.Result.Reliability<0&&!pendingView.archive.Flags.Any(),"partial Codex events do not receive a score or leave a permanent warning");
            var final=Passive(20,true);pendingView.Accept(final);
            Verify(pendingView.UI<TextBlock>("Verdict").Text=="未见降智"&&final.Result.Reliability>0&&pendingView.baseline.Total==1,"completion replaces the provisional message and is learned exactly once");
            var reused=new Baseline();
            int firstScore=-1;
            for(int i=0;i<12;i++){
                var q=Passive(0,true);q.Id="reused/"+i;q.At=q.At.AddMinutes(i);
                q.Stats.Output=700;q.Stats.Reason=420;q.Stats.Visible=280;q.Stats.First=120;q.Stats.Generation=700;
                reused.Review(q);
                if(i==0)firstScore=q.Result.Reliability;
                Verify(q.Result.Reliability==firstScore,"duplicate objective answers cannot return through token history");
            }
            var duplicates=new Baseline();var archive=new LensApp(true);
            Report recent=null;
            for(int i=0;i<6;i++){
                var copy=Passive(0,false);copy.Id="repeat"+i;copy.At=copy.At.AddMinutes(i);duplicates.Review(copy);
                Verify(!copy.Result.Suspect,"repeating the same problem never creates an independent warning");
                recent=Passive(i,false);archive.Accept(recent);
                Verify(recent.Result.Suspect==(i>=2),"three independent severe objective misses can trigger without a healthy baseline at "+i+" got "+recent.Result.Suspect+" "+recent.Result.Verdict+" "+recent.Result.Trend+" "+recent.Result.SupportText);
            }
            Verify(archive.UI<TextBlock>("Verdict").Text=="疑似降智"&&archive.UI<TextBlock>("Verdict").Foreground.ToString()=="#FFFF8087"&&
                archive.UI<TextBlock>("Type").Text.Contains(recent.Result.Level),"clear red alert plus a single confidence score");
            var json=new JavaScriptSerializer();
            var saved=json.Deserialize<ProjectArchive.Item>(json.Serialize(new ProjectArchive.Item(recent))).Restore(recent.SessionKey);
            Verify(LensApp.Headline(saved)=="疑似降智"&&LensApp.Warning(saved)&&saved.Result.Basis==recent.Result.Basis&&saved.Result.Level==recent.Result.Level,"absolute alert survives archive round trip");
            var old=new ProjectArchive.Item(recent){Title="疑似降智",Basis=null,Suspect=false};
            Verify(LensApp.Headline(old.Restore(recent.SessionKey))=="疑似降智","old alert remains readable");
            var weak=recent.Copy();weak.Result=new Decision{Verdict="校验异常",Tone="alert",Risk=99};
            archive.archive.Observe(weak);
            Verify(LensApp.Suspect(archive.archive.Flags.Single(row=>row.RecordKey==recent.RecordKey)),"a partial replay cannot weaken a stored alert");
            var recovered=Passive(6,true);archive.Accept(recovered);
            Verify(LensApp.Headline(recovered)=="未见降智"&&archive.archive.Flags.Any(r=>r.RecordKey==recent.RecordKey),"a recovery does not erase the previous alert");
            var secondary=new LensApp(true);
            secondary.Accept(all.Copy());
            var project=ProjectReport("前端构建","one","answer",40,6);secondary.Accept(project);
            for(int i=0;i<6;i++){var p=Passive(i,i<3);p.Project="数据核对";p.At=DateTime.Now.AddSeconds(-30+i);secondary.Accept(p);}
            secondary.Accept(ProjectReport("文档工具","two","answer",60,12,true));
            Render(secondary,"summary-multi");
            var rows=secondary.UI<StackPanel>("ProjectList").Children.OfType<Button>().Select(ProjectText).ToArray();
            Verify(rows.Any(line=>line.Contains("未见降智")&&line.Contains("/100"))&&rows.Any(line=>line.Contains("疑似降智")&&line.Contains("/100")),"each completed project has a verdict and score");
            Verify(rows.All(line=>!line.Contains("本条校验")&&!line.Contains("返工")),"diagnostic labels stay off project rows");
            var aged=new Baseline();
            for(int i=0;i<3;i++){
                var p=Passive(i,false);p.At=p.At.AddDays(i*9-18);aged.Review(p);
                Verify(!p.Result.Suspect,"three scattered failures months apart cannot trip the absolute threshold");
            }
            Console.WriteLine("PASS shared two-outcome summary and grouped support, exit "+exit.Result.Level+
                ", report "+report.Result.Level+", plus files "+both.Result.Level+", plus rule "+all.Result.Level);
        }
    }
}
