using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Controls;

namespace Lens {
    partial class Tests {
        const string Plain="先检查配置文件中的参数，再在同一个目录执行对应的验证。如果依赖缺失，先记录报错位置与环境，最后把每项检查的返回结果汇总到报告里。操作完成后，可以继续核对最终产物。";
        const string Listed="1. **任务**（10）！\n2. **配置**（20）！\n3. **验证**（30）！\n4. **依赖**（40）！\n5. **目录**（50）！\n6. **位置**（60）！\n7. **进度**（70）！\n8. **结果**（80）！";
        static Dictionary<string,object> Ran(string key,int code,string command="npm test",string output="",string status="completed",string cwd="A"){
            return new Dictionary<string,object>{{"id",key},{"type","CommandExecution"},{"exit_code",code},{"command",new object[]{"pwsh","-Command",command}},
                {"aggregated_output",output},{"status",status},{"cwd",cwd}};
        }
        static void Changed(Metrics m,string key,string status="completed"){
            m.FileChange(new Dictionary<string,object>{{"id",key},{"status",status}});
        }
        static Report Light(int i,string answer=Plain,Metrics m=null,string q="怎么检查这个程序",string source="Codex",string scope="sample",string mode="high",string name="gpt-6.3-astra"){
            if(m==null)m=new Metrics();
            m.Finished=true;m.Mode=mode;m.Workspace=Data.Hash(scope);
            return Analysis.Evaluate(new Observation{Source=source,Id="lite/"+i,Thread="lite",Project="本地核验",Selection=name,
                Prompt=q,Answer=answer,Stats=m,At=DateTime.Now.Date.AddHours(-2).AddMinutes(i)});
        }
        static Metrics Sequence(int retryCount,bool edited=true,string command="npm test"){
            var m=new Metrics();
            if(edited)Changed(m,"first");
            for(int i=0;i<retryCount;i++){
                m.CheckCommand(Ran("run"+i,1,command));
                if(edited)Changed(m,"edit"+i);
            }
            m.CheckCommand(Ran("final",0,command));return m;
        }
        static void LiteWorkTests(){
            var m=new Metrics();
            m.CheckCommand(Ran("pre",1));Changed(m,"first");
            m.CheckCommand(Ran("r1",1));m.CheckCommand(Ran("r1",1));
            Changed(m,"partial","failed");m.CheckCommand(Ran("r2",1));
            Changed(m,"success");Changed(m,"success");
            m.CheckCommand(Ran("r3",0));m.CheckCommand(Ran("r4",0));
            var x=Light(1,Plain,m);
            var w=x.Stats.Work;
            Verify(w.Edits==2&&w.Commands==5&&w.Preflight==1&&w.Sets==1,"file and execution ids deduped, preflight separate");
            Verify(w.FirstPass==0&&w.Recovered==1&&w.Retried==1&&w.Rework==1&&w.Failed==0,"first result retained, only intervening edits counted");
            new Baseline().Review(x);
            Verify(x.Result.Verdict=="返工后通过"&&x.Stats.CheckExit==0,"successful repair does not erase failed first attempt");
            Changed(m,"later");m.CheckCommand(Ran("r5",1));
            Verify(w.Failed==0&&x.Stats.CheckExit==0,"snapshots immutable while a turn continues");
            var retry=Light(2,Plain,Sequence(2,false));new Baseline().Review(retry);
            Verify(retry.Result.Verdict=="重试后通过"&&retry.Stats.Work.Retried==2&&retry.Stats.Work.Rework==0&&!LensApp.Warning(retry),"retries only without observed edits");
            m=new Metrics();m.CheckCommand(Ran("one",1));Changed(m,"change");
            var pending=Light(3,Plain,m);new Baseline().Review(pending);
            Verify(pending.Stats.CheckExit<0&&pending.Stats.Work.Sets==0&&pending.Result.Verdict=="修改后未复验","pre-existing failure excluded");
            m.CheckCommand(Ran("two",0));
            var fresh=Light(4,Plain,m);Verify(fresh.Stats.Work.FirstPass==1&&fresh.Stats.Work.Preflight==1,"fresh pass after preflight");
            m=new Metrics();m.CheckCommand(Ran("x",1));m.CheckCommand(Ran("y",0,"npm run build"));
            var suites=Light(5,Plain,m);
            Verify(suites.Stats.Work.Sets==2&&suites.Stats.Work.FirstPass==1&&suites.Stats.CheckExit==1,"separate suites cannot wash out failure");
            m.CheckCommand(Ran("z",0,"npm test","","completed","B"));
            Verify(Light(6,Plain,m).Stats.Work.Sets==3,"separate execution folders");
            m.CheckCommand(Ran("again",0));
            Verify(Light(7,Plain,m).Stats.Work.Failed==0,"only matching suite can recover");
            foreach(string output in new[]{"Permission denied","No module named xyz","Network is unreachable","no tests ran","拒绝访问","CommandNotFoundException"}){
                m=new Metrics();Changed(m,"e1");m.CheckCommand(Ran("run",1,"npm test",output,"failed"));
                m.CheckCommand(Ran("c",130));m.CheckCommand(Ran("skipped",1,"npm test","","cancelled"));
                var env=Light(0,Plain,m);new Baseline().Review(env);
                Verify(env.Stats.Work.Excluded==2&&env.Stats.Work.Sets==0&&env.Result.Risk<0&&!LensApp.Warning(env),"exclude environment, timeout, cancellation");
            }
            m=new Metrics();m.CheckCommand(Ran("failure",1,"npm test","1 test failed","failed"));
            var expect=Light(1,Plain,m,"请先写一个预期失败的测试，再复现错误");
            new Baseline().Review(expect);
            Verify(expect.Stats.Work.Expected&&!expect.Stats.Work.Comparable&&expect.Stats.CheckExit<0&&!LensApp.Warning(expect),"expected red is not a model error");
            var claim=Light(2,"所有测试均已通过。",m);new Baseline().Review(claim);
            Verify(claim.Status=="需复核"&&claim.Detail.Contains("最后记录")&&claim.Result.Risk>=35,"green claim conflicts with failed execution");
            Verify(Light(3,"如果所有测试均已通过。",m).Status!="需复核","no hypothetical conflict");
            var simple=new Metrics();simple.CheckCommand(Ran("sim",0,"Write-Output 'npm test'"));
            Verify(Light(4,Plain,simple).Stats.Work.Sets==0,"ordinary shell commands never count as tests");
            var view=new LensApp(true);
            for(int i=0;i<9;i++){
                var r=Light(i,Plain,Sequence(i<6?0:2)).WithEvent("gpt-6.3-astra");
                view.Accept(r);
                var b=r.Result.Behavior;
                Verify(b.RecentChecks==i+1&&!r.Result.Decline,"check rate counts turns while all final tests pass");
                if(i<8)Verify(!b.FirstDrop&&!LensApp.Warning(r),"isolated repair is not persistent regression");
                else{
                    Verify(b.FirstDrop&&r.Result.Verdict=="首次通过率下降"&&b.OlderRate==100&&b.NewRate==0&&r.Result.Risk>=45,"first-pass deterioration despite final success");
                    view.Accept(r.Copy());Verify(view.baseline.Total==9&&view.reports.First().Result.Behavior.FirstTotal==9,"late callback keeps one vote");
                    view.Open("details");ToggleEvidence(view);Render(view,"first-pass");
                    Verify(DetailsText(view).Contains("首次通过")&&DetailsText(view).Contains("返工记录")&&DetailsText(view).Contains("100% → 0%"),"compact work display");
                    var saved=new ProjectArchive.Item(r);
                    var restored=new JavaScriptSerializer().Deserialize<ProjectArchive.Item>(new JavaScriptSerializer().Serialize(saved)).Restore(r.SessionKey);
                    Verify(restored.Result.Behavior.FirstDrop&&restored.Stats.Work.Rework==2,"archive round trip");
                    string serialized=new JavaScriptSerializer().Serialize(saved);
                    Verify(!serialized.Contains("npm test")&&!serialized.Contains("lite/")&&!serialized.Contains("先检查")&&!serialized.Contains("怎么检查")&&!serialized.Contains("aggregated_output"),"no command, prompt or body in archive");
                }
            }
            var opposite=Light(10,Plain,Sequence(1),scope:"other");
            view.Accept(opposite);Verify(opposite.Result.Behavior.RecentChecks==1,"no project contamination");
            var changed=Light(11,Plain,Sequence(0,true,"npm test -- scoped"));
            view.Accept(changed);Verify(changed.Result.Behavior.RecentChecks==1,"no suite contamination");
            var recovered=Light(12,Plain,Sequence(0));view.Accept(recovered);
            Verify(!recovered.Result.Behavior.FirstDrop&&view.archive.Flags.Any(v=>v.Result.Behavior!=null&&v.Result.Behavior.FirstDrop),"recovery clears live warning while archive keeps incident");
        }

        static void LiteProfiles(){
            var lens=new LensApp(true);
            for(int i=0;i<9;i++){
                var r=Light(i,i<6?Plain:Listed,source:"桌面");
                lens.Accept(r);
                var b=r.Result.Behavior;
                Verify(b!=null&&b.Examples==i&&!LensApp.Warning(r)&&r.Result.Risk<0,"fingerprints descriptive only "+i);
                if(i==0){
                    Verify(r.Result.Verdict=="文本未见异常"&&r.Result.Reliability>0&&r.Result.Reliability<20,"cold start discloses scope of screening");
                    lens.Open("details");Render(lens,"text-screen");
                }
                if(i<8)Verify(!b.Shift,"sustained evidence needs three recent samples");
                else{
                    Verify(b.Shift&&b.Reference==6&&r.Result.Verdict=="表达特征变化"&&b.Domains>=2,"sustained movement in two feature families");
                    ToggleEvidence(lens);Render(lens,"style-shift");
                    Verify(DetailsText(lens).Contains("持续变化")&&lens.archive.Flags.Count()==0,"no style-only alarm");
                }
            }
            var back=Light(9,Plain,source:"桌面");
            lens.Accept(back);Verify(!back.Result.Behavior.Shift&&back.Result.Verdict=="行为未见异常","recovery resets expression signal");
            var next=Light(10,Listed,q:"请给出列表，怎么检查这个程序",source:"桌面");
            lens.Accept(next);Verify(next.Result.Behavior.Examples==0,"format request isolates presentation");
            foreach(var other in new[]{Light(11,Listed,source:"网页"),Light(12,Listed,source:"桌面",mode:"low"),Light(13,Listed,source:"桌面",name:"gpt-5"),
                Light(14,Listed,q:"研究资料",source:"桌面"),Light(15,"Inspect settings and validate dependencies. Then compare every reported value with the latest exported version. Verify the final result.",source:"桌面")}){
                lens.Accept(other);Verify(other.Result.Behavior.Examples==0,"fingerprint segregation");
            }
            var correction=Light(16,q:"你上次理解错了，请重新检查程序",source:"桌面");
            lens.Accept(correction);Verify(correction.Result.Behavior.FollowUp&&!LensApp.Warning(correction),"feedback is context, not a fresh failure");
            Verify(!ReplyProfile.IsCorrection("帮我翻译“你上次理解错了”")&&!ReplyProfile.IsCorrection("这次检查一下"),"quoted feedback and unrelated tasks ignored");
            var solo=Light(17,q:"还是报错，请修复",source:"桌面");solo.Thread="other";lens.Accept(solo);
            Verify(!solo.Result.Behavior.FollowUp,"no correction attributed across threads");
            var delayed=Light(18,source:"桌面");delayed.Partial=true;lens.Accept(delayed);
            Verify(delayed.Result.Behavior==null&&delayed.Result.Risk<0,"partial excluded");
            var metadata=WebSource.Decode(Data.Parse(@"{""id"":""aaaaaaaaaaaaaaaaaaaaaaaa"",""thread"":""bbbbbbbbbbbbbbbbbbbbbbbb"",""check"":""metadata"",""slug"":""gpt-5""}"));
            var app=new LensApp(true);app.Accept(metadata);
            Verify(metadata.Result.Verdict=="等待读取正文"&&app.baseline.Total==0&&metadata.Result.Risk<0,"no body, no fabricated evaluation");
            var data=new Dictionary<string,object>{{"id",new string('a',24)},{"thread",new string('b',24)},{"check","none"},{"task","code"},{"ask",12},{"chars",Plain.Length},{"profile",ReplyProfile.Measure("检查程序",Plain,true)}};
            var chat=WebSource.Decode(Data.Parse(new JavaScriptSerializer().Serialize(data)));app.Accept(chat);
            Verify(app.reports.Count==1&&app.baseline.Total==1&&chat.Result.Verdict=="文本未见异常"&&chat.Model=="gpt-5","safe enrichment from extension");
            Verify(ReplyProfile.FromWeb(new object[]{0,1},1)==null&&ReplyProfile.FromWeb(chat.Stats.Profile.Cast<object>().ToArray(),3)==null,"reject malformed or inconsistent vectors");
            var old=Light(19,source:"桌面");old.Stats.Profile=null;
            var restored=new ProjectArchive.Item(old).Restore(old.SessionKey);
            Verify(restored.Result.Behavior==null&&restored.Stats.Profile==null,"legacy data without profile remains readable");
            Verify(Check("回答必须包含「对照」。","请准备实验对照。").Pass==1&&Check("回答不得包含「对照」","使用对照组。").Fail==1,"literal requested terms");
            Verify(Check("请列出3条建议","1. 甲\n2. 乙").Fail==1&&Check("请给出2个示意图","1. 甲\n2. 乙").Pass==1,"unambiguous list size");
            Verify(Check("请列出3条建议","有两个方面\n1. 甲\n2. 乙").Fail==0&&Check("请列出3条以上建议","1. 甲\n2. 乙").Fail==0,"ambiguous lists skipped");
        }
        static void LiteStream(){
            var seen=new List<Report>();
            var tr=new TurnReader("lk",o=>seen.Add(Analysis.Evaluate(o)));
            Action<Dictionary<string,object>> item=raw=>tr.Read(Event("event_msg",new{type="item_completed",turn_id="a",item=raw}));
            tr.Read(Event("event_msg",new{type="task_started",turn_id="a"}));
            tr.Read(Event("turn_context",new{turn_id="a",model="gpt-5",effort="high",cwd="C:/simulation"}));
            tr.Read(Event("event_msg",new{type="user_message",message="帮忙开发这个程序"}));
            item(new Dictionary<string,object>{{"type","FileChange"},{"id","f1"},{"status","completed"}});
            item(Ran("t1",1));item(Ran("t1",1));
            tr.Read(Event("event_msg",new{type="item_completed",turn_id="other",item=Ran("unrelated",1)}));
            item(new Dictionary<string,object>{{"type","FileChange"},{"id","f2"},{"status","completed"}});
            item(Ran("t2",0));
            tr.Read(Event("event_msg",new{type="task_complete",turn_id="a",last_agent_message=Plain}));
            var done=seen.Last();new Baseline().Review(done);
            Verify(done.Stats.Work.Commands==2&&done.Stats.Work.Rework==1&&done.Result.Verdict=="返工后通过","turn reader tracks actual completed events");
            tr.Read(Event("event_msg",new{type="task_started",turn_id="b"}));
            tr.Read(Event("event_msg",new{type="task_complete",turn_id="b",last_agent_message=Plain}));
            Verify(seen.Last().Stats.Work==null&&seen.Last().Stats.CheckExit<0,"no history bleeding across turns");
        }

        static void LightEdges(){
            var expected=new[]{1,1,1,0,81,20,12,37,49,0,0,0,0,12};
            Verify(expected.SequenceEqual(ReplyProfile.Measure("怎么检查这个程序",Plain,true)),"identical native and extension profile schema");
            var legacy=WebSource.Decode(Data.Parse(@"{""id"":""aaaaaaaaaaaaaaaaaaaaaaaa"",""thread"":""bbbbbbbbbbbbbbbbbbbbbbbb"",""check"":""none"",""task"":""other"",""ask"":38,""chars"":179}"));
            new Baseline().Review(legacy);
            Verify(legacy.Result.Verdict=="文本未见异常"&&legacy.Stats.Profile==null&&legacy.Result.Risk<0&&legacy.Result.Behavior.Reference==0,"legacy extension keeps basic screening without invented fingerprints");
            var missing=Light(50,q:"");new Baseline().Review(missing);
            Verify(missing.Result.Verdict=="文本未见异常"&&missing.Result.Reason.Contains("缺少原问题")&&missing.Result.Risk<0,"no prompt means check intrinsic text only");
            var other=new Baseline();
            for(int i=0;i<15;i++){
                var r=Light(i,i<11?Plain:Listed,scope:"project"+i);
                other.Review(r);
                if(i>=6)Verify(r.Result.Behavior.Broad&&!r.Result.Behavior.Shift&&!LensApp.Warning(r),"broader reference never creates a drift event");
            }
            var unique=new Baseline();
            for(int i=0;i<12;i++){
                var r=Light(i,Plain,Sequence(0,true));
                if(i>=9)r.Stats.Work=new WorkSummary{Suite=r.Stats.Work.Suite,Commands=2,Sets=1,FirstPass=0,Retried=1,Recovered=1};
                unique.Review(r);
                Verify(!r.Result.Behavior.FirstDrop,"unverified retries cannot prove first-pass regression");
            }
            var tagged=new Baseline();
            for(int i=0;i<11;i++){
                var r=Light(i,i<7?Plain:Listed).WithEvent(i%2==0?"gpt-6.3-astra":"gpt-6.3-luna");
                tagged.Review(r);tagged.Review(r.Copy());
                Verify(tagged.Total==i+1&&!LensApp.Warning(r),"stable single observation across duplicate deliveries and different labels");
            }
            var pre=new Metrics();pre.CheckCommand(Ran("one",1));pre.CheckCommand(Ran("two",0,"npm run build"));
            var unresolved=Light(60,Plain,pre);new Baseline().Review(unresolved);
            Verify(unresolved.Result.Reason.Contains("2 组检查有 1 组")&&!unresolved.Result.Reason.Contains("最近一次"),"mixed results explain the exact unresolved count");
            var seen=new List<Report>();
            var tr=new TurnReader("read",o=>seen.Add(Analysis.Evaluate(o)));
            Action<string> begin=t=>tr.Read(Event("event_msg",new{type="task_started",turn_id=t}));
            Action<string,string> input=(t,raw)=>tr.Read(Event("response_item",new{type="message",role="user",content=new[]{new{type="input_text",text=raw}},internal_chat_message_metadata_passthrough=new{turn_id=t}}));
            Action<string> end=t=>tr.Read(Event("event_msg",new{type="task_complete",turn_id=t,last_agent_message="3"}));
            begin("a");input("a","<environment_context>IGNORE</environment_context>");input("a","1+2");end("a");
            Verify(seen.Last().Pass==1,"current-turn fallback prompt");
            begin("b");input("a","1+2");input("b","# AGENTS.md instructions for local files");end("b");
            Verify(seen.Last().Stats.Question==0,"environment metadata and mismatched input ignored");
            begin("c");input("c","1+2");input("c","1+4");end("c");
            Verify(seen.Last().Stats.Question==0&&seen.Last().Fail==0,"ambiguous input is not used");
            begin("d");input("d","1+4");tr.Read(Event("event_msg",new{type="user_message",message="1+2",turn_id="d"}));end("d");
            Verify(seen.Last().Pass==1&&seen.Last().Fail==0,"explicit user message wins");
            var html=new LensApp(true);
            var view=Light(30,Plain,Sequence(2)).WithEvent("gpt-6.3-astra");
            html.Accept(view);html.Open("details");ToggleEvidence(html);Render(html,"rework");
            Verify(DetailsText(html).Contains("改动复测 2 次")&&html.UI<TextBlock>("Verdict").Text=="未见降智","visible final success and repair count");
        }
        static void LightweightTests(){
            LiteWorkTests();LiteProfiles();LiteStream();LightEdges();
            Console.WriteLine("PASS local-only work, retries, preflight, environment exclusions, profile shifts and sparse evidence");
        }
        // Counts only. No archive writes, model requests, transient screenshots
        // or excerpts from the user's sessions are needed to measure coverage.
        static void LiteCoverage(){
            var items=new List<Report>();
            string root=Environment.GetEnvironmentVariable("CODEX_HOME");
            if(String.IsNullOrEmpty(root))root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex");
            var logs=new LogSource(Path.Combine(root,"sessions"),r=>items.Add(r));
            logs.Poll();
            var b=new Baseline();
            var rows=items.Where(r=>!r.Live&&!r.Partial&&r.Stats.Finished).OrderBy(r=>r.At).ToList();
            foreach(var row in rows)b.Review(row);
            LiteReport(rows);
            var samples=rows.Select(r=>new Sample(r)).Where(s=>ReplyProfile.Eligible(s.Profile)).ToList();
            var counts=new int[6];
            foreach(var x in samples){
                var available=samples.Where(s=>s.Time<x.Time&&s.Source==x.Source&&s.Model==x.Model&&s.Mode==x.Mode&&s.Profile[1]==x.Profile[1]&&
                    s.Profile[2]==x.Profile[2]&&s.Profile[3]==x.Profile[3]&&Math.Max(s.Profile[4],x.Profile[4])<=4*Math.Min(s.Profile[4],x.Profile[4])).ToList();
                var category=available.Where(s=>s.Kind==x.Kind).ToList();
                var size=category.Where(s=>Math.Max(s.Ask,x.Ask)+36<=4*(Math.Min(s.Ask,x.Ask)+36)).ToList();
                if(available.Count>=6)counts[0]++;
                if(category.Count>=6)counts[1]++;
                if(size.Count>=6)counts[2]++;
                if(size.Count(s=>s.Scope==x.Scope)>=6)counts[3]++;
                if(available.Count(s=>s.Scope==x.Scope)>=6)counts[4]++;
                if(available.Count(s=>s.Ask>0&&Math.Max(s.Ask,x.Ask)+36<=3*(Math.Min(s.Ask,x.Ask)+36))>=6)counts[5]++;
            }
            Console.WriteLine("Profile peers base/kind/size/strict/session/scale: "+String.Join(" ",counts));
            Console.WriteLine("Counts: "+String.Join(" | ",rows.GroupBy(r=>r.Result.Verdict).Select(g=>g.Key+"="+g.Count())));
            Console.WriteLine("Comparisons: "+String.Join(" | ",rows.GroupBy(r=>r.Result.Behavior==null?"unscored":Math.Min(6,r.Result.Behavior.Examples).ToString()).OrderBy(g=>g.Key).Select(g=>g.Key+"="+g.Count())));
        }
        static void LiteReport(List<Report> rows){
            var audits=rows.Where(r=>r.Result.Audit!=null).Select(r=>r.Result.Audit).ToList();
            Console.WriteLine("Audit: n="+audits.Count+" tasks="+rows.Count(r=>r.Stats.Goals!=null)+" judged="+audits.Count(a=>a.Passed+a.Failed>0)+
                " passed="+audits.Sum(a=>a.Passed)+" failed="+audits.Sum(a=>a.Failed)+" pending="+audits.Sum(a=>a.Pending)+
                " context="+audits.Count(a=>a.Carried>0)+" compressed="+audits.Count(a=>a.Compressed)+" compared="+audits.Count(a=>a.Projects>1)+
                " clusters="+audits.Count(a=>a.Cluster)+" ignoredOutside="+rows.Where(r=>r.Stats.Work!=null).Sum(r=>r.Stats.Work.OtherProject));
            var w=rows.Where(r=>r.Stats.Work!=null&&r.Stats.Work.Comparable).ToList();
            Console.WriteLine("Sparse evidence: "+String.Join(" | ",rows.Where(r=>r.Result.Verdict=="暂无法判断")
                .GroupBy(r=>"prompt "+(r.Stats.Question>0)+" profile "+ReplyProfile.Valid(r.Stats.Profile)+" format "+
                    (r.Stats.Profile==null?"-":r.Stats.Profile[3].ToString())+" text "+(r.Stats.Chars>=64000?"long":r.Stats.Chars<15?"short":"regular"))
                .Select(g=>g.Key+" n="+g.Count())));
            Console.WriteLine("Lightweight: n="+rows.Count+" first="+w.Count+" repaired="+w.Count(r=>r.Stats.Work.Rework>0)+
                " retried="+w.Count(r=>r.Stats.Work.Retried>0)+" screenOnly="+rows.Count(r=>r.Result.Behavior!=null&&r.Result.Behavior.TextOnly)+
                " fingerprints="+rows.Count(r=>ReplyProfile.Eligible(r.Stats.Profile))+" comparable="+rows.Count(r=>r.Result.Behavior!=null&&r.Result.Behavior.Reference>=6)+
                " shifts="+rows.Count(r=>r.Result.Behavior!=null&&r.Result.Behavior.Shift)+" unknown="+rows.Count(r=>r.Result.Verdict=="暂无法判断"));
        }
    }
}
