using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Web.Script.Serialization;

namespace Lens {
    partial class Tests {
        static AnswerChecks ReviewBody(string q,string a,Metrics m=null,bool flat=false){
            return CheckBag.Inspect(m??new Metrics(),q,a,flat,true)??new AnswerChecks();
        }
        static void ReviewMeasuring(){
            Action<string,string,int,int> check=(q,a,n,error)=>{
                var c=ReviewBody(q,a);
                Verify(c.Valid()&&c.Total==n&&c.Failed==error,"explicit review "+q+" / "+a+" -> "+c.Detail);
            };
            check("预算已用金额为4万元。","预算已用金额是40000元。",1,0);
            check("已完成数量为56项。请复述。","已完成数量为65项。",1,1);
            check("统计一下一周变化。","从48条到36条，下降25%。",1,0);
            check("统计时间。","从100秒到2分钟，下降20%。",1,1);
            check("说明数值变化。","覆盖率从10%到20%，提高10%。",0,0);
            check("说明数值变化。","覆盖率从10%到20%，提高10个百分点。",1,0);
            check("统计。","2小时 = 7200秒。",1,0);
            check("统计。","1GiB = 1000MiB。",1,1);
            check("统计。","1秒 = 0分钟。",1,1);
            check("统计。","1秒 ≈ 0分钟。",1,0);
            check("统计。","3分钟 > 190秒。",1,1);
            check("统计。","16分钟 ≤ 1小时。",1,0);
            check("统计。","20人 > 19件。",0,0);
            check("统计。","过去6天共完成120件，平均每天20件。",1,0);
            check("统计。","8人合计支出240元，平均每人32元。",1,1);
            check("统计。","本周共消耗42度电，平均每天7度。",0,0);
            check("统计。","完整一周共消耗42度电，平均每天7度。",1,1);
            check("统计。","总计4项中有1项，占比22%。",1,1);
            check("统计。","结果：8元 × 20% = 1.6元。",1,0);
            check("统计。","结果：12个 ÷ 3 = 4个。",1,0);
            check("核验。","错误示例：4+6=11。",0,0);
            check("核验。","如果 4+6=11 呢？",0,0);
            check("核验。","2 + 3 + 4 = 9。",0,0);
            check("核验。","0/0=0。",0,0);
            check("核验。","1/3≈0.33。",1,0);
            check("核验。","2+4=6。2+4=7。2+4=6。",1,1);
            check("核验。","> 1.5小时 = 16分钟\n\x60\x60\x60\n1.5小时 = 16分钟\n\x60\x60\x60",0,0);
            check("总结材料。","| 来源 | 金额（元） |\n|---|---|\n| 甲 | 1,020 |\n| 乙 | 30 |\n| 合计 | 1050 |",1,0);
            check("总结材料。","| 来源 | 费用 |\n|---|---|\n| 甲 | 10元 |\n| 乙 | 3元 |\n| 合计 | 16元 |",1,1);
            check("总结材料。","| 编号 | 单价 |\n|---|---|\n| A | 10元 |\n| B | 3元 |\n| 合计 | 10元 |",0,0);
            check("入库总量为二百四十件。","入库总量是240件。",1,0);
            check("总量为三百二件。","总量为320件。",0,0);
            check("总量为2,001件。","总量为2件。",1,1);
            check("总量为2,01件。","总量为201件。",0,0);
            check("报名人数为15人。报名人数为25人。","报名人数为45人。",0,0);
            check("库存数量为30件。","剩余数量为30件。",0,0);
            check("库存数量为30件。","昨天，库存数量为31件。",0,0);
            check("库存数量为30件。","昨天库存数量为31件。",0,0);
            check("库存数量为30件。","库存数量为30人。",0,0);
            check("按库存数量为30件，改为31件。","库存数量为31件。",0,0);
            check("请给出三种方案。","- 加缓存\n- 用队列\n- 按需读取",1,0);
            check("请列出至少三种建议。","- 加缓存\n- 用队列",1,1);
            check("请列出三个建议。","可以先观察，再关闭后台。还有一个方案是分批。",0,0);
            check("请列出三个建议。","1. 关闭后台\n2. 添加缓存\n2. 按需加载",0,0);
            check("请列出三个建议。","1. 关闭后台\n2. 添加缓存\n- 按需加载",0,0);
            check("给出官网网址。","请自己查找官网网址。",1,1);
            check("给出官网网址。","无法核实来源，不提供链接。",0,0);
            check("附上来源链接。","参考 https://www.example.com/docs",1,0);
            check("提供两个参考网址。","[1](https://example.com/demo#a) 和 [2](https://example.com/demo#b)",1,1);
            check("列出两个来源链接。","[1](https://example.com/a) 和 [2](https://example.com/b)",1,0);
            check("答复必须包含「耗时」和「准确率」。","耗时一秒。",2,1);
            check("请不要出现「方案甲」。","只讨论方案乙。",1,0);
            check("汇报。","分为三类：\n\n- 生产队\n- 后勤队",1,1);
            check("汇报。","分为三类：\n- 生产队\n- 后勤队\n- 技术组",1,0);
            check("汇报。","分为三类：\n- 生产队\n- 后勤队\n还包括技术组。",0,0);
            check("输出文件链接。","[manual.pdf](C:/Fixture/demo.pdf)",0,0);
            check("输出文件链接。","[manual.pdf](C:/Fixture/manual.bin)",1,1);
            check("输出文件链接。","[manual.pdf](C:/Fixture/manual.other)",1,1);
            check("输出文件链接。","[manual.pdf](C:/Fixture/manual.pdf)",1,0);
            check("输出文件链接。","[PDF](https://example.org/share)",0,0);
            check("请分析原因并给出方案。","建议先测试内存。",0,0);
            var c0=ReviewBody("请分析原因并给出方案。","建议先测试内存。");
            Verify(c0.Missing!=0&&c0.Addressed!=0,"missing part soft");
            Verify(ReviewBody("请列出三个建议。","- 甲方\n- 乙方",null,true).Total==0,"flat DOM cannot disprove a list");
            Verify(ReviewBody("提出三个建议。",new string(' ',32001)).Empty,"oversize response ignored");
            Verify(!new AnswerChecks{Checked=new int[4]}.Valid(),"malformed counter size");
            Verify(!new AnswerChecks{History=1}.Valid(),"history count must be backed by actual matched values");
            var bag=new CheckBag();
            foreach(int i in Enumerable.Range(0,40))bag.Mark(0,"field"+i,true);
            bag.Mark(0,"field1",false);bag.Mark(0,"field1",false);
            Verify(bag.Row.Checked[0]==8&&bag.Row.Errors[0]==1,"bounded, contradictions win");
        }
        static void SelfContext(){
            var trail=new QuestionTrail();var when=DateTime.UtcNow.AddHours(-3);
            trail.Read("01",when,"A","电池容量为20件。笔记本支持触摸屏。",false);
            var current=trail.Read("02",when.AddMinutes(1),"A","根据我刚给的笔记本参数，复述状态。",false);
            var m=new Metrics{Context=current};
            var checked1=ReviewBody("根据我刚给的笔记本参数，复述状态。","电池容量为20件。笔记本不支持触摸屏。",m);
            Verify(checked1.History==1&&checked1.Checked[AnswerChecks.Earlier]==1&&checked1.Failed==1,"previous fact plus negation");
            Verify(ReviewBody("根据我刚给的笔记本参数，复述状态。","平板电脑不支持触摸屏。",m).Total==0,"different subject");
            Verify(ReviewBody("据此继续。","新版本的笔记本不支持触摸屏。",m).Total==0,"changed version");
            Verify(ReviewBody("据此继续。","如果笔记本不支持触摸屏。",m).Total==0,"hypothetical");
            Verify(ReviewBody("根据前面的记录核实真伪。","笔记本不支持触摸屏。",m).Total==0,"disputed source");
            Verify(current==trail.Read("02",when.AddMinutes(1),"A","根据我刚给的笔记本参数，复述状态。",false),"duplicate publication idempotent");
            Verify(trail.Read("03",when.AddMinutes(2),"A","另外做个总结。",false).Previous==null,"no ambient carry");
            Verify(trail.Read("04",when.AddMinutes(3),"B","按刚才的要求。",false).Previous==null,"workspace boundary");
            foreach(string reset in new[]{"新项目","我更正数据，库存数量改为30件。","忽略上面。","换个问题吧。","从头开始。"}){
                var t=new QuestionTrail();t.Read("x",when,"A","库存数量为40件。",false);
                t.Read("y",when.AddSeconds(1),"A",reset,false);
                var v=t.Read("z",when.AddSeconds(2),"A","前面提供的库存数量是多少？",false);
                Verify(v.Previous==null||v.Previous.Values.Count==0,"clear prior on reset "+reset);
            }
            trail=new QuestionTrail();trail.Read("1",when,"A","库存数量为40件。",false);
            trail.Read("2",when.AddSeconds(1),"A","库存数量为30件。",false);
            var ambiguous=trail.Read("3",when.AddSeconds(2),"A","请沿用前面的信息。",false);
            Verify(ambiguous.Previous!=null&&ambiguous.Previous.Values.Count==0,"conflicting values do not vote");
            for(int i=4;i<=10;i++)trail.Read(i.ToString(),when.AddMinutes(i),"A","一个问题。",false);
            Verify(trail.Read("11",when.AddHours(1),"A","据此继续。",false).Previous==null,"six turn limit");
            trail.Read("12",when.AddHours(2),"A","库存数量为40件。",false);
            Verify(trail.Read("13",when.AddHours(28),"A","据此继续。",false).Previous==null,"24 hour limit");
            trail.Read("14",when.AddHours(29),"A","库存数量为40件。",false);
            Verify(trail.Read("15",when.AddHours(30),"A","据此继续。",true).Previous==null,"compression boundary");
            var grammar=new QuestionTrail();grammar.Read("1",when,"A","为什么慢，同时给出优化方案。",false);
            Verify(grammar.Read("2",when.AddMinutes(1),"A","继续。",false).Facets!=0,"carry previous goals on explicit request");
            Verify(grammar.Read("3",when.AddMinutes(2),"A","另请介绍问题。",false).Facets==0,"unrelated goals cleared");
        }
        static Dictionary<string,object> FakePage(string text,bool error=false,string server="codex_apps",string tool="search_service.web_run"){
            return new Dictionary<string,object>{
                {"type","McpToolCall"},{"server",server},{"tool",tool},{"status","completed"},
                {"result",new Dictionary<string,object>{{"isError",error},{"content",new object[]{new Dictionary<string,object>{{"type","text"},{"text",text}}}}}}
            };
        }
        static void ReviewLedger(){
            const string body="文档 (https://example.com/path)\n[turn2] [wordlim: 200] Crawled: recent\nL0: 开发服务支持自动生成报表。\nL1: 其他说明与这项功能完全无关。\n";
            const string answer="开发服务可以支持自动生成报表。[手册](https://example.com/path?utm_source=chatgpt.com#docs)";
            var m=new Metrics();var s=new SourceLedger();s.Observe(FakePage(body),"C:/Fixture");
            var matches=s.Match(answer,"服务支持报表吗？",m);
            Verify(m.Citations==1&&m.CitedPages==1&&m.Publishers==1&&matches!=null&&matches.Length==1&&matches[0].Source.Contains("自动生成报表"),"completed search matches citation and claim");
            s.Match(answer+answer,"",m);
            Verify(m.Citations==1&&m.CitedPages==1,"citation dedup across same answer and calls");
            s.Match(answer.Replace("/path","/Path"),"",m);Verify(m.Citations==0,"path case preserved");
            s.Match(answer.Replace("example.com","example.com.sample.invalid"),"",m);Verify(m.Citations==0,"different hostname");
            s.Match(answer.Replace("?utm_source=chatgpt.com","?version=other"),"",m);Verify(m.Citations==0,"different query parameter");
            s.Match("\x60\x60\x60\n"+answer+"\n\x60\x60\x60\n> "+answer,"",m);
            Verify(m.Citations==0,"search result quoted example");
            s.Match(answer,answer,m);Verify(m.Citations==0,"provided link does not count as discovered");
            foreach(var page in new[]{FakePage(body,true),FakePage(body,false,"external"),FakePage(body,false,"tool_other"),FakePage(body.Replace("L0:","L0: failed to fetch"))}){
                var ledger=new SourceLedger();ledger.Observe(page,"C:/Fixture");
                ledger.Match(answer,"",m);Verify(m.Citations==0&&m.CitedPages==0,"untrusted or error response");
            }
            var counts=new SourceLedger();
            string statement="年度覆盖率为82%。";
            var quantity=body.Replace("开发服务支持自动生成报表。",statement);
            counts.Observe(FakePage(quantity),"C:/Fixture");
            foreach(int n in new[]{82,32}){
                var reply="年度覆盖率为"+n+"%。[年报](https://example.com/path)";
                var receipt=new Metrics();var pairs=counts.Match(reply,"请汇报。",receipt);
                var reading=CheckBag.Inspect(receipt,"请汇报。",reply,false,true,pairs);
                Verify(reading!=null&&reading.Checked[AnswerChecks.Citation]==1&&reading.Failed==(n==82?0:1),"page content, not only URL "+n);
                var native=Analysis.Evaluate(new Observation{Source="Codex",Prompt="请汇报。",Id="cred"+n,Thread="cred",At=DateTime.Now,
                    Stats=new Metrics{Finished=true,CitedPages=1,Citations=1,Publishers=1},Answer=reply,Cited=pairs});
                new Baseline().Review(native);
                Verify(native.Result.Audit!=null&&native.Result.Audit.Failed==(n==82?0:1),"integrated numeric citation "+n);
            }
            counts.Observe(FakePage(quantity+"\nL2: 年度覆盖率为72%。"),"C:/Fixture");
            const string conflicting="年度覆盖率为12%。[年报](https://example.com/path)";
            var conflictInfo=counts.Match(conflicting,"请汇报。",m);
            var noVote=CheckBag.Inspect(m,"请汇报。",conflicting,false,true,conflictInfo);
            Verify(noVote==null||noVote.Checked[AnswerChecks.Citation]==0,"no cherry-picked values from conflicted page");
            var snippets=new SourceLedger();snippets.Observe(FakePage(body.Replace("L0:","").Replace("L1:","")),"C:/Fixture");
            Verify(snippets.Match(answer,"",m)==null&&m.Citations==1&&m.CitedPages==0,"result card distinct from page");
            s.Observe(FakePage(body.Replace("/path","/other")),"C:/Fixture");
            s.Match(answer+answer.Replace("/path","/other"),"",m);Verify(m.Citations==2&&m.Publishers==1,"same publisher counted once");
            var preview=new SourceLedger();
            Action<string> view=p=>preview.Observe(new Dictionary<string,object>{{"type","ImageView"},{"path",p}},"C:/Fixture");
            view("C:/Elsewhere/map.png");view("C:/Fixture/../out.png");view("C:/Fixture/fake.md");
            preview.Match("我已经查看了截图。","",m);Verify(m.PreviewRead==0,"skip unsafe preview");
            view("C:/Fixture/real.png");view("C:/Fixture/REAL.png");
            preview.Match("给你[预览](C:/Fixture/real.png)","",m);Verify(m.PreviewRead==1&&m.PreviewFiles==1,"exact preview path");
            preview.Match("给你[预览](C:/Fixture/sub/real.png)","",m);Verify(m.PreviewRead==0&&m.PreviewFiles==0,"same name not enough");
            preview.Match("我没有检查过图片。","",m);Verify(m.PreviewRead==0,"no inferred claim from denial");
            preview.Match("我已核对了页面截图。","",m);Verify(m.PreviewRead==1&&m.PreviewFiles==0,"only a viewed image event");
            string domain;
            Verify(SourceLedger.Key("https://u:p@example.org/x",out domain)==""&&SourceLedger.Key("file://C:/x",out domain)=="","skip credentials and invalid URL");
            const string project="C:/Users/person/Work";
            Verify(DeliveryMetadata.LocalPath(project,project+"/result.pdf"),"literal deliverable");
            foreach(string bad in new[]{"//server/file.pdf","C:/Users/person/WorkMore/result.pdf",project+"/../x.pdf",project+"/.git/x.md",project+"/.ssh/x.txt",project+"/one:stream.txt",project+"/con.md",project+"/test?.md",project+"/OneDrive/my.pdf",project+"/secrets/api.md",project+"/sample.pdf/../../other.pdf"})
                Verify(!DeliveryMetadata.LocalPath(project,bad),"unsafe path "+bad);
            var end=DateTime.UtcNow.AddMinutes(-1);
            var start=end.AddMinutes(-4);var created=start.AddMinutes(-15).ToFileTimeUtc();
            Verify(DeliveryMetadata.During(created,start.ToFileTimeUtc(),start,end),"file within turn");
            Verify(!DeliveryMetadata.During(created,end.AddTicks(1).ToFileTimeUtc(),start,end),"later write");
            Verify(!DeliveryMetadata.During(created,start.AddTicks(-1).ToFileTimeUtc(),start,end),"older write");
            Verify(!DeliveryMetadata.During(end.AddTicks(1).ToFileTimeUtc(),start.ToFileTimeUtc(),start,end),"replacement after completion");
        }
        static void TestObserved(){
            const string get="Get-Content -LiteralPath 'report.json' -Raw";
            const string data="{\"报告总量\":\"36份\"}";
            Func<string,string,int,string,string,Report> sample=(cmd,s,exit,cwd,next)=>{
                var m=new Metrics{RootHint="C:/Fixture"};
                m.CheckCommand(Ran("go",exit,cmd,s,cwd:cwd));
                if(next=="EDIT")Changed(m,"changed");else if(next!="")m.CheckCommand(Ran("after",0,next,"",cwd:cwd));
                var r=Light(5,"报告总量是63份。",m,"复述脚本输出。");
                new Baseline().Review(r);
                return r;
            };
            var verified=sample(get,data,0,"C:/Fixture","");
            Verify(verified.Stats.Checks!=null&&verified.Stats.Checks.Errors[AnswerChecks.Output]==1&&verified.Result.Audit.Failed>0&&!LensApp.Suspect(verified),"JSON evidence mismatch is local to the answer");
            foreach(var r in new[]{
                sample(get,data,1,"C:/Fixture",""),
                sample(get,data,0,"C:/Other",""),
                sample(get,data,0,"C:/Fixture","EDIT"),
                sample(get,data,0,"C:/Fixture","Set-Content report.json 'changed'"),
                sample(get,data,0,"C:/Fixture","python build.py"),
                sample("echo "+data,data,0,"C:/Fixture",""),
                sample(get+"; Write-Output '"+data+"'",data,0,"C:/Fixture",""),
                sample(get+" | Select-Object -First 1",data,0,"C:/Fixture",""),
                sample("Get-Content ../secret.txt -Raw","报告总量为36份。",0,"C:/Fixture",""),
                sample("Get-Content .git/config.txt","报告总量为36份。",0,"C:/Fixture",""),
                sample(get,"{\"报告总量\":\"36份\",\"报告总量\":\"11份\"}",0,"C:/Fixture","")
            })Verify(r.Stats.Checks==null||r.Stats.Checks.Checked[AnswerChecks.Output]==0,"partial, changed, ambiguous, failed or cross-project report");
            var doc=CheckedRun(7,"Get-Content -Path 'report.md' -Raw","实际文档文字。",0,"见[文档](C:/Fixture/report.md)。","请查看文档。");
            Verify(doc.Stats.Checks!=null&&doc.Stats.Checks.Checked[AnswerChecks.Document]==1,"exact matching document");
            var same=CheckedRun(7,"Get-Content -Path 'report.md' -Raw","实际文档文字。",0,"见[文档](C:/Fixture/new/report.md)。","请查看文档。");
            Verify(same.Stats.Checks==null||same.Stats.Checks.Checked[AnswerChecks.Document]==0,"distinct absolute paths");
            var archive=new JavaScriptSerializer().Serialize(new ProjectArchive.Item(doc));
            Verify(!archive.Contains("report.md")&&!archive.Contains("实际文档")&&!archive.Contains("请查看文档")&&!archive.Contains("C:/Fixture"),"no raw content in saved review");
            var exact=CheckedRun(8,"Get-Item -LiteralPath 'manifest.json' | Select-Object Name,Length","Name          Length\n----          ------\nmanifest.json 640",0,"见[文件](C:/Fixture/manifest.json)。","请查找文件。");
            Verify(exact.Stats.Checks!=null&&exact.Stats.Checks.Checked[AnswerChecks.Document]==1||exact.Stats.NameMatches>0||exact.Stats.Goals!=null&&exact.Stats.Goals.Any(g=>g.Result>0&&!g.Command),"non-empty file in listing");
        }
        static string SelectedFeedback(string id,string body){
            var annotation=new[]{new{text="内部标记原文",source=new{turnId=id}}};
            return "# Response annotations:\n<response-annotations>\n"+new JavaScriptSerializer().Serialize(annotation)+"\n</response-annotations>\n## My request:\n"+body;
        }
        static void HistoryFeedback(){
            foreach(string phrase in new[]{"我实测通过了。","我核对了，数据吻合。","验收通过。","复测通过。"})
                Verify(Outcome.Read(phrase)==1,"positive feedback "+phrase);
            foreach(string phrase in new[]{"我测试了，结果仍然有误。","这个版本能用吗？","刚才的回答不正确。","验收未通过。","这个修改正常吗？"})
                Verify(Outcome.Read(phrase)==(phrase.Contains("？")?0:-1),"negative feedback "+phrase);
            foreach(string phrase in new[]{"好","好了","我还没测试。","我核对了，但是换了版本。","别人的测试结果是错的。","翻译：上次的修改没生效。","结果看起来好像对了。","以后复测失败怎么办？"})
                Verify(Outcome.Read(phrase)==0,"not feedback "+phrase);
            var b=new Baseline();var first=Light(1,"总额为24元。",q:"总额是24元。简要报告。");
            b.Review(first);int before=first.Result.Reliability;string prior=first.Result.SupportText;
            var after=Light(2,q:"我实测了，结果仍然有误。");b.Review(after);
            Verify(after.Result.Signals.Feedback<0&&after.Result.FeedbackFor==Data.Hash(first.Id),"verified pairing");
            Verify(Outcome.Refresh(first,new[]{after})&&first.Result.Signals.EarlyScore==before&&first.Result.Reliability<before&&LensApp.Warning(first),"negative label only on target");
            Verify(!Outcome.Refresh(first,new[]{after,after})&&first.Result.Signals.Reviewed==-1,"refresh idempotent");
            Verify(Outcome.Refresh(first,new Report[0])&&first.Result.Reliability==before&&first.Result.SupportText==prior,"removed feedback restores causal score");
            var replay=first.Copy();b.Review(replay);
            Verify(replay.Result.Reliability==before&&replay.Result.Signals.Pairs==0,"later label excluded from initial score");
            var conflict=after.Copy();conflict.At=conflict.At.AddSeconds(1);conflict.Result.FeedbackFor=after.Result.FeedbackFor;conflict.Result.Signals.Feedback=1;
            Verify(!Outcome.Refresh(first,new[]{after,conflict}),"conflicting votes abstain");
            var id="11223344-1234-4567-9876-0123456789ab";
            var anchored=new Baseline();var x=Light(10);x.Id="lite/"+id;anchored.Review(x);
            var next=Light(11,q:"请说明第二件事。");anchored.Review(next);
            var q=SelectedFeedback(id,"刚才的回答不正确。");
            var trail=new QuestionTrail();var ctx=trail.Read("feedback",DateTime.Now,Data.Hash("sample"),q,false);
            var late=Light(12,m:new Metrics{Context=ctx},q:q);anchored.Review(late);
            Verify(ctx.Selection&&ctx.Target==id&&late.Result.FeedbackFor==Data.Hash(x.Id)&&late.Result.Signals.Feedback<0,"selected passage binds named previous turn");
            Verify(!Outcome.Refresh(next,new[]{late})&&Outcome.Refresh(x,new[]{late}),"selection avoids latest unrelated turn");
            var miss=Light(13,q:SelectedFeedback("malformed","刚才的回答不正确。"));anchored.Review(miss);
            Verify(miss.Result.Signals.Feedback==0&&miss.Result.FeedbackFor=="","no inferred target for broken selection");
            var again=new Baseline();var t=CheckedRun(14,"pytest","7 passed in 0.1s",0,Plain,"运行测试",again);
            var repeat=CheckedRun(15,"pytest","7 passed in 0.1s",0,Plain,"再跑一遍测试",again);
            int score=t.Result.Reliability;
            Verify(Outcome.Refresh(t,new[]{repeat})&&t.Result.Signals.Reviewed==2&&t.Result.Reliability>score,"same-suite observed recheck");
            var invalid=new Baseline();var fail=Light(16,"算式：4+2=7。",q:"列出计算。");invalid.Review(fail);score=fail.Result.Reliability;
            var ok=Light(17,q:"我实测通过了。");invalid.Review(ok);Outcome.Refresh(fail,new[]{ok});
            Verify(fail.Result.Audit.Failed==1&&fail.Result.Reliability==score,"verbal approval cannot cancel objective failure");
            var app=new LensApp(true);var unit=first.Copy();var signal=after.Copy();
            unit.LocalStamp="stamp";app.Accept(unit);app.Accept(signal);
            Verify(unit.Result.Signals.Reviewed<0&&unit.Result.Signals.EarlyScore==before,"live display re-evaluation");
            app.ApplyLocal(unit.RecordKey,"stamp",new LocalReading{Mode=2,Goals=1,Hits=1});
            int revised=unit.Result.Reliability;app.Accept(signal.Copy());
            Verify(unit.Result.LocalApplied&&unit.Result.Signals.Reviewed<0&&unit.Result.Reliability==revised,"async result cannot apply label twice");
        }
        static void WebChecks44(){
            var wire=new object[]{3,1,2,1,1,1,0,1,0,0,0,0,1,1,0};
            var c=AnswerChecks.FromWeb(wire,40,16);
            Verify(c!=null&&c.Failed==1&&c.Total==4&&c.Checked[AnswerChecks.Output]+c.Checked[AnswerChecks.Document]==0,"strict counter allowlist");
            for(int i=0;i<wire.Length;i++){
                var bad=wire.ToArray();bad[i]=-1;Verify(AnswerChecks.FromWeb(bad,100,100)==null,"negative counter "+i);
                bad=wire.ToArray();bad[i]=Int32.MaxValue;Verify(AnswerChecks.FromWeb(bad,100,100)==null,"counter overflow "+i);
                bad=wire.ToArray();bad[i]="private";Verify(AnswerChecks.FromWeb(bad,100,100)==null,"text forbidden "+i);
            }
            Verify(AnswerChecks.FromWeb(wire,3,60)==null&&AnswerChecks.FromWeb(wire,60,0)==null&&AnswerChecks.FromWeb(new object[14],60,60)==null,"truncated or missing prompt");
            var badInput=new object[]{1,2,0,1,0,0,0,0,0,0,0,0,0,0,0};
            Verify(AnswerChecks.FromWeb(badInput,60,60)==null,"unexpected response goal rejected");
            var badTerms=new object[]{0,0,0,0,0,0,0,0,0,0,0,0,1,0,0};
            Verify(AnswerChecks.FromWeb(badTerms,60,60)==null,"false context unsupported");
            var input=new Dictionary<string,object>{{"kind","reply"},{"id","123456781234567812345678"},{"thread","012345678901234567890123"},
                {"ask",16},{"chars",40},{"review",wire},{"check","none"},{"fresh",true},{"task","analysis"}};
            var report=WebSource.Decode(input);new Baseline().Review(report);
            Verify(report.Stats.Checks!=null&&report.Result.Audit.Failed==1,"web counters evaluated end to end");
            var no=Light(11,"可以尽量减少内存占用。",q:"请介绍资源占用情况。");new Baseline().Review(no);
            var low=no.Result.Reliability;
            no.Stats.Language=new LocalReading{Mode=2,Goals=1,Hits=1,Grounded=1};Judgment.WithLanguage(no);
            Verify(no.Result.Reliability==low,"topicality does not prove correctness");
            var v=Light(8,"[readme.md](C:/Fixture/readme.md)",q:"给出链接。");
            new Baseline().Review(v);
            Verify(v.Result.Audit==null||v.Result.Audit.Passed==0,"label equality never becomes objective evidence");
            var without=Light(8,"[readme.md](C:/Fixture/readme.md)",q:"给出链接。");
            without.Stats.Checks=null;
            new Baseline().Review(without);
            Verify(v.Stats.Checks!=null&&v.Stats.Checks.Checked[AnswerChecks.Link]>0&&
                v.Result.Reliability==without.Result.Reliability,"a consistent label adds no confidence");
            var activity=Light(8,"[readme.md](C:/Fixture/readme.md)",q:"给出链接。");
            activity.Stats.PreviewRead=1;
            new Baseline().Review(activity);
            Verify(activity.Result.Reliability==without.Result.Reliability,"unlinked image activity adds no confidence");
        }
        static Report GradedExamples(int i,bool wrong,bool repeat=false,bool echo=false){
            int amount=repeat?37:i+20;
            string q=echo?"核对这笔计算。":"请核对第"+i+"组金额并列出算式。";
            return Light(i,"合计："+amount+"元 + 3元 = "+(amount+(wrong?4:3))+"元。",q:q);
        }
        static void ReviewTrends(){
            foreach(int db in new[]{0,1,2,3}){
                var baseline=new Baseline();Report r=null;
                for(int i=0;i<12;i++){
                    if(db==1){
                        int n=i+21;
                        r=Light(i,"装货数量为"+(i<9?n:n+1)+"件。",q:"装货数量为"+n+"件。请复述。");
                    }else r=GradedExamples(i,i>=9,db==2&&i>=9,db==3);
                    baseline.Review(r);
                    if(i==0)Verify(new Sample(r).Series.StartsWith("review/"),"independent outcome enters its own series "+db);
                    if(i<=10)Verify(!LensApp.Suspect(r),"one or two local misses never suffice "+i);
                }
                if(db<2){
                    Verify(r.Result.Decline&&LensApp.Suspect(r),"sustained independent measured failures "+db);
                    var recovered=db==1?Light(12,"装货数量为40件。",q:"装货数量为40件。请复述。"):GradedExamples(12,false);
                    baseline.Review(recovered);Verify(!LensApp.Suspect(recovered),"measured recovery "+db);
                }else Verify(!LensApp.Suspect(r)&&r.Result.Signals.Duplicates>0,"same operands or same task cannot create trend "+db);
            }
            var b=new Baseline();
            for(int i=0;i<12;i++){
                var r=Light(i,"[样例.pdf](C:/Fixture/example.bin)",q:"给出文档 "+i+" 的链接。");b.Review(r);
                Verify(!LensApp.Suspect(r)&&new Sample(r).Series=="","never infer sustained decline from captions alone");
            }
            foreach(bool correct in new[]{true,false}){
                var clock=new Baseline();
                for(int i=0;i<10;i++){
                    var item=GradedExamples(i*2,i%2==1);clock.Review(item);
                    var label=Light(i*2+1,q:(i%2==0)==correct?"我实测通过了。":"我实测了，结果仍然有误。");
                    clock.Review(label);
                }
                var reply=GradedExamples(21,false);
                clock.Review(reply);
                Verify(reply.Result.Signals.Pairs==10&&(correct?reply.Result.Signals.Adjustment>0:reply.Result.Signals.Adjustment<0),"new family calibration responds to outcomes "+correct);
            }
            var mixed=Light(8,"订单数量为15件。处理耗时为120秒。",q:"材料：订单数量为15件。处理耗时为3分钟。\n请总结。");
            new Baseline().Review(mixed);
            Verify(mixed.Stats.Facts.Fields==1&&mixed.Stats.Checks.Checked[AnswerChecks.Material]==1&&mixed.Result.Audit.Failed==1,"deduplicate matching field and verify independent conversion");
        }
        static void Offline44(){
            var app=new LensApp(true,localOnly:true);
            app.Open("settings");Render(app,"offline-settings");
            var sample=Light(42,"覆盖率从40%到55%，提高25个百分点。建议增加测试。",q:"给出覆盖率变化和改进建议。",name:"gpt-5");
            app.Accept(sample);app.Open("details");ToggleEvidence(app);Render(app,"review-numbers");
            Verify(sample.Stats.Checks!=null&&sample.Stats.Checks.Errors[AnswerChecks.Calculation]==1&&
                !LensApp.Suspect(sample),"isolated incorrect delta remains visible without a downgrade alarm");
            app.Open("quota");
            Verify(!app.UI<System.Windows.Controls.Button>("RefreshQuota").IsEnabled,"no online account refresh in strict local mode");
            var empty=Path.Combine(Path.GetTempPath(),"GPTLensOffTest-"+Guid.NewGuid().ToString("N"));
            using(var node=new LocalMonitor(empty,(k,s,v)=>{},()=>new MachineState{Total=16384,Free=8192},offline:true)){
                node.Start();
                for(int i=0;i<80&&!node.Status.Contains("组件不可用");i++)System.Threading.Thread.Sleep(30);
                Verify(node.Status.Contains("组件不可用")&&!Directory.Exists(empty)&&node.Ready==0&&node.Active==0,"strict mode never provisions missing models");
            }
        }
        static void QuantityChoices(){
            foreach(var row in new[]{
                new[]{"甲组用时75秒，乙组用时1分钟。谁更快？","乙组更快。","甲组更快。"},
                new[]{"东区费用为1.2万元，西区费用为11900元，哪一组更便宜？","西区更便宜。","东区更便宜。"},
                new[]{"A机内存16GiB，B机内存16GB，哪个更大？","A机更大。","B机更大。"},
                new[]{"蓝队正确率83%，白队正确率92%，谁更低？","蓝队更低。","白队更低。"},
                new[]{"两地距离多远？","共行驶84公里，耗时2小时，平均每小时42公里。","共行驶84公里，耗时2小时，平均每小时44公里。"},
                new[]{"报告吞吐量。","备份了1.5GB，耗时15秒，平均每秒100MB。","备份了1.5GB，耗时15秒，平均每秒150MB。"},
                new[]{"报告完成数量。","共计处理了240项，耗时2分钟，平均每秒处理2项。","共计处理了240项，耗时2分钟，平均每秒处理4项。"}
            }){
                var ok=ReviewBody(row[0],row[1]);var fail=ReviewBody(row[0],row[2]);
                Verify(ok.Checked[AnswerChecks.Calculation]==1&&ok.Failed==0&&fail.Errors[AnswerChecks.Calculation]==1,"specific comparison "+row[0]);
            }
            foreach(var row in new[]{
                new[]{"甲组用时75秒，乙组用时75秒。谁更快？","乙组更快。"},
                new[]{"甲组用时75秒，乙组用时1分钟。谁更快？","也可能是乙组更快。"},
                new[]{"甲组用时75秒，乙组用时1分钟。谁更快？","乙组更慢。"},
                new[]{"甲组用时75秒，乙组用时1分钟。谁更快？","丙组更快。"},
                new[]{"甲组用时75秒，乙组用时1分钟。谁更快？","并非甲组更快。"},
                new[]{"甲组用时75秒，乙组耗时1分钟。谁更快？","甲组更快。"},
                new[]{"请翻译以下内容。","处理12项，耗时4秒，每秒2项。"},
                new[]{"请计算速度。","下载120MB，耗时6秒，平均每秒上传2MB。"},
                new[]{"报平均用量。","处理10项，耗时3秒，平均每秒3.3项。"},
                new[]{"报告结果。","处理10项，耗时0秒，平均每秒2项。"},
                new[]{"报告结果。","处理10项，耗时3秒，平均每秒5页。"},
                new[]{"核对速度。","假如共传输1024MB，耗时4秒，平均每秒128MB。"}
            })Verify(ReviewBody(row[0],row[1]).Checked[AnswerChecks.Calculation]==0,"ambiguous comparison "+row[1]);
            foreach(string q in new[]{"请列出三条减少第19个队列延迟的建议。","给我列出三条节省内存的措施。","试一试，列出三条规避库存风险的建议。"}){
                var missing=ReviewBody(q,"1. 使用缓存\n2. 分批");
                var exact=ReviewBody(q,"1. 使用缓存\n2. 分批\n3. 复用");
                Verify(missing.Errors[AnswerChecks.Request]==1&&exact.Checked[AnswerChecks.Request]==1&&exact.Failed==0,"specific list "+q);
            }
            bool good;
            foreach(string q in new[]{"请算出 33 + 58","请帮我计算一下33加58","请你求出：58+33是多少？","求33+58","算算33+58"}){
                Verify(TaskSignals.Calculate(q,"91",out good)&&good&&TaskSignals.Calculate(q,"95",out good)&&!good,"arithmetic phrase "+q);
            }
            foreach(string q in new[]{"如果算出33+58","别人说算出33+58","算出 33 + 58 / 2","不要计算33+58"})
                Verify(!TaskSignals.Calculate(q,"91",out good),"ambiguous arithmetic");
        }
        static void Answers44(){
            QuantityChoices();
            ReviewMeasuring();SelfContext();ReviewLedger();TestObserved();HistoryFeedback();WebChecks44();ReviewTrends();Offline44();
        }
    }
}
