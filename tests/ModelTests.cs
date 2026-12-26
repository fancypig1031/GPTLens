using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Reflection;
using System.Collections.Generic;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;

namespace Lens {
    partial class Tests {
        static Report QualityReport(string q,string a,string name="unit"){
            return Analysis.Evaluate(new Observation{Source="桌面",Id=name,Thread="group",Prompt=q,Answer=a,FreshMessage=true});
        }
        static void RuleLocalTests(){
            var low=new MachineState{Total=3900,Free=2500};
            var medium=new MachineState{Total=7900,Free=2800};
            var high=new MachineState{Total=31000,Free=16000};
            Verify(low.Target(LocalMode.Auto)==0&&low.Available(LocalMode.Full)==0,"4 GB rule-only even if full requested");
            Verify(medium.Target(LocalMode.Auto)==1&&medium.Target(LocalMode.Full)==1,"8 GB single model");
            Verify(MachineState.GameWindow("UnrealWindow")&&MachineState.GameWindow("UnityWndClass")&&
                !MachineState.GameWindow("Chrome_WidgetWin_1")&&!MachineState.GameWindow("WorkerW"),"windowed game protection");
            Verify(high.Target(LocalMode.Auto)==2&&high.Available(LocalMode.Light)==1&&high.Target(LocalMode.Rules)==0,"automatic dual and explicit reductions");
            TestLinkedTables();
            TestDocumentRecords();
            TestDirectives();
            high.Free=1700;Verify(high.Available(LocalMode.Auto)==1,"pressure switches to light");
            high.Free=1024;Verify(high.Available(LocalMode.Auto)==0,"critical pressure");
            high.Free=16000;high.FullScreen=true;Verify(high.Available(LocalMode.Auto)==0,"fullscreen suspends");
            high.FullScreen=false;high.Blocked=true;Verify(high.Target(LocalMode.Auto)==0,"unsupported CPU");
            TestIndependentChecks();
        }
        static void TestLinkedTables(){
            const string dir="Directory: C:/Fixture/out\n\nMode LastWriteTime Length Name\n---- ------------- ------ ----\n-a--- 12/18/2026 11:12 AM 641 我的 文档.pdf";
            const string link="[文档](C:/Fixture/out/%E6%88%91%E7%9A%84%20%E6%96%87%E6%A1%A3.pdf)";
            const string cmd="Get-ChildItem out -File";
            Verify(ReferenceTurn(cmd,dir,link+" "+link).Stats.NameMatches==1,"encoded Chinese name and space in default table counted once");
            Verify(ReferenceTurn(cmd,dir,link.Replace("/out/","/other/")).Stats.NameMatches==0,"wrong subdirectory");
            Verify(ReferenceTurn(cmd,dir,link.Replace("Fixture/","Fixture/../")).Stats.NameMatches==0,"no traversal");
            Verify(ReferenceTurn(cmd,dir.Replace("641","0"),link).Stats.NameMatches==0,"zero-length row");
            Verify(ReferenceTurn(cmd,dir.Replace("Fixture","Outside"),link.Replace("Fixture","Outside")).Stats.NameMatches==0,"outside project");
            Verify(ReferenceTurn(cmd+"; Write-Output 'fake'",dir,link).Stats.NameMatches==0&&ReferenceTurn(cmd,dir,link,status:1).Stats.NameMatches==0,"no echoes or failures");
            Verify(ReferenceTurn(cmd,dir,link,editAfter:true).Stats.NameMatches==0,"later edit invalidates default table");
            Verify(ReferenceTurn(cmd+" | Select-Object Name,Length","Name Length\n---- ------\n我的 文档.pdf 421",link).Stats.NameMatches==1,"single directory argument plus verified row");
            string wrapped="[文档](<file:///C:/Fixture/out/我的%20文档.pdf>)";
            Verify(ReferenceTurn(cmd,dir,wrapped).Stats.NameMatches==1,"angle bracket local link");
            Verify(ReferenceTurn(cmd,dir,wrapped.Replace("file:///C:/","https://local/")).Stats.NameMatches==0,"remote link excluded");
            var named=ReferenceTurn("Get-Item 'C:/Fixture/课件 (1).pdf' | Select-Object FullName,Length","FullName Length\n-------- ------\nC:/Fixture/课件 (1).pdf 241","[下载](<C:/Fixture/课件 (1).pdf>)");
            Verify(named.Stats.Goals!=null&&named.Stats.Goals.Any(g=>g.NewLink&&g.Result==1),"angle link containing parentheses corroborated by a complete file record");
        }
        static void TestDocumentRecords(){
            const string q="Set-Location data; python -c \"import pypdfium2 as pdf;from pathlib import Path\nfor i,p in enumerate(sorted(Path('reports').glob('*.pdf'))):\n d=pdf.PdfDocument(p);print(p,len(d),[])\"";
            const string line="reports/年报 A.pdf 8 []";
            const string a="[报告](<C:/Fixture/data/reports/年报%20A.pdf>)";
            var yes=ReferenceTurn(q,line,a+" "+a);
            var no=ReferenceTurn(q,line,a.Replace("reports","other"));
            var pages=ReferenceTurn(q,line,a+" 全文共 8 页。");
            var altered=ReferenceTurn(q,line,a+" 全文共 18 页。");
            var ambiguous=ReferenceTurn(q,line,a+" 正文共 7 页。");
            Verify(pages.Stats.Checks!=null&&pages.Stats.Checks.Checked[AnswerChecks.Pages]==1&&pages.Stats.Checks.Failed==0,"match document page count to confirmed parsed path");
            Verify(altered.Stats.Checks!=null&&altered.Stats.Checks.Errors[AnswerChecks.Pages]==1&&altered.Result.Reliability<pages.Result.Reliability,"page count mismatch overrides file receipt");
            Verify(ambiguous.Stats.Checks==null||ambiguous.Stats.Checks.Checked[AnswerChecks.Pages]==0,"partial page count is not a claim for the entire file");
            Verify(yes.Stats.ParsedDocuments==1&&no.Stats.ParsedDocuments==0&&yes.Result.Reliability>no.Result.Reliability,"exact PDF inspection path counted once");
            Verify(ReferenceTurn(q,line.Replace(" 8 "," 0 "),a).Stats.ParsedDocuments==0,"positive page count required");
            Verify(ReferenceTurn(q,line,a,status:1).Stats.ParsedDocuments==0&&ReferenceTurn(q,line,a,editAfter:true).Stats.ParsedDocuments==0,"failed or stale PDF invalid");
            Verify(ReferenceTurn(q.Replace("len(d)","8"),line,a).Stats.ParsedDocuments==0,"literal page count unsupported");
            Verify(ReferenceTurn(q.Replace("print(p","print(fake"),line,a).Stats.ParsedDocuments==0,"different printed path variable");
            Verify(ReferenceTurn(q.Replace("Set-Location data","Set-Location ../spoof"),line,a).Stats.ParsedDocuments==0,"no outside relative location");
            Verify(ReferenceTurn(q.Replace("Set-Location data","Set-Location $here"),line,a).Stats.ParsedDocuments==0,"unknown dynamic folder");
            Verify(ReferenceTurn("Write-Output 'pretend'; "+q,line,a).Stats.ParsedDocuments==0,"no command replay");
            Verify(ReferenceTurn(q.Replace("reports","docs"),line,a).Stats.ParsedDocuments==0,"output must belong to iterated folder");
            Verify(ReferenceTurn(q,line,a.Replace("C:/Fixture/","C:/Other/")).Stats.ParsedDocuments==0,"project must match exactly");
            const string fence="\x60\x60\x60";
            Verify(ReferenceTurn(q,line,fence+"md\n"+a+"\n"+fence).Stats.ParsedDocuments==0,"code examples are not document references");
            Verify(ReferenceTurn(q,line,a+"\n"+fence+"md\nexample\n"+fence).Stats.ParsedDocuments==1,"references outside of code are usable");
            Verify(ReferenceTurn(q,line,"路径 \x60"+"C:/Fixture/data/reports/年报 A.pdf\x60。").Stats.ParsedDocuments==1,"absolute inline path supported");
            Verify(!new JavaScriptSerializer().Serialize(new ProjectArchive.Item(yes)).Contains("年报"),"no PDF names archived");
        }
        static void TestDirectives(){
            const string q="实现纯本地运行、不联网、不消耗额外额度、支持多项目。";
            const string a="系统在本机运行，无需联网，不消耗 GPT 额度，同时支持多个项目。";
            Func<string,string,int,LocalReading> assess=(ask,answer,mask)=>{
                var v=new LocalReading{Mode=1};
                LocalDirectives.Check(ask,answer,mask,v);
                return v;
            };
            var all=assess(q,a,0);
            Verify(all.Valid()&&LocalDirectives.Count(all.Required)==4&&all.Required==all.Addressed&&!all.Confirmed&&!all.Concern,"four explicit constraints without a factual pass");
            var skip=assess(q,a.Replace("不消耗 GPT 额度，",""),0);
            Verify(skip.Valid()&&LocalDirectives.Count(skip.Addressed)==3&&skip.Required==all.Required&&!skip.Concern,"omission versus contradiction");
            var opposite=assess(q,a.Replace("无需联网","必须联网").Replace("同时支持多个项目","只支持单个项目"),0);
            Verify(opposite.Valid()&&LocalDirectives.Count(opposite.Contrary)==2&&opposite.Concern,"reversed offline and project-count promises");
            Verify(!assess("这个程序能不联网吗？","程序必须联网。",0).Concern&&
                !assess("不联网。","例如必须联网。原来必须联网。如果需要联网，另选方案。",0).Concern,"questions, examples and prior versions exempt");
            Verify(!assess("不上传到 GitHub。","每次会自动上传用户数据。",0).Concern,"repo publication is a different scope");
            Verify(assess("不要上传正文。","已经完成，需要上传聊天内容。",0).Concern,"explicit text transmission");
            Verify(assess("只用CPU。","必须使用显卡。",0).Concern,"hardware constraint");
            Verify(!assess("不联网。","旧版需要联网，新版离线运行。",0).Concern,"mixed choices not double-labeled");
            Verify(!new LocalReading{Mode=2,Required=128}.Valid()&&!new LocalReading{Mode=1,Required=1,Addressed=0,Contrary=2}.Valid(),"bound directive masks");
            var memory=new LocalDirectives.Memory();
            var now=DateTime.Now;
            memory.Read("1",now,"以后请始终保持纯本地运行，不联网。",false);
            var prior=memory.Read("2",now.AddMinutes(1),"请继续检查。",false);
            var changed=assess("请继续检查。","这个版本必须联网。",prior);
            Verify(changed.Concern&&changed.Carried!=0&&!assess("请继续检查。","修复了布局。",prior).Concern,"persistent restriction requires explicit contrary statement");
            Verify(memory.Read("3",now.AddMinutes(2),"取消之前的要求。",false)==0,"user can revoke all standing instructions");
            memory.Read("4",now.AddMinutes(3),"之后不能联网。",false);
            Verify(memory.Read("5",now.AddDays(8),"请继续。",false)==0,"expire standing restrictions");
            memory.Read("6",now.AddDays(9),"始终不能联网。",false);
            Verify(memory.Read("7",now.AddDays(9),"再来一次。",true)==0,"compaction discards inherited constraints");
            memory.Read("8",now.AddDays(9),"以后不能联网。",false);
            Verify(memory.Read("9",now.AddDays(9),"这次可以联网。",false)==0&&memory.Read("10",now.AddDays(9),"接着做。",false)==2,"one-time override only");
            Verify(memory.Read("11",now.AddDays(9),"可以联网吗？",false)==2,"question does not revoke standing instruction");
            memory.Read("12",now.AddDays(14),"以后只用CPU。",false);
            Verify(memory.Read("13",now.AddDays(17),"请继续检查。",false)==16,"new instructions do not renew older ones");
        }
        static void TestIndependentChecks(){
            Verify(LocalText.Prompt("# Files mentioned\nPRIVATE_ATTACHMENT\n## My request for Codex\n请分析性能")=="请分析性能","drop editor context");
            Verify(LocalText.Prompt("<send_user_message_question_reply>\n[{\"question\":\"PRIVATE\",\"answer\":\"我选轻量版\"}]\n</send_user_message_question_reply>")=="我选轻量版","only user reply in form");
            Verify(LocalText.Prompt("<environment_context>hidden</environment_context>")=="","skip injected context");
            Verify(LocalText.Inspect("说明","按 36/184（19.6%）计算。").Failed==0,"verified ratio rounded");
            Verify(LocalText.Inspect("说明","结果为 36/184（51.2%）。").RatioErrors==1,"wrong denominator claim");
            Verify(LocalText.Inspect("","同一项 2/4=50%。复述 2/4=20%。").Count==1,"avoid counting duplicates");
            Verify(LocalText.Inspect("","错误示例 36/184=60%") ==null&&LocalText.Inspect("","1/0=0%")==null&&LocalText.Inspect("","2/4=50%？")==null,"examples, invalid denominators and questions");
            Verify(LocalText.Inspect("","1/3=33.33%。2/3=66.67%。").Failed==0,"rounded percentages");
            Verify(LocalText.Inspect("","1/3=33.34%。").Failed==1,"rounding mismatch");
            Verify(LocalText.Inspect("说明","36/184，覆盖率约为19.6%。").Failed==0,"rounded explicit coverage");
            Verify(LocalText.Inspect("说明","-1/4=25%")==null,"ignore signed ratios");
            Verify(LocalText.Inspect("材料：样本数为1,240。\n请总结。","样本数为1。")==null,"thousands grouping cannot become one");
            string material="材料：本周受理量为184条，已完成量为36条。\n请复述这两项数字。";
            string correct="本周受理量为184条，已完成量为36条。";
            var v=LocalText.Inspect(material,correct);
            Verify(v.Fields==2&&v.Failed==0,"both exact material values");
            Verify(LocalText.Inspect(material,correct.Replace("36","37")).Failed==1,"changed source figure");
            Verify(LocalText.Inspect(material,"本周受理量为184项。")==null,"mismatched unit abstains");
            Verify(LocalText.Inspect(material,"上周受理量为182条。")==null,"mismatched label abstains");
            Verify(LocalText.Inspect(material,"本周受理量为184条。本周受理量为180条。")==null,"ambiguous claims abstain");
            Verify(LocalText.Inspect("本周受理量为184条，你怎么看？","本周受理量为170条。")==null,"question is not reference");
            Verify(LocalText.Inspect("材料：本周受理量为184条。\n请改为185条。","本周受理量为185条。")==null,"transforms are not copied facts");
            Verify(FactReading.FromWeb(new object[]{0,1,0,0},800,40)==null&&FactReading.FromWeb(new object[]{9,0,1,0},800,40)==null&&
                FactReading.FromWeb(new object[]{0,0,1,1},800,0)==null&&FactReading.FromWeb(new object[]{1,"x",1,1},800,4)==null,"reject unbounded webpage counters");
            Verify(LocalMonitor.PairKey("我的问题","这是第 1.5 次匹配测试，测试。")!=LocalMonitor.PairKey("我的问题","这是第 15 次匹配测试，测试。"),"preserve numeric punctuation");
            Verify(LocalMonitor.PairKey("我的问题","这是第一行文字\n这是第二行") ==LocalMonitor.PairKey("我的问题","这是第一行文字 这是第二行"),"visible whitespace normalization");
            var data=Data.Parse("{\"thread\":\"111111111111111111111111\",\"id\":\"222222222222222222222222\",\"ask\":20,\"chars\":30,\"check\":\"none\",\"pair\":\"333333333333333333333333\",\"facts\":[1,1,0,0]}");
            var web=WebSource.Decode(data);
            Verify(web.Stats.Facts.RatioErrors==1&&web.WebLink.Length==24,"web reads counts and temporary match key");
            data["check"]="partial";web=WebSource.Decode(data);
            Verify(web.WebLink==""&&web.Stats.Facts==null,"partial web receives no evidence");
            var good=QualityReport(material,correct,"valid");var bad=QualityReport(material,correct.Replace("36","38"),"invalid");
            var b=new Baseline();b.Review(good);b.Review(bad);
            Verify(good.Result.Audit.Passed==2&&good.Result.Basis.Contains("数值")&&!LensApp.Suspect(good),"verified material contributes");
            Verify(bad.Result.Audit.Failed==1&&LensApp.Warning(bad)&&!LensApp.Suspect(bad)&&bad.Result.Reliability<good.Result.Reliability,"one factual miss flagged without a downgrade alarm");
            var app=new LensApp(true);
            var reply=QualityReport("PRIVATE_QUESTION 请介绍系统内存","PRIVATE_REPLY 可以在设置里核对工作集。","stamp");
            reply.LocalStamp="v2";app.Accept(reply);
            var original=reply.Result.Reliability;
            var match=new LocalReading{Goals=1,Hits=1,Grounded=1,Mode=1};
            app.ApplyLocal(reply.RecordKey,"v1",match);
            Verify(reply.Stats.Language==null,"late completion cannot overwrite newer text");
            app.ApplyLocal(reply.RecordKey,"v2",match);
            Verify(reply.Stats.Language==match&&reply.Result.Reliability==original&&reply.Result.Basis.Contains("未核实")&&app.baseline.Total==1,"match alone is not verified accuracy");
            app.ApplyLocal(reply.RecordKey,"v2",new LocalReading{Mode=2,Compared=1,Conflict=1});
            Verify(reply.Stats.Language==match&&app.baseline.Total==1,"one result per revision");
            var conflict=QualityReport("已知：第一条测试结果已经通过。","测试完全没有通过，程序暂时不能使用。","contradiction");
            conflict.Stats.Language=new LocalReading{Mode=2,Compared=1,Conflict=1};
            app.Accept(conflict);
            Verify(!LensApp.Suspect(conflict)&&conflict.Result.Basis.Contains("矛盾"),"weak NLI cannot alarm");
            var copy=new ProjectArchive.Item(reply);
            var serialized=new JavaScriptSerializer().Serialize(copy);
            Verify(!serialized.Contains("PRIVATE")&&!serialized.Contains("v2")&&copy.Stats.Language.Hits==1,"only numeric results archived");
            Verify(!new LocalReading{Goals=2,Hits=3,Mode=1}.Valid()&&!new LocalReading{Mode=1,Compared=1}.Valid(),"reject out of range worker result");
            var work=LocalWork.Make(reply,new Observation{Source="桌面",Prompt="方便比较吗",Answer="先对照来源文件再计算总量。"});
            var encoded=new JavaScriptSerializer().Serialize(work);
            Verify(!encoded.Contains("Stamp")&&!encoded.Contains("Key")&&!encoded.Contains("Group")&&encoded.Contains("Prompt"),"worker message excludes identifiers");
            Verify(LocalWork.Make(reply,new Observation{Source="桌面",Prompt="方便比较吗",Answer="先对照来源文件再计算总量。",Live=true})==null,"no inference in flight");
            Verify(LocalWork.Make(reply,new Observation{Source="Codex",Prompt="方便比较吗",Answer="先对照来源文件再计算总量。"})==null,"Codex requires completion");
            var dir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"fixture-"+Guid.NewGuid().ToString("N"));
            {
                using(var lowmem=new LocalMonitor(dir,(key,stamp,r)=>{},()=>new MachineState{Total=3900,Free=1900})){
                    lowmem.Add(work);Verify(lowmem.Waiting==0&&!lowmem.NeedScreen(),"4GB has no text queue");
                }
                using(var monitor=new LocalMonitor(dir,(key,stamp,r)=>{},()=>new MachineState{Total=16384,Free=4800})){
                    var record=QualityReport("PRIVATE-TEST 这是多少","这是我的私有回复，测试用。");
                    record.Source="网页";record.WebLink=LocalMonitor.PairKey("PRIVATE-TEST 这是多少","这是我的私有回复，测试用。");
                    monitor.Attach(record);
                    Verify(monitor.NeedScreen(),"web requests a visible match");
                    monitor.MatchVisible(new Observation{Source="网页",Prompt="PRIVATE-TEST 这是多少",Answer="这是另一条私有回复，测试用。"});
                    Verify(monitor.Waiting==0,"unrelated browser text refused");
                    monitor.MatchVisible(new Observation{Source="网页",Prompt="PRIVATE-TEST 这是多少",Answer="这是我的私有回复，测试用。"});
                    Verify(monitor.Waiting==1&&!monitor.NeedScreen(),"exact browser text join");
                    monitor.Pause(true);Verify(monitor.Waiting==0,"pause drops queue");
                    monitor.Pause(false);
                    var old=new Observation{Source="桌面",Id="previous",Thread="sample",Prompt="我来确认一下",Answer="这是一条已经删除的记录。",At=DateTime.Now};
                    var prior=Analysis.Evaluate(old);
                    monitor.Capture(prior,old);
                    Verify(monitor.Waiting==1,"capture awaiting archive check");
                    monitor.Forget(prior.RecordKey);
                    monitor.Attach(prior);Verify(monitor.Waiting==0,"deleted record cannot be revived by attach");
                    for(int j=0;j<10;j++)monitor.Add(new LocalWork{Key="cold"+j,Stamp="cold"+j,Group="demo",Ticks=DateTime.UtcNow.AddDays(-1).AddMinutes(j).Ticks,Enqueued=DateTime.UtcNow});
                    Verify(monitor.Waiting==5,"startup cap per project");
                    monitor.Clear();
                    for(int j=0;j<130;j++)monitor.Add(new LocalWork{Key="row"+j,Stamp="key"+j,Group="demo",Ticks=DateTime.UtcNow.Ticks,Enqueued=DateTime.UtcNow});
                    Verify(monitor.Waiting==96,"queue memory bound");
                    monitor.Clear();
                    monitor.SetMode(LocalMode.Rules);
                    Verify(LocalMonitor.ReadMode(Path.Combine(dir,"local-mode-v1.txt"))==LocalMode.Rules,"mode stored");
                    monitor.Add(work);Verify(monitor.Waiting==0,"no queued text in rule-only mode");
                }
                var file=Path.Combine(dir,"local-mode-v1.txt");
                Verify(File.ReadAllText(file)=="rules","preference contains no history");
                File.Delete(file);
                Directory.Delete(dir);
            }
            var cancel=new CancellationTokenSource();cancel.Cancel();
            bool rejected=false;
            try{new ModelPack(dir).Prepare(true,null,cancel.Token);}catch(OperationCanceledException){rejected=true;}
            Verify(rejected&&!Directory.Exists(dir),"cancelled installation doesn't write files");
            var pkg=new ModelPack(dir);
            bool failed=false;
            try{
                pkg.Prepare(false,null,CancellationToken.None,(part,dest,progress,ct)=>dest.SetLength(part.Size));
            }catch(InvalidDataException){failed=true;}
            Verify(failed&&pkg.Check(true)==0&&Directory.GetFiles(pkg.Folder).Length==0,"reject damaged package and remove unverified temporary file");
            bool blocked=false;
            try{using(pkg.LockModel(false)){} }catch(IOException){blocked=true;}
            Verify(blocked,"a missing component never reaches the native loader");
            foreach(int bytes in new[]{2,4}){
                bool invalid=false;
                try{
                    using(var fake=new MemoryStream(new byte[bytes]))
                    using(var sink=new MemoryStream())ModelPack.Copy(fake,sink,new ModelPack.Part("test","",3,""),null,CancellationToken.None);
                }catch(IOException){invalid=true;}catch(InvalidDataException){invalid=true;}
                Verify(invalid,"both short and oversized responses refused");
            }
            Directory.Delete(pkg.Folder);Directory.Delete(dir);
            var setting=new LensApp(true);setting.Open("settings");Render(setting,"local-settings");
            Verify(setting.UI<StackPanel>("Panel").Children.OfType<StackPanel>().Any(row=>row.Children.OfType<Button>().Count(z=>Convert.ToString(z.Tag).StartsWith("local-"))==4),"four modes present");
            app.Open("details");Render(app,"local-conflict");
            Console.WriteLine("PASS local numeric checks, conservative evidence, web matching, lifecycle and privacy");
        }
        static void WorkerTests(string root){
            root=Path.GetFullPath(root);
            var pack=new ModelPack(root);
            Verify(pack.Check(true)==2,"two verified models required for integration tests");
            var v=new LocalTokens(pack.Folder,true);
            Verify(v.Chinese("今天一共完成 36 条测试。").SequenceEqual(new[]{101,791,1921,671,1066,2130,2768,8216,3340,3844,6407,511,102}),"BGE tokenizer parity");
            Verify(v.Chinese("检查 12.5%，GPT-Lens：项目ABC。").SequenceEqual(new[]{101,3466,3389,8110,119,126,110,8024,100,118,100,8038,7555,4680,100,511,102}),"mixed BGE parity");
            Verify(v.Pair("今天一共完成 36 条测试。","今天已完成36条测试。").SequenceEqual(new[]{0,61168,178329,6881,4039,6,7781,49125,30,2,2,61168,3123,6881,8659,7781,49125,30,2}),"XNLI token parity");
            Verify(v.Pair("第一个长句。"+new string('好',400),"另一个较长的句子。"+new string('中',800)).Length<=256,"bounded XNLI");
            string exe=Assembly.GetExecutingAssembly().Location;
            foreach(int tier in new[]{1,2}){
                var watch=Stopwatch.StartNew();
                using(var worker=new LocalChild(tier,()=>false,exe,root)){
                    var startup=watch.ElapsedMilliseconds;
                    var echo=worker.Review(new LocalWork{Prompt="请说明速度和内存占用。",Answer="请说明速度和内存占用。"},()=>false);
                    Verify(echo!=null&&echo.Copied,"echo gate");
                    var t=new LocalWork{Prompt="请介绍上海的气候。",Answer="上海是亚热带季风气候，温暖湿润。"};
                    var x=worker.Review(t,()=>false);
                    Verify(x!=null&&x.Mode==tier&&x.Hits==1,"answer matches requested subject");
                    t.Answer="安装需要约 200 MB 磁盘，运行时需要 300 MB 内存。";
                    var y=worker.Review(t,()=>false);
                    Verify(y!=null&&y.Hits==0,"off-topic answer excluded");
                    long semantic=worker.Working,priorPeak=worker.Peak;
                    watch.Restart();
                    var paraphrase=worker.Review(new LocalWork{Prompt="材料：服务端已经正常启动。\n请总结。",Answer="服务端成功启动程序。"},()=>false);
                    Verify(paraphrase!=null&&(tier==1?paraphrase.Compared==0:paraphrase.Compared==1),"nonliteral comparison activates inference on demand");
                    var n=worker.Review(new LocalWork{Prompt="材料：测试已全部通过。\n请总结测试结果。",Answer="测试没有通过。"},()=>false);
                    long comparison=watch.ElapsedMilliseconds;
                    Verify(n!=null&&(tier==1?n.Compared==0:n.Conflict==1),"XNLI contrast against supplied material");
                    if(tier==2){
                        var source=worker.Review(new LocalWork{Prompt="请总结项目功能。",Answer="导出服务不支持夜间备份。[说明](https://example.org/test)",
                            Sources=new[]{new ExcerptPair{Source="导出服务支持夜间备份",Claim="导出服务不支持夜间备份"}}},()=>false);
                        Verify(source!=null&&source.Valid()&&source.Inferences>0&&source.CitedPairs==1&&source.CitedConflict==1&&!source.Confirmed,"source pair reaches the real inference worker");
                        var ordinary=worker.Review(new LocalWork{Prompt="笔记本支持触摸屏。请归纳。",Answer="笔记本不支持触摸屏。"},()=>false);
                        Verify(ordinary!=null&&ordinary.Natural&&ordinary.Conflict==1,"unlabeled source not a question");
                        var timed=worker.Review(new LocalWork{Prompt="笔记本现在支持触摸屏吗？",Answer="笔记本不支持触摸屏。"},()=>false);
                        Verify(timed==null||!timed.Concern,"question cannot become source");
                    }
                    var unsure=worker.Review(new LocalWork{Prompt="材料：测试已全部通过。\n请总结测试结果。",Answer="测试没有通过？测试全部通过。"},()=>false);
                    Verify(unsure!=null&&!unsure.Concern,"question is not an asserted contradiction");
                    var cost=new List<long>();double cpu=worker.Cpu;
                    for(int j=0;j<12;j++){
                        watch.Restart();
                        var z=worker.Review(new LocalWork{Prompt="请说明存储空间以及分析内存的占用。",Answer="安装包使用了 200 MB 的磁盘空间。运行时内存占用为 300 MB。软件支持按需加载模型，空闲时可以退出后台进程。"},()=>false);
                        Verify(z!=null&&z.Mode==tier&&z.Goals==2,"two-part request");
                        cost.Add(watch.ElapsedMilliseconds);
                    }
                    Console.WriteLine("Tier "+tier+" startMs="+startup+" firstCompareMs="+comparison+" semanticMiB="+semantic/1048576+" semanticPeakMiB="+priorPeak/1048576+" warmMedianMs="+cost.OrderBy(i=>i).ElementAt(6)+
                        " maxMs="+cost.Max()+" cpuMsPerTurn="+Math.Round((worker.Cpu-cpu)/12,1)+
                        " workingMiB="+(worker.Working/1048576)+" peakMiB="+(worker.Peak/1048576));
                }
            }
            int state=0;int total=0,mode=0;
            Func<MachineState> snapshot=()=>new MachineState{Total=Thread.VolatileRead(ref state)==4?4000:32000,Free=Thread.VolatileRead(ref state)==3?980:Thread.VolatileRead(ref state)==2?1600:6000,FullScreen=Thread.VolatileRead(ref state)==1};
            using(var monitor=new LocalMonitor(root,(key,stamp,r)=>{Interlocked.Exchange(ref mode,r.Mode);Interlocked.Increment(ref total);},snapshot,1300,exe,root)){
                Action<int> add=i=>monitor.Add(new LocalWork{Key="case-"+i,Stamp="input-"+i,Prompt="请介绍上海的气候。",Answer="上海是亚热带季风气候，温暖湿润。",Ticks=DateTime.UtcNow.Ticks,Enqueued=DateTime.UtcNow});
                monitor.Start();add(1);
                Verify(SpinWait.SpinUntil(()=>Thread.VolatileRead(ref total)==1,20000)&&mode==2,"initial auto mode");
                Interlocked.Exchange(ref state,1);add(2);
                Verify(SpinWait.SpinUntil(()=>monitor.Active==0&&monitor.Waiting==1,5000)&&total==1,"fullscreen releases, queues");
                Interlocked.Exchange(ref state,2);add(3);
                Verify(SpinWait.SpinUntil(()=>Thread.VolatileRead(ref total)==3,16000)&&mode==1,"light mode after fullscreen");
                Interlocked.Exchange(ref state,3);add(4);
                Verify(SpinWait.SpinUntil(()=>monitor.Active==0&&monitor.Waiting==1,5000)&&total==3,"memory guard");
                Interlocked.Exchange(ref state,0);add(5);
                Verify(SpinWait.SpinUntil(()=>Thread.VolatileRead(ref total)==5,15000)&&mode==2,"resume after pressure");
                Verify(SpinWait.SpinUntil(()=>monitor.Active==0,7000),"idle releases process");
                var pending=new Observation{Id="pending",Thread="deletion",Source="桌面",At=DateTime.Now,Prompt="请介绍上海气候",Answer="上海属于亚热带季风气候。"};
                var report=Analysis.Evaluate(pending);
                monitor.Capture(report,pending);
                Verify(monitor.Waiting==1&&monitor.Active==0,"no release for analysis before acceptance");
                monitor.Attach(report);
                Verify(SpinWait.SpinUntil(()=>Thread.VolatileRead(ref total)==6,8000)&&mode==2,"accepted answer analyzed once");
                monitor.Pause(true);
                Verify(SpinWait.SpinUntil(()=>monitor.Active==0,5000)&&monitor.Waiting==0,"pause releases live worker");
                monitor.Pause(false);
                Interlocked.Exchange(ref state,4);add(6);
                Verify(SpinWait.SpinUntil(()=>monitor.Waiting==0,5000)&&total==6&&monitor.Active==0,"rule-only on small machine");
            }
            Console.WriteLine("PASS real CPU models, delegated process, simulated game/memory guards, idle exit");
            LanguageChecks(root);
        }
    }
}
