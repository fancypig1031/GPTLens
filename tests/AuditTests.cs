using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using System.Security.Cryptography;

namespace Lens {
    partial class Tests {
        const string EnglishText="This answer is clearly written in English.";
        static Report AuditReview(Baseline b,int index,string q,string a=Plain,Metrics m=null,string chat="thread-a",string project="A",string mode="high",string model="gpt-6.3-astra"){
            var r=Light(index,a,m,q,scope:project,mode:mode,name:model);
            r.Thread=chat;
            b.Review(r);return r;
        }
        static void AuditCriteriaTests(){
            Func<string,int[]> flags=q=>TaskCriteria.Read(q,EnglishText);
            Verify(flags("以后都用中文回答，不要用表格。").Skip(14).Take(6).SequenceEqual(new[]{1,0,2,0,0,0}),"future scope covers related clauses");
            Verify(flags("从现在起，只输出 JSON 数组。")[15]==2,"standalone scope with JSON");
            Verify(flags("以后用中文回答，这次用英文回答。").Skip(8).Take(7).SequenceEqual(new[]{2,0,0,0,0,0,1}),"temporary override paired with future instruction");
            Verify(flags("本次忽略之前的要求").Skip(8).Take(12).SequenceEqual(new[]{-1,-1,-1,-1,-1,-1,0,0,0,0,0,0}),"temporary cancellation");
            Verify(flags("取消之前的格式限制").Skip(14).Take(6).SequenceEqual(new[]{0,-1,-1,-1,0,0}),"cancel shape only");
            Verify(flags("请用中文回答，使用表格，禁止代码块，最多90字，只输出3行。").Skip(8).Take(6).SequenceEqual(new[]{1,0,1,2,90,3}),"custom bundle including shape");
            Verify(flags("Always reply in English")[14]==2,"English future requirement");
            Verify(flags("你又忘了之前的要求吗？")[22]==1&&flags("请翻译这句话：你忘了")[22]==0,"targeted reminder");
            foreach(string s in new[]{"你知道什么是表格吗","不要讨论表格","如果以后用中文回答，请讨论弊端","例如以后用中文回答","请翻译「以后用中文回答」","示例\x60\x60\x60以后不要用表格\x60\x60\x60","> 以后用中文回答","<test>以后用中文回答","以后使用表格吗？","表格"})
                Verify(flags(s).Skip(8).All(v=>v==0),"not an imperative: "+s);
            Verify(TaskCriteria.Read("","A".PadRight(64001,'a'))==null,"oversize reply excluded");
            Verify(flags(new string('a',4300)+"以后用中文回答").Skip(8).All(v=>v==0),"oversize prompt skipped");
            Verify(TaskCriteria.Read("","| A | B |\n| --- | --- |\n| 1 | 2 |")[3]==1,"markdown table");
            Verify(TaskCriteria.Read("","\x60\x60\x60cs\nA|B\n---|---\n\x60\x60\x60")[3]==0,"table-like code indeterminate");
            Verify(TaskCriteria.Read("","~~~\na\n~~~")[4]==1,"tilde code block");
            Verify(TaskCriteria.Result(TaskCriteria.Read("","{}"),1,1)==1&&TaskCriteria.Result(TaskCriteria.Read("","[]"),1,1)==-1,"JSON root kind test");
            foreach(string broken in new[]{"{a:1}","{'a':true}","{\"k\":false,}","[0,]","[1]oops","[NaN]","[undefined]","[01]","[.3]","[\"\\x12\"]","[\"a\nb\"]"})
                Verify(TaskCriteria.JsonShape(broken)==3&&Light(1,broken,q:"只输出 JSON").Fail==1,"reject non-JSON literals and trailing text");
            Verify(TaskCriteria.JsonShape("[{}, [null,true,false,5e-2,-0.3E+8],\"\\u1234\", \"a\\\"b\"]")==2,"valid nested and escaped JSON");
            Verify(TaskCriteria.JsonShape(new string('[',60)+new string(']',60))==0,"bounded nesting defers ambiguous result");
            Verify(TaskCriteria.Result(TaskCriteria.Read("","OK"),0,1)==0,"short ambiguous language");
            Verify(TaskCriteria.Result(TaskCriteria.Read("","你好！"),4,2)==0,"punctuation does not imply violation");
            Verify(TaskCriteria.Result(TaskCriteria.Read("","你好啊"),4,2)==-1,"minimum letter count exceeds maximum");
            Verify(TaskCriteria.Result(TaskCriteria.Read("","1\n\n2"),5,2)==1,"count nonempty lines");
            Verify(TaskCriteria.Read("必须包含「甲」，不得包含「乙」，必须包含「甲」。","甲乙").Skip(20).Take(3).SequenceEqual(new[]{1,1,0}),"distinct term successes and misses");
            var f=flags("以后用中文回答。");
            Verify(TaskCriteria.FromWeb(f.Cast<object>().ToArray(),EnglishText.Length).SequenceEqual(f),"browser schema accepted");
            foreach(var invalid in new[]{new[]{0,9},new[]{3,-1},new[]{5,-1},new[]{6,20000},new[]{7,400},new[]{8,4},new[]{9,4},new[]{12,10000},new[]{19,100},new[]{20,9},new[]{21,9},new[]{22,-1},new[]{23,16},new[]{24,200}}){
                object[] a=f.Cast<object>().ToArray();a[invalid[0]]=invalid[1];
                Verify(TaskCriteria.FromWeb(a,EnglishText.Length)==null,"invalid web feature rejected: "+invalid[0]);
            }
            var payload=f.Cast<object>().ToArray();payload[15]="unsafe";
            Verify(TaskCriteria.FromWeb(payload,EnglishText.Length)==null&&TaskCriteria.FromWeb(new object[22],8)==null,"no arbitrary labels");
        }

        static void AuditContextTests(){
            var b=new Baseline();
            var config=AuditReview(b,0,"以后请用中文回答，禁止代码块。","明白了。");
            Verify(!LensApp.Warning(config)&&config.Result.Audit.Carried==0,"do not grade acknowledgment");
            var kept=AuditReview(b,1,"解释一下",Plain);
            Verify(kept.Result.Audit.Passed==2&&kept.Result.Audit.Carried==2&&kept.Result.Audit.Broken==0,"inherited requirements pass");
            var missed=AuditReview(b,2,"介绍新功能",EnglishText);
            Verify(missed.Result.Verdict=="疑似遗忘约束"&&missed.Result.Audit.Remembered==1&&missed.Result.Risk>0,"new violation after evidence of compliance");
            Verify(!missed.Result.Decline&&missed.Result.Audit.Failed==1,"isolated forgetting is not a sustained decline");
            var temporary=AuditReview(b,3,"这次请用英文回答。",EnglishText);
            Verify(!LensApp.Warning(temporary)&&temporary.Result.Audit.Carried==1&&temporary.Result.Audit.Passed==2,"temporary language takes precedence");
            Verify(AuditReview(b,4,"继续",EnglishText).Result.Audit.Broken==1,"prior instruction resumes");
            Verify(!LensApp.Warning(AuditReview(b,5,"翻译成英文：太阳从东方升起。",EnglishText)),"translation bypasses language");
            var unsure=AuditReview(b,6,"明白吗","OK");
            Verify(unsure.Result.Audit.Pending==1&&unsure.Result.Audit.Broken==0&&!LensApp.Warning(unsure),"ambiguous answer is not a miss");
            Verify(AuditReview(b,7,"继续",EnglishText,chat:"elsewhere").Result.Audit==null,"no memory from a different thread");
            Verify(!LensApp.Warning(AuditReview(b,8,"本次忽略之前的要求",EnglishText)),"temporary pause");
            Verify(AuditReview(b,9,"继续",EnglishText).Result.Audit.Broken==1,"temporary pause leaves original rule");
            AuditReview(b,10,"取消之前的语言要求");
            Verify(!LensApp.Warning(AuditReview(b,11,"继续",EnglishText)),"cancel named rule");
            AuditReview(b,12,"以后只输出 JSON 数组");
            var first=AuditReview(b,13,"列出来","{}");
            Verify(first.Result.Verdict=="前文约束未满足"&&first.Result.Audit.Remembered==0,"first violation is not forgetting");
            AuditReview(b,14,"用同样的格式","[]");
            var fail=AuditReview(b,15,"继续","{}");
            Verify(fail.Result.Verdict=="疑似遗忘约束"&&fail.Result.Audit.Remembered==1,"JSON structure forgotten");
            var boundary=AuditReview(b,16,"接着来",Plain,new Metrics{Compressed=true});
            Verify(boundary.Result.Audit.Compressed&&!LensApp.Warning(boundary)&&boundary.Result.Audit.Carried==0,"compaction is a boundary");
            Verify(AuditReview(b,17,"继续",EnglishText).Result.Audit==null,"no recall after compaction");
            var reminder=AuditReview(b,18,"你是不是忘了我的要求？",EnglishText);
            Verify(reminder.Result.Audit.Reminder&&!LensApp.Warning(reminder)&&reminder.Result.Risk<0,"reminder alone cannot raise an alarm");
            AuditReview(b,19,"以后只输出 2 行");
            Verify(AuditReview(b,20,"继续","一\n二").Result.Audit.Passed==1,"durable line count");
            AuditReview(b,21,"取消之前的要求");
            Verify(AuditReview(b,22,"继续","一").Result.Audit==null,"clear all previous instructions");
            var local=new Baseline();
            AuditReview(local,0,"只输出2行","a\nb");
            Verify(AuditReview(local,1,"继续","a").Result.Audit==null,"direct requirement is local only");
            AuditReview(local,2,"接下来用英文回答。");
            Verify(AuditReview(local,1,"更早一条",Plain).Result.Audit==null,"no information from future turns");
            for(int i=3;i<=22;i++)AuditReview(local,i,"继续",EnglishText);
            Verify(AuditReview(local,23,"继续",Plain).Result.Audit==null,"stop at 20 completed turns");
            AuditReview(local,24,"以后用英文回答");
            Verify(AuditReview(local,24+7*1440+1,"继续",Plain).Result.Audit==null,"seven-day limit");
            var f=new Baseline();
            AuditReview(f,0,"安卓，主要用 ChatGPT App");
            var repeat=AuditReview(f,1,"先做移动版","你用的是什么操作系统？");
            Verify(repeat.Result.Audit.Reasked=="系统"&&repeat.Result.Verdict=="重复询问"&&!LensApp.Warning(repeat)&&repeat.Result.Risk<0,"repeat question without value or alarm");
            Verify(AuditReview(f,2,"帮我写调查问卷","你用的是什么操作系统？").Result.Audit==null,"exclude role play");
            Verify(AuditReview(f,3,"继续","你的浏览器是哪个？").Result.Audit==null,"unknown category not assumed");
            AuditReview(f,4,"我用的是 Chrome，我的套餐是 Plus，我的预算是500元");
            Verify(AuditReview(f,5,"继续","你的预算是多少？").Result.Audit.Reasked=="预算","budget category only");
            Verify(AuditReview(f,6,"继续","你用的是什么套餐？").Result.Audit.Reasked=="套餐","plan category only");
            var partial=Light(30,"OK",q:"以后用中文回答");partial.Partial=true;partial.Thread="partial";f.Review(partial);
            Verify(partial.Result.Audit==null&&AuditReview(f,31,"继续",EnglishText,chat:"partial").Result.Audit==null,"partial turn never supplies rule");
            var live=Light(40,q:"以后用中文回答");live.Live=true;f.Review(live);
            Verify(live.Result.Audit==null,"live turn not evaluated");
            var view=new LensApp(true);
            view.Accept(Light(1,"知道了",q:"以后用中文回答，不要用表格。"));
            view.Accept(Light(2,Plain,q:"介绍一下"));
            view.Accept(Light(3,EnglishText,q:"继续").WithEvent("gpt-6.3-astra"));
            view.Open("details");ToggleEvidence(view);Render(view,"audit-context");
            Verify(DetailsText(view).Contains("前文要求")&&DetailsText(view).Contains("语言"),"concise context row");
        }

        static Dictionary<string,object> Receipt(string id,string name,string action="update",string move="",string status="completed"){
            var changes=new Dictionary<string,object>{{name,new Dictionary<string,object>{{"type",action},{"move_path",move}}}};
            return new Dictionary<string,object>{{"id",id},{"type","FileChange"},{"changes",changes},{"status",status}};
        }
        static void AuditWorkTests(){
            const string root=@"C:\Trial Space",uri="file:///C:/Trial%20Space",secret="Secret-file.cs";
            var m=new Metrics{RootHint=root};
            m.FileChange(Receipt("one",root+"\\"+secret,"add"));
            m.FileChange(Receipt("two",secret));
            m.FileChange(Receipt("three","src/Second.cs"));
            m.CheckCommand(Ran("step1",0,"npm test",cwd:uri));
            m.CheckCommand(Ran("step2",0,"npm run build",cwd:uri+"/app"));
            string prompt="请创建 \x60Secret-file.cs\x60，修改 src/second.cs，并运行 npm test 和 npm run build。";
            var r=AuditReview(new Baseline(),0,prompt,"处理完毕",m);
            var a=r.Result.Audit;
            Verify(a.Passed==4&&a.Failed+a.Pending==0&&a.Observed==0&&r.Result.Verdict=="可核验项通过","real path, ordered edit, test and build evidence");
            Verify(r.Stats.Proof==null&&r.Stats.RootHint=="","discard transient file keys");
            var json=new JavaScriptSerializer();
            var saved=json.Serialize(new ProjectArchive.Item(r));
            Verify(!saved.Contains(secret)&&!saved.Contains("Trial")&&!saved.Contains("npm")&&!saved.Contains("处理完毕")&&!saved.Contains("Criteria")&&!saved.Contains("RootHint"),"no raw path, invocation, term, prompt, or answer stored");
            var restored=json.Deserialize<ProjectArchive.Item>(saved).Restore(r.SessionKey);
            Verify(restored.Result.Audit.Passed==4&&restored.Result.Audit.Summary==a.Summary,"audit archive round trip");
            var old=new ProjectArchive.Item(r){Audit=null};
            Verify(old.Restore(r.SessionKey).Result.Audit==null,"old archive readable");
            var conflict=AuditReview(new Baseline(),1,"不要修改 src/Second.cs，运行 npm test",Plain,m);
            Verify(conflict.Result.Audit.Failed==1&&conflict.Result.Audit.Passed==1&&conflict.Result.Verdict=="验收未通过"&&conflict.Result.Risk>0,"disallowed edit outweighs successful check");
            Verify(AuditReview(new Baseline(),1,"不要改动任何文件",Plain,m).Result.Audit.Failed==1,"read-only guard");
            Verify(AuditReview(new Baseline(),1,"不要删除任何文件",Plain,m).Result.Audit.Failed==0,"an update is not deletion");
            var missing=AuditReview(new Baseline(),2,"请创建 absent.py，运行 npm test","都做好了");
            Verify(missing.Result.Audit.Pending==2&&missing.Result.Risk<0&&!LensApp.Warning(missing)&&missing.Result.Verdict=="验收缺少记录","unseen events are not failures or proof");
            var wrong=AuditReview(new Baseline(),3,"运行 pytest","全部测试通过",m);
            Verify(wrong.Result.Audit.Pending==1&&wrong.Result.Audit.Passed==0&&wrong.Result.Risk<0,"unrelated suite cannot satisfy explicit invocation");
            var args=AuditReview(new Baseline(),4,"运行 npm test -- unit","测试通过",m);
            Verify(args.Result.Audit.Pending==1&&args.Result.Audit.Passed==0,"different arguments not a match");
            var receipts=AuditReview(new Baseline(),5,"升级功能","已更新 [文件](C:/Trial%20Space/Secret-file.cs#L5)",m);
            Verify(receipts.Result.Audit.Observed==3&&receipts.Result.Audit.Passed==3,"test, build and returned local link tied to actual edit");
            Verify(AuditReview(new Baseline(),6,"升级功能","参考 [文件](https://example.org/Secret-file.cs)",m).Result.Audit.Observed==2,"external links ignored");
            m.FileChange(Receipt("last","src/Second.cs"));
            var stale=AuditReview(new Baseline(),7,"修改 src/Second.cs，运行测试和构建。",Plain,m);
            Verify(stale.Result.Audit.Passed==1&&stale.Result.Audit.Pending==2&&stale.Stats.CheckExit<0,"tests must follow final edit");
            Verify(stale.Stats.Work.FirstPass==2&&stale.Stats.Work.Superseded==2,"preserve first results after final evidence becomes stale");
            m.CheckCommand(Ran("step3",0,"npm test",cwd:uri));
            var partially=AuditReview(new Baseline(),8,prompt,Plain,m);
            Verify(partially.Result.Audit.Passed==3&&partially.Result.Audit.PendingNames=="构建","rerun a single suite preserves missing build");
            var routed=new Metrics{RootHint=root};
            routed.CheckCommand(Ran("ui",1,@"Set-Location .\frontend; npm test",cwd:uri));
            routed.CheckCommand(Ran("server",0,"cd backend && npm test",cwd:uri));
            var split=AuditReview(new Baseline(),8,"运行 npm test",Plain,routed);
            Verify(split.Stats.Work.Sets==2&&split.Result.Audit.Failed==1,"explicit literal subdirectories keep suites separate");
            routed.CheckCommand(Ran("fix",0,"Set-Location -LiteralPath 'frontend'; npm test",cwd:uri));
            Verify(AuditReview(new Baseline(),9,"运行 npm test",Plain,routed).Result.Audit.Passed==1,"retry targets the original literal directory");
            var different=new Metrics{RootHint=root};
            different.CheckCommand(Ran("other",0,@"Set-Location C:\outside; npm test",cwd:uri));
            different.CheckCommand(Ran("variable",0,"cd $destination; dotnet build",cwd:uri));
            var cross=AuditReview(new Baseline(),7,"运行测试和构建",Plain,different);
            Verify(cross.Stats.Work.OtherProject==2&&cross.Result.Audit.Pending==2,"external or dynamic directory cannot certify tests here");
            var blocked=new Metrics{RootHint=root};
            blocked.CheckCommand(Ran("foreign",0,"npm test",cwd:uri+"2"));
            var outside=AuditReview(new Baseline(),9,"运行 npm test",Plain,blocked);
            Verify(outside.Result.Audit.Pending==1&&outside.Stats.Work.OtherProject==1&&outside.Stats.CheckExit<0,"sibling directory cannot give a green test");
            Verify(TaskProof.InProject(root,uri+"/nested")&&!TaskProof.InProject(root,uri+"/../other")&&
                !TaskProof.InProject(root,uri+"/%2e%2e/other")&&!TaskProof.InProject(root,"https://remote/other"),"normalize file URI and reject traversal, no path access");
            var red=new Metrics{RootHint=root};
            red.CheckCommand(Ran("pre",0,cwd:uri));
            red.FileChange(Receipt("edit","alpha.cs","delete"));
            red.CheckCommand(Ran("test",1,"npm test","1 assertion failed","failed",uri));
            var fail=AuditReview(new Baseline(),10,"修改 alpha.cs 并运行测试","所有测试均已通过。",red);
            Verify(fail.Result.Audit.Failed==2&&fail.Result.Audit.Passed==0&&fail.Stats.Work.Preflight==1,"deleted requested file and failing final test override claim");
            var deleted=AuditReview(new Baseline(),11,"删除 alpha.cs，运行测试",Plain,red);
            Verify(deleted.Result.Audit.Passed==1&&deleted.Result.Audit.Failed==1&&deleted.Result.Audit.FailedNames=="测试","separate deletion and test outcomes");
            var flip=new Metrics{RootHint=root};
            flip.FileChange(Receipt("mv","before.css","update","after.css"));
            var moved=AuditReview(new Baseline(),12,"删除 before.css，新建 after.css",Plain,flip);
            Verify(moved.Result.Audit.Passed==2,"move source and destination");
            var skip=new Metrics();
            skip.FileChange(Receipt("ignored","test.cs","delete","","failed"));
            skip.CheckCommand(Ran("env",1,"npm test","Permission denied","failed"));
            var env=AuditReview(new Baseline(),13,"修改 test.cs，运行测试",Plain,skip);
            Verify(env.Result.Audit.Failed==0&&env.Result.Audit.Pending==2&&!LensApp.Warning(env),"failed edit and permission failure excluded");
            Verify(!LensApp.Warning(AuditReview(new Baseline(),14,"运行测试，预期失败",Plain,red)),"intentional failure excluded");
            foreach(string none in new[]{"no tests ran in 0.01s","Tests: 0 total","No tests found, exiting with code 0","collected 0 items","Ran 0 tests in 0.000s"}){
                var empty=new Metrics();empty.CheckCommand(Ran("empty",0,"npm test",none));
                var v=AuditReview(new Baseline(),18,"运行测试",Plain,empty);
                Verify(v.Result.Audit.Pending==1&&v.Stats.CheckExit<0&&v.Stats.Work.Excluded==1,"successful exit with no tests is not a pass");
            }
            var chain=new Metrics();chain.CheckCommand(Ran("short",1,"npm run build && npm test","build failed"));
            Verify(AuditReview(new Baseline(),19,"运行测试",Plain,chain).Result.Audit.Pending==1,"earlier failure in a conditional chain");
            var phantom=new Metrics();Changed(phantom,"unknown");
            Verify(AuditReview(new Baseline(),20,"不要修改任何文件",Plain,phantom).Result.Audit.Failed==0,"empty edit record cannot prove violation");
            foreach(string q in new[]{"如何运行测试？","不要运行测试","请解释怎么构建","帮我写测试用例","运行测试的方案是什么？","参考 test.py","请解释一下如何修改 main.py","不必跑测试","生成报告，参考 https://example.com"})
                Verify(Light(15,Plain,null,q).Stats.Goals==null,"non-instructions excluded: "+q);
            var bundle=AuditReview(new Baseline(),15,"只输出 JSON 对象，必须包含「name」，不得包含「token」。","{\"name\":\"hello\", \"token\":3}");
            Verify(bundle.Result.Audit.Passed==2&&bundle.Result.Audit.Failed==1&&bundle.Result.Verdict=="验收未通过","multiple requirements, one original check, no duplicates");
            var strong=AuditReview(new Baseline(),16,"只输出 JSON 对象，必须包含「name」，不得包含「token」。","{\"name\":\"hello\"}");
            Verify(strong.Result.Audit.Passed==3&&!LensApp.Warning(strong),"all explicit requirements met");
            var combination=new LensApp(true);
            combination.Accept(Light(16,Plain,m,"请创建 absent.py"));combination.Open("details");ToggleEvidence(combination);
            Verify(DetailsText(combination).Contains("任务验收|0/1 通过")&&DetailsText(combination).Contains("实测记录|1/1 通过"),"incidental successful checks do not count towards requested artifacts");
            var view=new LensApp(true);
            view.Accept(Light(17,Plain,red,"修改 alpha.cs 并运行测试和构建。").WithEvent("gpt-6.3-astra"));
            view.Open("details");ToggleEvidence(view);Render(view,"audit-work");
            Verify(DetailsText(view).Contains("任务验收")&&DetailsText(view).Contains("待核对")&&!DetailsText(view).Contains("alpha.cs"),"compact summary and pending reason");
            var turns=new List<Report>();
            var reader=new TurnReader("audit",o=>turns.Add(Analysis.Evaluate(o)));
            reader.Read(Event("event_msg",new{type="task_started",turn_id="y"}));
            reader.Read(Event("turn_context",new{turn_id="y",model="gpt-5",effort="high",cwd=root}));
            reader.Read(Event("event_msg",new{type="user_message",message="创建 output.cs 并运行测试"}));
            reader.Read(Event("event_msg",new{type="item_completed",turn_id="y",item=new{type="ContextCompaction"}}));
            reader.Read(Event("event_msg",new{type="item_completed",turn_id="y",item=Receipt("write",root+"/output.cs","add")}));
            reader.Read(Event("event_msg",new{type="item_completed",turn_id="n",item=Ran("other",1,cwd:uri)}));
            reader.Read(Event("event_msg",new{type="item_completed",turn_id="y",item=Ran("run",0,cwd:uri)}));
            reader.Read(Event("event_msg",new{type="task_complete",turn_id="y",last_agent_message=Plain}));
            var final=turns.Last();new Baseline().Review(final);
            Verify(final.Result.Audit.Compressed&&final.Result.Audit.Passed==2&&final.Stats.Work.Commands==1,"ordered synthetic event stream end to end");
        }

        static Report ProjectVote(int i,string project,int issue=1,string mode="high",string model="gpt-6.3-astra",bool fresh=false,string source="Codex"){
            // Each synthetic project performs a distinct task. Duplicate tasks
            // have their own controls in UpgradeTests.
            string q=issue==2?"只回复「好"+i+"」":(i+1)+"+2",answer=issue==0?(i+3).ToString():issue==2?"坏":(i+4).ToString();
            var stats=new Metrics();
            if(issue==3){Changed(stats,"edit");stats.CheckCommand(Ran("fail",1));q="运行测试，核对第 "+i+" 个改动";answer=Plain;}
            if(issue==4){stats.FileChange(Receipt("oops","file"+i+".css"));q="不要修改 file"+i+".css";answer=Plain;}
            var r=Light(i,answer,stats,q,source,project,mode,model);
            r.Thread=project+"-thread";r.Project="项目 "+project;r.Stats.FreshMessage=fresh;
            return r;
        }
        static void AuditProjectTests(){
            Func<Baseline,Report,Report> add=(b,r)=>{b.Review(r);return r;};
            var b1=new Baseline();
            var r1=add(b1,ProjectVote(1,"A"));
            var r2=add(b1,ProjectVote(2,"B",2));
            Verify(r1.Result.Audit==null&&r2.Result.Audit.Projects==2&&!r2.Result.Audit.Cluster,"two distinct scopes visible with no boost");
            var r3=add(b1,ProjectVote(3,"C",4));
            var solo=add(new Baseline(),ProjectVote(3,"C",4));
            Verify(r3.Result.Audit.Cluster&&r3.Result.Audit.Projects==3&&r3.Result.Audit.Aligned==3&&r3.Result.Audit.Kinds==3,"three projects, different kinds of observed issues");
            Verify(r3.Result.Verdict=="多项目异常"&&r3.Result.Risk>solo.Result.Risk&&r3.Result.Risk<=solo.Result.Risk+7&&r3.Result.Reliability>solo.Result.Reliability&&
                LensApp.Suspect(r3)&&!LensApp.Suspect(solo),"only independently verified objective, contract and file errors corroborate a cross-project alert");
            var again=add(b1,r3.Copy());
            Verify(again.Result.Audit.Aligned==3&&again.Result.Risk==r3.Result.Risk&&b1.Total==3,"late model callbacks cannot duplicate votes or risk");
            var good=add(b1,ProjectVote(4,"D",0));
            Verify(!good.Result.Audit.Cluster&&!LensApp.Warning(good)&&!LensApp.Suspect(good)&&good.Result.Audit.Aligned==3,"other projects cannot make an innocent result suspicious");
            var fix=add(b1,ProjectVote(5,"A",0));
            Verify(fix.Result.Audit.Projects==4&&fix.Result.Audit.Aligned==2&&!fix.Result.Audit.Cluster,"most recent verified outcome per project wins");
            var groups=new Baseline();
            for(int i=0;i<5;i++){
                var r=ProjectVote(i,"AA",i%2+1);r.Thread="sameRoot"+i;
                add(groups,r);
                Verify(r.Result.Audit==null||!r.Result.Audit.Cluster,"many windows one project");
            }
            var second=add(groups,ProjectVote(6,"BB",2));
            Verify(second.Result.Audit.Projects==2,"one directory one vote");
            foreach(int opt in new[]{1,3}){
                var only=new Baseline();Report last=null;
                for(int i=0;i<4;i++)last=add(only,ProjectVote(i,"sameCause"+i,opt));
                Verify(last.Result.Audit.Kinds==1&&!last.Result.Audit.Cluster,"correlated errors of one type insufficient");
            }
            var env=new Baseline();
            add(env,ProjectVote(1,"1",1));add(env,ProjectVote(2,"2",3));
            Verify(!add(env,ProjectVote(3,"3",3)).Result.Audit.Cluster,"two failing builds and one local error insufficient");
            var parity=new Baseline();
            for(int i=0;i<3;i++)add(parity,ProjectVote(i,"green"+i,0));
            add(parity,ProjectVote(3,"a",1));add(parity,ProjectVote(4,"b",2));
            Verify(!add(parity,ProjectVote(5,"c",4)).Result.Audit.Cluster,"healthy projects retained in denominator");
            var active=new Baseline();
            add(active,ProjectVote(1,"1",1));add(active,ProjectVote(2,"2",2));
            foreach(var r in new[]{ProjectVote(3,"x",4,"low"),ProjectVote(3,"x",4,"high","auto"),ProjectVote(4,"x",4,"high","gpt-5"),ProjectVote(40,"x",4)}){
                add(active,r);Verify(!r.Result.Audit.Cluster&&r.Result.Audit.Projects==0,"mode, model and time window isolated");
            }
            var missing=ProjectVote(6,"5",4);missing.Stats.Workspace="";add(active,missing);
            Verify(missing.Result.Audit.Projects==0,"unknown root is not an independent project");
            var fallback=ProjectVote(7,"6",4);fallback.Fallback=true;add(active,fallback);
            Verify(fallback.Result.Audit.Projects==0&&fallback.Result.Verdict=="明确回退","route override protected");
            var compact=ProjectVote(8,"7",4);compact.Stats.Compressed=true;add(active,compact);
            Verify(compact.Result.Audit.Projects==0,"compaction not a project vote");
            var mixed=ProjectVote(9,"8",4);mixed.Requests=new RequestRecord{Completed=2,Models=new[]{"gpt-6.3-astra","gpt-5"}};add(active,mixed);
            Verify(mixed.Mixed&&mixed.Result.Audit.Projects==0,"mixed request identities excluded");
            var unknown=ProjectVote(10,"9",4,mode:"");add(active,unknown);
            Verify(unknown.Result.Audit.Projects==0,"missing Codex mode excluded");
            var past=new Baseline();
            add(past,ProjectVote(200,"1",1));add(past,ProjectVote(199,"2",2));
            Verify(add(past,ProjectVote(198,"3",4)).Result.Audit.Projects==0,"future activity not visible to earlier decisions");
            foreach(var channel in new[]{"桌面","网页"}){
                var chats=new Baseline();
                for(int i=0;i<5;i++){
                    var r=add(chats,ProjectVote(i,"old"+i,i%2+1,"","gpt-5",false,channel));
                    Verify(r.Result.Audit==null||r.Result.Audit.Projects==0,"loaded history never a simultaneous incident");
                }
                var online=new Baseline();
                add(online,ProjectVote(6,"a",1,"","gpt-5",true,channel));add(online,ProjectVote(7,"b",2,"","gpt-5",true,channel));
                var current=add(online,ProjectVote(8,"c",1,"","gpt-5",true,channel));
                Verify(current.Result.Audit.Cluster&&current.Result.Audit.Projects==3&&current.Result.Verdict!="多项目异常"&&
                    !current.Result.RiskText.Contains("同期多项目"),"fresh chat correlation advisory only");
            }
            var view=new LensApp(true);
            view.Accept(ProjectVote(1,"A",1));view.Accept(ProjectVote(2,"B",2));view.Accept(ProjectVote(3,"C",4));
            view.Open("details");ToggleEvidence(view);Render(view,"audit-projects");
            Verify(DetailsText(view).Contains("跨项目")&&DetailsText(view).Contains("3/3 异常"),"cross-project UI");
        }

        static Report WebTask(int i,string q,string body){
            var v=new Dictionary<string,object>{
                {"id",i.ToString("x24")},{"thread","bbbbbbbbbbbbbbbbbbbbbbbb"},{"selected","gpt-5"},
                {"task","other"},{"check","none"},{"ask",q.Length},{"chars",body.Length},{"fresh",true},
                {"criteria",TaskCriteria.Read(q,body).Cast<object>().ToArray()}};
            var r=WebSource.Decode(Data.Parse(new JavaScriptSerializer().Serialize(v)));
            r.At=DateTime.Now.AddMinutes(-20+i);
            return r;
        }
        static void AuditWeb(){
            string store=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"mock-chat-"+Guid.NewGuid().ToString("N")+".bin");
            try{
                var chat=new Baseline(store);
                chat.Review(WebTask(1,"以后只输出 JSON 对象","好的"));
                chat.Review(WebTask(2,"你好","{}"));
                Verify(chat.Storage==""&&File.Exists(store),"protected web baseline persisted");
                var decoded=Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(store),null,DataProtectionScope.CurrentUser));
                Verify(decoded.Contains("\"Rules\"")&&!decoded.Contains("你好")&&!decoded.Contains("以后")&&!decoded.Contains("bbbbbbbbbbbbbbbbbbbbbbbb"),"persist rule codes without text or raw chat IDs");
                var resumed=new Baseline(store);
                var r=WebTask(3,"继续","[]");resumed.Review(r);
                Verify(r.Stats.FreshMessage&&r.Result.Audit.Remembered==1&&r.Result.Verdict=="疑似遗忘约束","encrypted memory after restart");
                resumed.Review(WebTask(4,"取消之前的要求","好的"));
                var next=new Baseline(store);
                var free=WebTask(5,"继续","[]");next.Review(free);
                Verify(free.Result.Audit==null&&!LensApp.Warning(free),"persist rule cancellation");
                next.ClearChat();
                Verify(new Baseline(store).Total==0,"clear stored chat rules with normal chat reset");
            }finally{if(File.Exists(store))File.Delete(store);}
        }
        static void AuditTrendTests(){
            for(int scenario=0;scenario<4;scenario++){
                var b=new Baseline();
                for(int i=0;i<10;i++)b.Review(ProjectVote(i,"A",0));
                b.Review(ProjectVote(10,"A",1));
                if(scenario==1){
                    b.Review(ProjectVote(11,"B",2));b.Review(ProjectVote(12,"C",4));
                }else if(scenario==2){
                    b.Review(ProjectVote(11,"B",3));b.Review(ProjectVote(12,"C",3));
                }else if(scenario==3){
                    b.Review(ProjectVote(11,"B",1));b.Review(ProjectVote(12,"C",4));
                }
                var current=ProjectVote(13,"A",1);b.Review(current);
                Verify(current.Result.Decline,"statistical drop present under fixed evaluation window "+scenario);
                if(scenario==1)Verify(current.Result.Audit.Cluster&&current.Result.Verdict=="疑似降智","independent failures support an otherwise borderline decline");
                if(scenario==0||scenario==2)Verify(current.Result.Verdict=="同类表现下降"&&LensApp.Warning(current),"two misses or build failures alone remain a warning");
                if(scenario==3)Verify(current.Result.RecentMisses==3&&current.Result.Verdict=="疑似降智","three failures with a stable historical reference remain detectable");
            }
            var reused=new Baseline();
            for(int i=0;i<10;i++)reused.Review(ProjectVote(i,"A",0));
            reused.Review(ProjectVote(10,"B",1));reused.Review(ProjectVote(11,"C",2));
            var late=ProjectVote(12,"A",1);reused.Review(late);
            Verify(late.Result.Decline&&late.Result.Audit.Cluster&&late.Result.Verdict=="同类表现下降","same observations cannot be reused as external corroboration");
            var screen=Transcript.Extract(new[]{new Label("你说"),new Label("请用表格回答"),new Label("ChatGPT 说"),new Label(Plain)},"桌面","app");
            var r=Analysis.Evaluate(screen.Single());new Baseline().Review(r);
            Verify(r.Result.Audit.Pending==1&&r.Result.Audit.Failed==0&&!LensApp.Warning(r),"flattened transcript cannot prove missing Markdown");
            Verify(TaskCriteria.Read("这次例外",Plain).Skip(8).Take(6).All(x=>x==-1),"one-turn exception across categories");
        }
        // Exact dynamic programming for a synthetic stationary sequence.
        // No incidents, no other projects, independent binary outcomes with a
        // 90% pass chance. Estimate at least one strong alert in 100 checks.
        static double ChanceOfAlert(bool strict){
            double[] states=new double[2048];
            states[0]=1;
            bool[,] trigger=new bool[13,2048];
            var r=new Report();
            var current=new Sample{Outcome=0,Series="rule/sum",Test=-1};
            for(int n=6;n<=12;n++){
                for(int s=0;s<(1<<(n-1));s++){
                    var d=new Decision();var history=new List<Sample>();
                    for(int k=0;k<n-1;k++)history.Add(new Sample{Outcome=(s&(1<<k))==0?5:0});
                    AbilityTrend.Compare(current,d,history);
                    if(d.Decline)AbilityTrend.Summarize(r,current,d);
                    trigger[n,s]=d.Decline&&(!strict||d.Verdict=="疑似降智");
                }
            }
            for(int step=1;step<=100;step++){
                double[] next=new double[states.Length];
                for(int i=0;i<states.Length;i++){
                    if(states[i]==0)continue;
                    next[i*2&2047]+=states[i]*.9;
                    if(!trigger[Math.Min(step,12),i])next[(i*2+1)&2047]+=states[i]*.1;
                }
                states=next;
            }
            return 1-states.Sum();
        }
        static void AuditStudy(){
            double previous=ChanceOfAlert(false),now=ChanceOfAlert(true);
            Verify(Math.Abs(previous-.51056)<.00001&&Math.Abs(now-.067628)<.00001,"rolling strong alerts under stationary simulated outcomes");
            Console.WriteLine("Synthetic single-series P(any strong alert, 100 independent trials at 90% pass): {0:F5} -> {1:F5}",previous,now);
        }
        static void TaskAuditTests(){
            AuditCriteriaTests();AuditContextTests();AuditWorkTests();AuditProjectTests();AuditTrendTests();AuditWeb();AuditStudy();
            Console.WriteLine("PASS project isolation, time boundaries, task receipts, forgotten constraints, browser schema and protected history");
        }
    }
}
