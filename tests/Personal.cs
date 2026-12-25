using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
namespace Lens {
    partial class Tests {
        static Report SampleTurn(int i,string mode="high",int reason=150,int output=1200,int size=500,string name="gpt-5",string source="Codex"){
            return Analysis.Evaluate(new Observation{
                At=DateTime.Now.Date.AddDays(-3).AddMinutes(i),Source=source,Thread="s",Id="turn"+i,Selection=name,
                Prompt="帮我用代码写一个小工具",Answer=new string('a',size),
                Stats=new Metrics{Reason=reason,Output=output,Visible=size,Mode=mode,Calls=6,Finished=true,Generation=9500,First=1250}});
        }
        static void Personal(bool offline){
            var cli=SampleTurn(0);
            cli.Stats.CheckCommand(new Dictionary<string,object>{{"command",new object[]{"pwsh","-Command","Set-Location src; npm run build"}},{"exit_code",0}});
            Verify(cli.Stats.CheckExit==0&&cli.Stats.CheckType=="构建","recognize build");
            cli.Stats.CheckCommand(new Dictionary<string,object>{{"command","echo npm run build"},{"exit_code",1}});
            Verify(cli.Stats.CheckExit==0,"ignore quoted command");
            cli.Stats.CheckCommand(new Dictionary<string,object>{{"command","python -m pytest -q"},{"exit_code",1}});
            new Baseline().Review(cli);
            Verify(cli.Result.Tone=="warn"&&cli.Stats.CheckType=="测试","failed test is a review signal");
            Verify(Check("给我一段代码","\u0060\u0060\u0060csharp\nclass Demo").Status=="需复核","unclosed fence");
            Verify(Check("2026年12月25日是星期几？","星期五").Pass==1,"calendar OK");
            Verify(Check("2026-12-25是周几","周四").Fail==1,"calendar error");
            Verify(Check("2026-02-30是周几","周四").Fail==0,"invalid date excluded");
            Verify(Check("只输出2行：列出颜色","红\n蓝").Pass==1,"lines");
            Verify(Check("只输出3行","a\nb").Fail==1,"line error");
            Verify(Check("只输出JSON对象","[]").Fail==1,"object required");
            Verify(Check("回答不超过3字：请说你好","你好你好").Fail==1,"length cap");
            Verify(Check("请用中文回答：猫是什么","This answer is only in English.").Fail==1,"wrong language");
            Verify(Check("计算结果","7 × 12 = 83").Status=="需复核","equation");
            Verify(Check("找错题","7 × 12 = 83").Status!="需复核","incorrect example");
            Verify(Check("[Lens-B-321-12-10] 独立完成以下四项 这四个键","{\"a\":53,\"b\":\"3120\",\"c\":[321,12,10],\"d\":309}").TestScore==5,"test B");
            Verify(Check(Analysis.Challenge(),"not JSON").FormatOnly,"format not semantic");
            var weak=new Baseline();
            for(int i=0;i<12;i++){
                var bad=SampleTurn(i);bad.Stats.Kind="test";bad.TestScore=2;bad.Fail=3;bad.Pass=2;
                weak.Review(bad);
                Verify(bad.Result.Verdict==(i==0?"校验异常":"持续未达标"),"chronically weak tests must stay visible");
            }
            var follow=SampleTurn(13);weak.Review(follow);
            Verify(follow.Result.Verdict=="暂无法判断","unrelated work does not inherit benchmark failures");
            var recovery=SampleTurn(14);recovery.Stats.Kind="test";recovery.TestScore=5;recovery.Pass=5;
            weak.Review(recovery);Verify(recovery.Result.Verdict=="自测通过","new verified good answer");
            var errors=new Baseline();
            for(int i=0;i<5;i++){
                var bad=SampleTurn(i);bad.Fail=1;bad.Stats.Kind="check";errors.Review(bad);
                if(i>=2)Verify(bad.Result.Verdict=="持续未达标","persistent simple failures");
            }
            var b=new Baseline();
            for(int i=0;i<12;i++)b.Review(SampleTurn(i));
            Verify(b.Total==12,"12 historic turns");
            var normal=SampleTurn(13);b.Review(normal);Verify(normal.Result.Count==12&&normal.Result.Tone=="neutral","similar history cannot prove normality");
            normal.Stats.First=1;normal.Stats.Generation=50;b.Review(normal);Verify(normal.Result.Tone=="neutral"&&b.Total==13,"speed cannot trigger / dedupe");
            var alone=SampleTurn(14,reason:0);b.Review(alone);Verify(alone.Result.Tone=="neutral","zero reasoning alone");
            var worse=SampleTurn(15,reason:12,output:140,size:51);b.Review(worse);
            Verify(worse.Result.Verdict=="需要复核","joint low signals");
            worse.Fail=1;b.Review(worse);Verify(worse.Result.Verdict=="校验异常","one failure plus low usage cannot establish repeated decline");
            var other=SampleTurn(16,"low");b.Review(other);Verify(other.Result.Count==0,"mode separated");
            var unknown=SampleTurn(17,name:"gpt-4");b.Review(unknown);Verify(unknown.Result.Count==0,"model separated");
            var incomplete=SampleTurn(18);incomplete.Partial=true;int before=b.Total;b.Review(incomplete);Verify(b.Total==before,"exclude interrupted");
            var active=SampleTurn(19);active.Live=true;b.Review(active);Verify(b.Total==before,"exclude live");
            var negative=SampleTurn(20,reason:-1,output:-1);b.Review(negative);Verify(negative.Result.Verdict=="暂无法判断","missing not treated as zero");
            var dated=SampleTurn(21);dated.At=DateTime.Now.AddDays(-100);b.Review(dated);Verify(dated.Result.Count==0,"exclude future");
            Verify(Baseline.Median(new double[]{3,2,-1,4000,5})==4,"median missing and outlier");
            var evaluation=new Baseline();
            for(int i=0;i<6;i++){
                var t=SampleTurn(30+i);t.Stats.Kind="test";t.TestScore=i==5?2:5;t.Pass=t.TestScore;t.Fail=5-t.Pass;evaluation.Review(t);
                if(i==5)Verify(t.Result.Verdict=="校验异常","one poor benchmark is not a sustained decline");
            }
            if(!offline){
            var store=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"chat-test.dat");
            var chat=new Baseline(store);
            chat.ClearChat();
            chat.Review(SampleTurn(40,source:"网页"));
            chat.Review(SampleTurn(41,source:"桌面"));
            Verify(chat.Storage==""&&File.Exists(store),"encrypted store");
            Verify(!Encoding.UTF8.GetString(File.ReadAllBytes(store)).Contains("turn40"),"no raw identifiers");
            var saved=new Baseline(store);
            Verify(saved.Total==2,"persistent reload");
            var next=SampleTurn(42,source:"桌面");saved.Review(next);Verify(next.Result.Count==1,"separate sources");
            saved.ClearChat();Verify(new Baseline(store).Total==0,"clear history");
            var eventPath=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"event-test.dat");
            var receipts=new ReceiptStore(eventPath);
            receipts.Clear();
            var key=Data.Hash("test-message");
            receipts.Put(key,"gpt-5","gpt-5","gpt-5-mini",true,DateTime.Now);
            receipts.Flush();
            Verify(receipts.Status==""&&!Encoding.UTF8.GetString(File.ReadAllBytes(eventPath)).Contains("gpt-5"),"protected event store");
            var recovered=new ReceiptStore(eventPath);
            Verify(recovered.Count==1&&recovered.Read(key).Fallback,"restore protected event store");
            recovered.Clear();
            Verify(new ReceiptStore(eventPath).Count==0,"clear protected event store");
            }
            var result=new List<Report>();
            var tr=new TurnReader("id",o=>result.Add(Analysis.Evaluate(o)));
            tr.Read(Event("event_msg",new{type="task_started",turn_id="a"}));
            tr.Read(Event("turn_context",new{model="gpt-5",effort="high",turn_id="a"}));
            foreach(int n in new[]{1,1,2}){
                tr.Read(Event("event_msg",new{type="token_count",info=new{last_token_usage=new{input_tokens=300,output_tokens=110,reasoning_output_tokens=30,cached_input_tokens=10},
                        total_token_usage=new{total_tokens=n*410}}}));
            }
            tr.Read(Event("event_msg",new{type="item_completed",turn_id="a",item=new{type="AgentMessage",phase="final_answer",content=new[]{new{text="Hello"}}},started_at_ms=1798123456789L,completed_at_ms=1798123458789L,content_token_count=81}));
            tr.Read(Event("event_msg",new{type="task_complete",turn_id="a",last_agent_message="Hello",duration_ms=21000,time_to_first_token_ms=2700}));
            var m=result.Last().Stats;
            Verify(m.Reason==60&&m.Output==220&&m.Input==600&&m.Calls==2&&m.Cached==20,"usage dedup");
            Verify(m.Speed==40.5&&m.First==2700&&m.Duration==21000,"generation excludes tool waits");
            tr.Read(Event("event_msg",new{type="task_started",turn_id="b"}));
            tr.Read(Event("event_msg",new{type="task_complete",turn_id="b",last_agent_message="yes"}));
            Verify(result.Last().Stats.Reason<0&&result.Last().Stats.Speed<0,"no leaked usage");
        }
    }
}
