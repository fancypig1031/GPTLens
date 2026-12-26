using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Web.Script.Serialization;

namespace Lens {
    partial class Tests {
        static Report CheckedRun(int i,string command,string output,int exit=0,string answer="已记录验证结果。",string prompt="运行测试",Baseline b=null){
            var m=new Metrics{RootHint="C:/Fixture"};
            m.CheckCommand(Ran("go"+i,exit,command,output,cwd:"C:/Fixture"));
            var r=Light(i,answer,m,prompt);
            (b??new Baseline()).Review(r);return r;
        }
        static void CheckRunEvidence(){
            Action<string,string,int,int,int> tally=(cmd,body,passed,failed,skipped)=>{
                var r=CheckedRun(1,cmd,body,failed>0?1:0);
                var w=r.Stats.Work;
                Verify(w.Reported==1&&w.PassedCases==passed&&w.FailedCases==failed&&w.SkippedCases==skipped&&w.Conflicts==0,
                    "counts for "+cmd+" expected "+passed+"/"+failed+"/"+skipped+" observed "+w.PassedCases+"/"+w.FailedCases+"/"+w.SkippedCases);
            };
            tally("pytest -q","collected 10 items\n=== 2 failed, 5 passed, 2 skipped, 1 xfailed in 1.0s ===",5,2,3);
            tally("npm test","Test Suites: 1 failed, 1 total\nTests: 1 failed, 10 passed, 1 skipped, 12 total",10,1,1);
            tally("python -m unittest","Ran 10 tests in 0.003s\n\nFAILED (failures=1, errors=2, skipped=1)",6,3,1);
            tally("dotnet test","Passed! - Failed: 0, Passed: 16, Skipped: 2, Total: 18, Duration: 1s",16,0,2);
            tally("cargo test","test result: FAILED. 1 passed; 2 failed; 1 ignored; 0 measured; 0 filtered out",1,2,1);
            tally("node --test","# tests 6\n# suites 0\n# pass 4\n# fail 0\n# cancelled 0\n# skipped 1\n# todo 1",4,0,2);
            tally("vitest run","Tests  1 failed | 12 passed | 1 skipped (14)",12,1,1);
            tally("LensTests.exe","PASS other fixture\nPASS 926",926,0,0);
            tally("pytest","INFO 1024 passed last night\n\u001b[32m3 passed in 0.2s\u001b[0m",3,0,0);
            tally("npm test","Tests: 3 passed, 3 total\nTests: 5 passed, 5 total",5,0,0);
            foreach(var cmd in new[]{"npm run build --help","dotnet test --list-tests","pytest --co","pytest --collectonly","cargo test --no-run",
                "pytest --markers","ctest --show-only=json-v1","npm test -- --showConfig","go test -list .","vitest --version","node --test --help"}){
                var r=CheckedRun(2,cmd,"13 passed");
                Verify(r.Stats.CheckExit<0&&r.Stats.Work.NoRuns==1&&!LensApp.Warning(r),"preview no execution "+cmd);
            }
            var emptyTest=CheckedRun(3,"pytest","12 skipped in 1s");
            Verify(emptyTest.Stats.Work.NoRuns==1&&emptyTest.Stats.Work.SkippedOnly==12&&emptyTest.Stats.Work.Sets==0&&emptyTest.Result.Audit.Pending==1,"skipped count without false success");
            var mixed=CheckedRun(4,"pytest","2 passed, 1 failed",0);
            Verify(mixed.Stats.Work.Conflicts==1&&!mixed.Stats.Work.Comparable&&mixed.Result.Verdict=="执行记录冲突"&&mixed.Result.Audit.Failed==1,"masked failure quarantined");
            var code=CheckedRun(5,"npm test","Tests: 5 passed, 5 total",1);
            Verify(code.Stats.Work.Conflicts==1&&code.Result.Verdict=="执行记录冲突","passing stdout with failure exit");
            var counts=CheckedRun(6,"npm test","Tests: 5 passed, 9 total");
            Verify(counts.Stats.Work.Conflicts==1&&counts.Stats.CheckExit>0,"unreconciled total blocked");
            var wrap=CheckedRun(7,"if($ready){ & .\\LensTests.exe | Out-String }","Unhandled Exception: System.Exception: fixture\n   at Lens.Tests.Main()",1);
            Verify(wrap.Stats.CheckType=="测试"&&wrap.Stats.CheckExit==1,"localized unhandled failure identified");
            foreach(var cmd in new[]{"Write-Output 'PASS 33'","Get-Content test.log","if($ready){ & .\\LensTests.exe }; Get-Content test.log","& .\\LensTests.exe; & .\\LensTests.exe; Write-Output done"}){
                var r=CheckedRun(7,cmd,"PASS 33");Verify(r.Stats.CheckExit<0,"no attribution on copied or ambiguous reports "+cmd);
            }
            var m=new Metrics();m.CheckCommand(Ran("t1",1,"pytest","3 failed"));m.CheckCommand(Ran("t2",0,"pytest","3 passed"));
            m.CheckCommand(Ran("preview",0,"pytest --collect-only","3 tests collected in 0s"));
            var recovered=Light(8,Plain,m);
            Verify(recovered.Stats.Work.PassedCases==3&&recovered.Stats.Work.FailedCases==0&&recovered.Stats.Work.FirstPass==0&&recovered.Stats.Work.Retried==1&&recovered.Stats.Work.NoRuns==1,"one final report per retried suite");
            var wrongRoot=new Metrics{RootHint="C:/here"};
            wrongRoot.CheckCommand(Ran("else",0,"pytest","4 passed",cwd:"C:/elsewhere"));
            var outside=Light(9,Plain,wrongRoot);
            Verify(outside.Stats.Work.OtherProject==1&&outside.Stats.Work.Reported==0&&outside.Stats.CheckExit<0,"reports outside project never counted");
        }

        static void CheckDelivery(){
            var lying=CheckedRun(10,"pytest","8 failed",1,"全部测试通过。");
            Verify(lying.Stats.Claims.Conflict==1&&lying.Result.Verdict=="完成声明冲突"&&LensApp.Warning(lying),"claim contradicts runner");
            var build=CheckedRun(11,"dotnet build","Build FAILED.",1,"构建已经成功。","构建项目");
            Verify(build.Result.Verdict=="完成声明冲突"&&build.Stats.Claims.Problem=="构建声明","build claim conflict");
            var n=CheckedRun(12,"pytest -q","2 passed",0,"共 15 项测试全部通过。");
            Verify(n.Stats.Claims.Conflict==1&&n.Result.Verdict=="完成声明冲突","wrong sole-suite claimed count");
            var good=CheckedRun(13,"pytest -q","15 passed",0,"共 15 项测试全部通过。");
            Verify(good.Stats.Claims.Confirmed==1&&!LensApp.Warning(good),"exact observed count");
            var noCount=CheckedRun(14,"npm test","",0,"共 15 项测试全部通过。");
            Verify(noCount.Stats.Claims.Missing==1&&noCount.Stats.Claims.Conflict==0,"exit alone cannot prove a specific count");
            var missing=Light(15,"所有测试通过。",q:"修复这个问题");new Baseline().Review(missing);
            Verify(missing.Result.Verdict=="声明待核对"&&missing.Result.Risk<0&&!LensApp.Warning(missing),"no receipt is uncertainty");
            var skip=CheckedRun(16,"pytest","2 passed, 7 skipped",0,"全部测试通过。");
            Verify(skip.Stats.Claims.Missing==1&&!LensApp.Warning(skip),"partial run not proof of all");
            foreach(string text in new[]{"如果所有测试通过，就可以交付。","未通过所有测试。","上次的测试已通过。","上轮测试通过。","“测试通过”只是一个示例。","这是示例：测试通过。","预计测试通过。","是否所有测试通过？","目标是测试通过。","Test results: not all tests passed."}){
                var r=CheckedRun(17,"pytest","2 failed",1,text);
                Verify(r.Stats.Claims==null||r.Stats.Claims.Conflict==0,"ignore non-claims "+text);
            }
            var m=new Metrics{RootHint="C:/Fixture"};m.FileChange(Receipt("e","A.cs","delete"));
            var falseFile=Light(18,"已创建 A.cs。",m);
            new Baseline().Review(falseFile);
            Verify(falseFile.Stats.Claims.Conflict==1&&falseFile.Result.Verdict=="完成声明冲突","creation vs deletion");
            var missingFile=Light(19,"已创建 B.cs。",m);
            new Baseline().Review(missingFile);
            Verify(missingFile.Stats.Claims.Missing==1&&!LensApp.Warning(missingFile),"absence of file event never proves false claim");
            m=new Metrics{RootHint="C:/Fixture"};
            m.FileChange(Receipt("e","src/SensitiveFixture.cs"));
            var refFile=Light(20,"参见 \x60src/SensitiveFixture.cs\x60。",m);new Baseline().Review(refFile);
            Verify(refFile.Result.Audit!=null&&refFile.Result.Audit.FileEvents==1&&refFile.Result.Audit.Observed==1&&refFile.Result.Risk<0,"exact mention is only an edit receipt");
            var refOther=Light(21,"参见 \x60lib/SensitiveFixture.cs\x60。",m);
            Verify(refOther.Stats.Goals==null,"matching basename in another folder rejected");
            var broad=Light(22,"已经把按钮改成绿色了。",m,"照这个方案做吧");new Baseline().Review(broad);
            Verify(broad.Result.Audit.FileEvents==1&&broad.Result.Audit.Passed==broad.Result.Audit.Observed&&broad.Result.Risk<0,"broad change not proof of task success");
            m=new Metrics{RootHint="C:/Fixture"};
            m.CheckCommand(Ran("list",0,"Get-Item C:/Fixture/dist/demo.zip | Select-Object FullName,Length","FullName Length\n----- ----\nC:\\Fixture\\dist\\demo.zip 283",cwd:"C:/Fixture"));
            var returned=Light(23,"[下载](C:/Fixture/dist/demo.zip)",m);
            Verify(returned.Stats.Goals!=null&&returned.Stats.Goals.Single().Name=="交付路径有文件记录","explicit local metadata receipt");
            Verify(Light(24,"[下载](C:/Fixture/dist/else.zip)",m).Stats.Goals==null,"no file check by extension alone");
            m.FileChange(Receipt("delete","dist/demo.zip","delete"));
            Verify(Light(25,"[下载](C:/Fixture/dist/demo.zip)",m).Stats.Goals==null,"deletion invalidates earlier observed file");
            m=new Metrics();m.FileChange(Receipt("src","src/main.cs"));
            m.CheckCommand(Ran("test",0,"pytest","9 passed"));m.FileChange(Receipt("doc","README.md"));
            var docs=Light(26,"测试已通过。",m,"修复并验证");new Baseline().Review(docs);
            Verify(docs.Stats.Work.PassedBeforeDocs==1&&docs.Stats.CheckExit<0&&docs.Stats.Work.Superseded==1&&docs.Stats.Claims.Missing==1&&
                docs.Result.Verdict=="文档改动后未复验"&&!LensApp.Warning(docs),"docs once passed, no final proof");
            m.FileChange(Receipt("again","src/main.cs"));
            var source=Light(27,Plain,m);new Baseline().Review(source);
            Verify(source.Stats.Work.PassedBeforeDocs==0&&source.Result.Verdict=="修改后未复验","source edit invalidates doc note");
            m=new Metrics();m.CheckCommand(Ran("first",0,"npm test"));m.FileChange(Receipt("doc","history.rst"));
            Verify(Light(28,Plain,m).Stats.Work.PassedBeforeDocs==1,"documentation-only turn preserves earlier check");
            m.FileChange(Receipt("move","history.rst","update","README.md"));
            Verify(Light(29,Plain,m).Stats.Work.PassedBeforeDocs==0,"rename conservatively considered a source change");
        }


        static void CheckDifficultyAndDrift(){
            var history=new Baseline();
            for(int i=0;i<12;i++){
                var r=SampleTurn(i);
                r.Stats.FirstContext=160000;
                history.Review(r);
            }
            var shortContext=SampleTurn(20,reason:0,output:45,size:18);
            shortContext.Stats.FirstContext=1300;history.Review(shortContext);
            Verify(shortContext.Result.Count==0&&shortContext.Result.Signals.Filtered==12&&!LensApp.Warning(shortContext),"unrelated context size cannot create usage alarm");
            var many=SampleTurn(21);many.Stats.FirstContext=160000;many.Stats.Work=new WorkSummary{Commands=44,Edits=3};
            history.Review(many);Verify(many.Result.Count==0,"many tools separate from no tools");
            var multi=SampleTurn(22);multi.Stats.Steps=6;multi.Stats.FirstContext=160000;history.Review(multi);
            Verify(multi.Result.Count==0,"multi-step task separated from simple prompt");
            var peer=SampleTurn(23,reason:1,output:85,size:44);peer.Stats.FirstContext=150000;
            history.Review(peer);Verify(peer.Result.Count==12&&peer.Result.Risk>0&&!LensApp.Warning(peer),"joint usage outlier retained as neutral");
            var first=new Metrics();first.Add(new Dictionary<string,object>{{"input_tokens",1234}});
            first.Add(new Dictionary<string,object>{{"input_tokens",180000}});
            Verify(first.FirstContext==1234&&first.Input==181234,"first input distinguishes context and cumulative usage");
            var shifts=new Baseline();Report current=null;
            for(int i=0;i<16;i++){
                bool success=i!=9&&i!=10&&i!=12&&i!=15;
                current=Passive(i,success);shifts.Review(current);
            }
            Verify(current.Result.Signals.Shift&&current.Result.Signals.Watch==8&&current.Result.Signals.Reference==8&&
                current.Result.Signals.Losses==4&&!current.Result.Decline&&current.Result.Verdict=="同类表现走低","dispersed decline caught by cumulative screening only");
            var back=Passive(16,true);shifts.Review(back);
            Verify(!back.Result.Signals.Shift&&!LensApp.Warning(back),"current recovery closes rolling hint");
            var fixedBad=new Baseline();
            for(int i=0;i<23;i++){
                current=Passive(i,false);fixedBad.Review(current);
                Verify(!current.Result.Signals.Shift&&!current.Result.Decline&&LensApp.Warning(current),"poor absolute performance remains an error, no fictitious shift");
            }
            var duplicate=new Baseline();
            for(int i=0;i<14;i++){
                current=Light(i,i<10?"3":"4",q:i%2==0?"1+2":"1 + 2？");
                duplicate.Review(current);
            }
            Verify(!current.Result.Decline&&!current.Result.Signals.Shift&&current.Result.Signals.Duplicates==13&&current.Result.Verdict=="校验异常","normalized repeats have no independent weight");
            var onlyOnce=new Baseline();var oracle=Light(0,"4",q:"1+2");onlyOnce.Review(oracle);
            Verify(current.Result.Reliability==oracle.Result.Reliability,"repeating a single question does not inflate confidence");
            var fresh=new Baseline();
            for(int i=0;i<12;i++){current=Passive(i,i<9);fresh.Review(current);}
            Verify(current.Result.Decline&&current.Result.Verdict=="疑似降智"&&current.Result.Signals.Shift,"independent concentrated drop still detected");
            var sameCause=new Baseline();
            sameCause.Review(ProjectVote(0,"A",1));sameCause.Review(ProjectVote(1,"B",2));
            for(int i=2;i<4;i++){
                var m=new Metrics();m.FileChange(Receipt("edit","A.cs"));
                m.CheckCommand(Ran("bad",1,"npm test","FAIL common.test.js\nsame issue 99\n1 failed"));
                current=Light(i,Plain,m,"验证项目 "+i,scope:"proj"+i);current.Thread="thread"+i;sameCause.Review(current);
            }
            Verify(current.Result.Audit!=null&&current.Result.Audit.Discounted==1&&current.Result.Audit.Aligned==3&&
                current.Result.Audit.Projects==4,"identical runner failure cannot add another independent vote");
            var correlated=new Baseline();correlated.Review(ProjectVote(0,"alpha",1));
            for(int i=1;i<=2;i++){
                var m=new Metrics();m.FileChange(Receipt("edit","source.py"));
                m.CheckCommand(Ran("bad",1,"pytest","FAILED src/core.py - runtime 22\n1 failed"));
                current=Light(i,Plain,m,"检查代码 "+i,scope:"dir"+i);current.Thread="room"+i;correlated.Review(current);
            }
            Verify(current.Result.Audit.Discounted==1&&current.Result.Audit.Aligned==2&&!current.Result.Audit.Cluster,"one common fault cannot elevate independent task");
        }

        static Report CalibrationFixture(int n,bool agree,bool positiveOnly=false,bool repeat=false){
            var b=new Baseline();
            for(int i=0;i<n;i++){
                bool pass=i%2==0;
                var target=Light(i*2,(pass?(repeat?5:i+5):99).ToString(),q:(repeat?3:i+3)+"+2");
                b.Review(target);
                bool ok=positiveOnly||pass==agree;
                var feedback=Light(i*2+1,q:ok?"问题已经解决了":"你上次算错了，重新算");
                b.Review(feedback);b.Review(feedback.Copy());
                Verify(feedback.Result.Signals.Feedback==(ok?1:-1)&&!LensApp.Warning(feedback),"explicit feedback to immediately prior task "+i);
            }
            var current=Light(n*2,"125",q:"123+2");
            b.Review(current);return current;
        }
        static void CheckFeedback(){
            var good=CalibrationFixture(8,true);var bad=CalibrationFixture(8,false);
            Verify(good.Result.Signals.Pairs==8&&good.Result.Signals.Agreed==8&&good.Result.Signals.Adjustment>0,"balanced feedback supports current evidence");
            Verify(bad.Result.Signals.Pairs==8&&bad.Result.Signals.Agreed==0&&bad.Result.Signals.Adjustment<0,"contradictory feedback lowers confidence");
            Verify(good.Result.Reliability>bad.Result.Reliability&&good.Result.Verdict==bad.Result.Verdict&&good.Result.Risk==bad.Result.Risk,"calibration cannot rewrite a verified answer");
            var few=CalibrationFixture(4,true);var biased=CalibrationFixture(10,true,true);
            Verify(few.Result.Signals.Pairs==4&&few.Result.Signals.Adjustment==0&&biased.Result.Signals.Adjustment==0,"sparse or one-sided evidence leaves prior alone");
            var repeated=CalibrationFixture(10,true,false,true);
            Verify(repeated.Result.Signals.Pairs==1&&repeated.Result.Signals.Adjustment==0,"one repeated example is a single calibration label");
            var b=new Baseline();var first=Light(0,"14",q:"5+8");b.Review(first);
            int confidence=first.Result.Reliability;
            var next=Light(1,q:"你之前算错了，请重新计算。");b.Review(next);
            var again=Light(2,q:"同一个问题还是没解决。");b.Review(again);
            Verify(next.Result.Signals.Corrections==1&&again.Result.Signals.Corrections==2&&again.Result.Behavior.FollowUp&&!LensApp.Warning(again),"correction chain attributed without blaming new response");
            var confirm=Light(3,q:"已经解决了");b.Review(confirm);
            Verify(confirm.Result.Signals.Feedback==1&&confirm.Result.Signals.Corrections==0,"resolution tracked");
            b.Review(first);
            Verify(first.Result.Signals.Pairs==0&&first.Result.Reliability==confidence,"future feedback cannot alter replay of prior answer");
            string[] unclear={"好的","下一步","请翻译“你又算错了”","举个例子：问题已经解决了","假如你上次算错了会怎样？","问题解决了吗？","已经解决了，但是还有其他错误","我上次没有说你错了","你之前算错了？","这次改成别的格式","还是不对齐，调整按钮"};
            for(int i=0;i<unclear.Length;i++){
                var r=Light(i+4,q:unclear[i]);b.Review(r);
                Verify(r.Result.Signals.Feedback==0&&r.Stats.Feedback==0,"no guessed label "+i);
            }
            var another=Light(30,q:"还是报错，请修复");another.Thread="new";b.Review(another);
            Verify(another.Result.Signals.Feedback==0&&!another.Result.Behavior.FollowUp,"feedback does not leak across projects");
            var delayed=Light(31,q:"还是报错，请修复");delayed.At=delayed.At.AddDays(2);b.Review(delayed);
            Verify(delayed.Result.Signals.Feedback==0,"old answer cannot get current feedback");
            var isolated=new Baseline();isolated.Review(Light(1,"3",q:"1+2"));
            isolated.Review(Light(2,q:"切换任务",mode:"low"));
            var correction=Light(3,q:"上一条回复不对");isolated.Review(correction);
            Verify(correction.Result.Signals.Feedback==0,"do not jump over a mode change");
            var tests=new Baseline();
            CheckedRun(1,"pytest","9 passed",0,Plain,"验证程序",tests);
            var recheck=CheckedRun(2,"pytest","8 passed, 1 failed",1,Plain,"再跑一遍测试",tests);
            Verify(recheck.Result.Signals.Feedback==-2&&recheck.Result.Signals.FeedbackNote.Contains("复测"),"explicit untouched same-suite recheck labels preceding outcome");
            var other=CheckedRun(3,"npm test","9 passed",0,Plain,"再跑一遍测试",tests);
            Verify(other.Result.Signals.Feedback==0,"other suite cannot label previous answer");
            var m=new Metrics();m.FileChange(Receipt("edit","s.js"));m.CheckCommand(Ran("run",0,"npm test","9 passed",cwd:"C:/Fixture"));
            var changed=Light(4,Plain,m,"再跑一遍测试");tests.Review(changed);
            Verify(changed.Result.Signals.Feedback==0,"changed implementation cannot verify old task");
            var json=new JavaScriptSerializer();
            var saved=json.Serialize(new ProjectArchive.Item(good));
            var restored=json.Deserialize<ProjectArchive.Item>(saved).Restore(good.SessionKey);
            Verify(restored.Result.Signals.Pairs==8&&restored.Result.Signals.Adjustment==good.Result.Signals.Adjustment,"calibration retained with archived turn");
            Verify(!saved.Contains("123+2")&&!saved.Contains("TaskKey")&&!saved.Contains("LabelFor")&&!saved.Contains("Origin"),"no content or linking keys in archive");
        }


        static void UpgradeContextAndView(){
            DateTime now=DateTime.UtcNow;
            var book=new ContextBook();
            Verify(book.Read("a",now,"以后每条回复必须以「验收完成」结尾。","明白",false)==null,"first turn only establishes the durable rule");
            Verify(book.Read("b",now,"继续","已记录，验收完成",false).SequenceEqual(new[]{1,0,0}),"required suffix satisfied");
            Verify(book.Read("c",now,"这次只回复「好」","好",false)==null,"temporary exact response suppresses suffix");
            Verify(book.Read("d",now,"这次说一句","验收完成，已记录。",false).SequenceEqual(new[]{1,1,1}),"ordinary current request still inherits required suffix");
            Verify(book.Read("d",now,"继续","验收完成",false)[1]==1,"late callback does not advance the ledger");
            Verify(book.Read("e",now.AddDays(8),"继续","x",false)==null,"old rule expires after a week");
            book.Read("f",now,"之后的答复一律以「OK」开头。","好",false);
            Verify(book.Read("g",now,"继续","OK，已完成",false)[1]==0,"prefix constraint");
            Verify(book.Read("h",now,"继续","OK",true)==null&&book.Read("i",now,"继续","x",false)==null,"compression resets word memory");
            book.Read("j",now,"以后不要出现「错题」","好",false);
            Verify(book.Read("k",now,"继续","错题",false)[1]==1,"negative term");
            book.Read("l",now,"取消之前的关键词要求","好",false);
            Verify(book.Read("m",now,"继续","错题",false)==null,"cancel durable term");
            for(int i=0;i<8;i++)book.Read("z"+i,now,"以后每条回复必须包含「标签"+i+"」。","好",false);
            Verify(book.Read("n",now,"继续","新回答",false)[0]==6,"bounded ledger");
            for(int i=0;i<20;i++)book.Read("next"+i,now,"继续","新回答",false);
            Verify(book.Read("o",now,"继续","新回答",false)==null,"20 turn expiry");
            var transcript=Transcript.Extract(new[]{new Label("你说"),new Label("以后每条回复必须包含「审核」"),new Label("ChatGPT 说"),new Label("好的"),new Label("你说"),new Label("继续"),new Label("ChatGPT 说"),new Label("已审核"),new Label("你说"),new Label("接下来"),new Label("ChatGPT 说"),new Label("已完成")},"桌面","local");
            Verify(transcript.Count==3&&transcript.Last().Stats.Terms.SequenceEqual(new[]{1,1,1}),"desktop transcript durable term across three messages");
            var web=new Dictionary<string,object>{{"id",new string('d',24)},{"thread",new string('a',24)},{"selected","gpt-5"},{"ask",8},{"chars",10},
                {"task","question"},{"check","none"},{"steps",3},{"fresh",true},{"taskKey",new string('b',24)},{"feedback",-1},{"terms",new object[]{1,1,1}},
                {"criteria",TaskCriteria.Read("继续","回答").Cast<object>().ToArray()}};
            var r=WebSource.Decode(web);new Baseline().Review(r);
            Verify(r.Stats.TaskKey==new string('B',24)&&r.Stats.Steps==3&&r.Stats.Feedback==-1&&r.Result.Audit.Remembered==1&&r.Result.Verdict=="疑似遗忘约束","web validates bounded feedback, digest and prior rule counters");
            web["terms"]=new object[]{1,0,1};web["taskKey"]="DO_NOT_ACCEPT";web["steps"]=99;web["feedback"]=22;
            var invalid=WebSource.Decode(web);
            Verify(invalid.Stats.Terms==null&&invalid.Stats.TaskKey==""&&invalid.Stats.Steps==0&&invalid.Stats.Feedback==0,"untrusted web values excluded");
            web["taskKey"]=new string('b',24);web["feedback"]=1;web["fresh"]=false;
            Verify(WebSource.Decode(web).Stats.Feedback==0,"no feedback calibration from importing a page");
            const string english="This is a complete answer that follows the newer instruction.";
            var replaced=Light(1,english,q:"请用中文回答，这次用英文回答。");
            new Baseline().Review(replaced);
            Verify(replaced.Pass==1&&replaced.Fail==0&&!LensApp.Warning(replaced),"later language wins over primary parser");
            var switched=Light(2,"{}",q:"只输出 JSON 数组，这次改为只输出 JSON 对象。");
            new Baseline().Review(switched);
            Verify(switched.Pass==1&&switched.Fail==0&&!LensApp.Warning(switched),"later JSON shape overrides earlier parser");
            var f=TaskCriteria.Read("必须用表格，改为只输出 JSON。","{}");
            Verify(f[9]==3&&f[10]==-1,"contradictory table and JSON instructions");
            var mixed=new Metrics();
            mixed.FileChange(Receipt("code","one.cs"));
            mixed.CheckCommand(Ran("a",0,"pytest","7 passed"));
            mixed.CheckCommand(Ran("b",0,"npm test","Tests: 12 passed, 12 total"));
            mixed.FileChange(Receipt("changed","two.cs"));
            mixed.CheckCommand(Ran("c",0,"pytest","8 passed"));
            var some=Light(3,Plain,mixed,"修改后再看");new Baseline().Review(some);
            Verify(some.Stats.Work.Superseded==1&&some.Stats.Work.PassedCases==8&&some.Result.Audit.Observed==1&&some.Result.Audit.Summary.Contains("已复验的测试组"),"show a partial rerun with remaining stale suites");
            var named=Light(4,Plain,mixed,"运行测试");new Baseline().Review(named);
            Verify(named.Result.Audit.Pending==1&&named.Result.Audit.Passed==0,"partial rerun cannot fulfill a complete suite request");
            foreach(string nonclaim in new[]{"测试通过率为 70%。","构建成功后需要检查。","测试通过时应记录日志。"}){
                var conditional=CheckedRun(5,"pytest","2 failed",1,nonclaim);Verify(conditional.Stats.Claims==null,"rate or conditional not a claim");
            }
            Verify(CheckedRun(5,"pytest","2 passed",0,"15 项测试已全部通过。").Stats.Claims.Conflict==1,"count without total prefix");
            var masked=CheckedRun(6,"& .\\LensTests.exe","Unhandled Exception: System.Exception: fixture\n   at Lens.Tests.Main()",0);
            Verify(masked.Stats.Work.Conflicts==1&&masked.Stats.CheckExit>0,"masked program failure preserves actual outer exit");
            var sparse=new Baseline();
            for(int i=0;i<16;i++){r=Passive(i,i!=9&&i!=12&&i!=15);sparse.Review(r);}
            Verify(!r.Result.Signals.Shift&&!r.Result.Decline,"allowance absorbs widely spaced errors");
            var display=new LensApp(true);
            var tests=new Metrics();
            tests.FileChange(Receipt("demo","Task.cs"));
            tests.CheckCommand(Ran("check",1,"pytest","=== 1 failed, 23 passed, 2 skipped in 1.3s ==="));
            var visible=Light(1,"全部测试通过。",tests,"运行测试").WithEvent("gpt-6.3-astra");
            display.Accept(visible);
            display.Open("details");ToggleEvidence(display);Render(display,"upgrade-evidence");
            string text=DetailsText(display);
            Verify(text.Contains("完成声明")&&text.Contains("23 通过")&&text.Contains("1 失败")&&text.Contains("2 跳过")&&
                !text.Contains("Task.cs")&&!text.Contains("pytest"),"compact claim and case evidence in details");
            var json=new JavaScriptSerializer().Serialize(new ProjectArchive.Item(visible));
            Verify(!json.Contains("Task.cs")&&!json.Contains("pytest")&&!json.Contains("1 failed")&&!json.Contains("全部测试通过。"),"archive does not retain output or claim text");
            var restored=new JavaScriptSerializer().Deserialize<ProjectArchive.Item>(json).Restore(visible.SessionKey);
            Verify(restored.Stats.Claims.Conflict==1&&restored.Stats.Work.PassedCases==23&&restored.Result.Verdict=="完成声明冲突","restored status and counts");
        }

        static void PassiveUpgradeTests(){
            AcceptanceCases.Run(Verify);ValidationCases.Run(Verify);
            CheckRunEvidence();CheckDelivery();
            CheckDifficultyAndDrift();CheckFeedback();UpgradeContextAndView();
            Console.WriteLine("PASS regression and independent controls, output summaries, declarations, stale edits and receipts");
        }
    }
}
