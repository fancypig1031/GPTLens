using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;

namespace Lens {
    partial class Tests {
        static long Epoch(DateTime time){
            return (long)(time.ToUniversalTime()-new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc)).TotalSeconds;
        }
        static Dictionary<string,object> Json(object sample){
            return Data.Parse(new JavaScriptSerializer().Serialize(sample));
        }
        static Dictionary<string,object> Meter(DateTime reset,double used,string plan="prolite",int minutes=10080){
            return Json(new {limit_id="codex",plan_type=plan,primary=new {used_percent=used,window_minutes=minutes,resets_at=Epoch(reset)}});
        }
        static Dictionary<string,object> Usage(int input=1000,int cache=0,int output=0){
            return Json(new {input_tokens=input,cached_input_tokens=cache,output_tokens=output,reasoning_output_tokens=output});
        }
        static QuotaMonitor Series(int[] sizes,Action<int,Dictionary<string,object>> adjust=null,bool reverse=false,int switchAt=-1,bool service=false){
            var monitor=new QuotaMonitor();
            int count=sizes.Length*10+6;
            var first=DateTime.Now.AddSeconds(-count*4);
            var reset=first.AddDays(6);
            var sequence=Enumerable.Range(0,count);
            if(reverse)sequence=sequence.Reverse();
            foreach(var i in sequence){
                int pct=i/5;
                var q=Meter(reset.AddSeconds(i%2==0?0:14),pct);
                if(adjust!=null)adjust(i,q);
                int value=i<=5?1000:sizes[(i-6)/10];
                bool different=switchAt>=0&&i>=switchAt;
                string model=different&&!service?"gpt-6.2-astra":"gpt-6.3-astra";
                var at=first.AddSeconds(4*i);
                string session="s"+(i%3);
                long total=1000L*i+value;
                monitor.Observe(session,at,q,model,different&&service?"fast":"",Usage(value),total,total-value);
                monitor.Observe(session,at,q,model,different&&service?"fast":"",Usage(value),total,total-value);
                monitor.Observe(session,at.AddMilliseconds(25),q,model,"",Usage(value),total,total);
            }
            monitor.Publish(DateTime.Now);
            return monitor;
        }
        static QuotaTrend Trend(QuotaMonitor monitor){return monitor.Latest.Windows[0].Trend;}
        // Exercise the dated sample UI even after the original reports expire.
        // The live replay and application still use the actual publication dates.
        static void DatedSampleViews(LensApp app){
            var seeds=PeerSeeds.Read().ToArray();
            foreach(var sample in seeds)sample.Day=DateTime.UtcNow.Date;
            app.peerCache.Saved=seeds;
        }

        static void QuotaTests(){
            var now=DateTime.Now;
            var reset=now.AddDays(5);
            var valid=Meter(reset,27.5);
            var first=QuotaState.Parse(valid,now);
            Verify(first.Plan=="prolite"&&first.Windows.Single().Left==72.5&&Math.Abs((first.Windows[0].Reset-reset).TotalSeconds)<1,"parse percentage decimals and epoch seconds");
            Verify(QuotaState.Parse(null,now)==null&&QuotaState.Parse(Json(new {credits=new {balance=250}}),now)==null,"no credits as quota");
            var wrong=Meter(reset,99);wrong["limit_id"]="premium";
            Verify(QuotaState.Parse(wrong,now)==null,"premium is separate");
            foreach(object bad in new object[]{-1,101,null,Double.NaN,Double.PositiveInfinity,true,"0"}){
                var row=Meter(reset,9);row.Obj("primary")["used_percent"]=bad;
                Verify(QuotaState.Parse(row,now)==null,"invalid percent cannot become full allowance");
            }
            Verify(QuotaState.Parse(Meter(reset,27,"plus",300),now)==null&&QuotaState.Parse(Meter(reset,27,"plus",0),now)==null,"invalid duration or out of range reset");
            Verify(QuotaState.Parse(Meter(now.AddSeconds(-1),5),now).Tightest(now)==null,"past reset is stale");
            Verify(QuotaState.Parse(Meter(reset,0),now).Tightest(now).Left==100&&QuotaState.Parse(Meter(reset,100),now).Tightest(now).Left==0,"empty and full are real readings");
            var dual=Meter(now.AddHours(2),93,"plus",300);
            dual["secondary"]=Meter(reset,45,"plus").Obj("primary");
            var pair=QuotaState.Parse(dual,now);
            Verify(pair.Windows.Length==2&&pair.Tightest(now).Left==7&&pair.Tightest(now.AddHours(3)).Left==55,"two independent clocks, no addition");
            Verify(QuotaTrend.Work("gpt-6.3-astra",Usage(200,100,10))==155&&QuotaTrend.Work("gpt-6-astra",Usage(200,100,10))==160,"handle cached inputs, output includes reasoning");
            Verify(QuotaTrend.Work("gpt-6.3-astra",Usage(1,10))<0&&QuotaTrend.Work("unknown",Usage())<0&&QuotaTrend.Work("gpt-6.3-astra",null)<0,"invalid or unknown mix cannot be priced");
            var noRows=new QuotaMonitor();
            noRows.Observe("a",now.AddDays(-91),valid,"gpt-6.3-astra","",Usage(),1,0);
            noRows.Observe("a",now.AddMinutes(10),valid,"gpt-6.3-astra","",Usage(),1,0);
            noRows.Publish(now);
            Verify(noRows.Count==0&&noRows.Latest==null,"history cutoff and future guard");
            var steady=new[]{1000,1000,1000,1000,1000,1000,1000};
            var drop=new[]{1000,1000,1000,1000,500,500,500};
            var stable=Series(steady);
            var t=Trend(stable);
            Verify(stable.Count==152&&t.PriorCount==11&&t.CurrentCount==3&&t.Current==5000&&t.Prior==5000&&t.Change==0&&t.Status=="未见缩水迹象","parallel sessions and repeats counted once");
            var warning=Series(drop,null,true);
            var w=Trend(warning);
            Verify(w.Ready&&w.LowYield&&!w.Warning&&w.Change==-50&&w.Current==2500&&w.Prior==5000,"sustained 50% efficiency loss, reverse scans, reset jitter");
            Verify(!Trend(Series(new[]{1000,1000,1000,1000,100,1000,1000})).Warning,"one spike cannot infer shrinkage");
            Verify(!Trend(Series(new[]{1000,1000,1000,1000,600,1000,600})).Warning,"two drops are not sustained");
            Verify(!Trend(Series(new[]{1000,1000,1000,1000,800,800,800})).Warning,"mild change suppressed");
            Verify(!Trend(Series(new[]{1000,2000,500,2300,100,100,100})).Warning,"noisy reference abstains");
            Verify(!Trend(Series(drop,(i,q)=>{if(i>=42)q["plan_type"]="plus";})).Ready,"plan switches do not contaminate references");
            Verify(!Trend(Series(drop,null,false,46)).Ready&&!Trend(Series(drop,null,false,46,true)).Ready,"model and tier changes cannot signal a cut");
            Verify(!Trend(Series(drop,(i,q)=>{if(i>=68)q.Obj("primary")["used_percent"]=2;})).Ready,"mid-cycle reset discards stale alarm");
            Verify(!Trend(Series(drop,(i,q)=>{if(i>=68)q.Obj("primary")["used_percent"]=78;})).Warning,"multi-point gap invalidates recent trend");
            Verify(!Trend(Series(drop,(i,q)=>{if(i>=68)q.Obj("primary")["resets_at"]=Epoch(now.AddDays(3));})).Ready,"new period needs new evidence");
            Verify(!Trend(Series(drop,(i,q)=>{if(i>=40)q.Obj("primary")["resets_at"]=Epoch(now.AddDays(3));})).Ready,"unexplained early boundary cannot reuse another account's reference");
            Verify(!Trend(Series(drop,(i,q)=>{if(i>=40)q["secondary"]=Meter(now.AddMinutes(30),40,"prolite",300).Obj("primary");})).Ready,"adding a limit window breaks the old reference");
            var gap=Series(drop);
            var last=gap.Latest;
            gap.Observe("test",now,Meter(last.Windows[0].Reset,15),"gpt-6.3-astra","",Usage(1000),8500,20);
            gap.Publish(now);
            Verify(!Trend(gap).Ready&&gap.Latest.Windows[0].Left==85,"incomplete accounting updates balance without an efficiency claim");
            var jitter=Series(steady,(i,q)=>{if(i==56)q.Obj("primary")["used_percent"]=10;});
            Verify(Trend(jitter).Ready&&Trend(jitter).Change==0,"1-point echo during concurrent requests");
            QuotaAccountTests(now,reset,stable);
            QuotaViewTests(now,dual,warning);
            QuotaTokenTests(now,reset,stable);
        }
        static void QuotaTokenTests(DateTime now,DateTime reset,QuotaMonitor stable){
            var s=Trend(stable).Estimate;
            Verify(s.Ready&&s.UsedPoints==14&&s.RawTotal==500000&&s.EquivalentTotal==500000,"project from whole blocks, no partial start");
            Verify(s.Remaining(71,false)==355000&&s.Remaining(0,true)==0&&s.CacheRate==0,"true zero and remaining volume");
            Verify(!Trend(Series(new[]{1000})).Estimate.Ready,"not enough whole intervals for projections");
            Verify(Trend(Series(new[]{1000,1000,1000})).Estimate.Ready,"three intervals unlock estimates, no early alarm");
            var seed=PeerSeeds.Read().ToArray();
            Verify(Math.Abs(seed.Single(x=>x.Seed=="Reddit").Value-990039.96)<.01&&Math.Abs(seed.Single(x=>x.Seed=="社区").Value-1417127.1371)<.01,
                "two distinct Pro 100 users with unequal sample fractions");
            var dated=new DateTime(2026,12,25,0,0,0,DateTimeKind.Utc);
            var sample=PeerReport.Build(seed,"prolite",10080,dated);
            Verify(sample.Rows.Length==6&&sample.Position(800000).Contains("低")&&
                sample.Position(1500000).Contains("高")&&!Trend(stable).Warning,"public examples cannot trigger an alarm");
            Verify(s.Comparable("prolite",10080)&&s.Comparable("pro",10080)&&!s.Comparable("prolite",300)&&!s.Comparable("free",10080),"reference only for supported tiers and periods");
            Verify(s.Comparable("plus",10080)&&s.Comparable("plus",300)&&!s.Comparable("pro",300),"Plus 5h and weekly references are separate from Pro 200");
            Verify(Math.Abs(PeerReport.Build(seed,"plus",10080,dated).Lower-123532.6087)<.01&&
                Math.Abs(PeerReport.Build(seed,"plus",300,dated).Lower-24063.09375)<.01,"convert measured standard-equivalent Plus sample per window");
            Verify(PeerReport.Build(seed,"pro",10080,dated).Mid==2780000&&PeerReport.Build(seed,"pro",10080,dated).Upper==3300000&&
                PeerReport.Build(seed,"promax",10080,dated).Lower==6000000,"independent updated multi-account ranges");
            var steady=Enumerable.Repeat(1000,7).ToArray();
            Verify(!Trend(Series(steady,null,false,0,true)).Estimate.Comparable("prolite",10080),"no fast-tier peer comparison");
            Verify(!Trend(Series(steady,null,false,0)).Estimate.Comparable("prolite",10080),"no unrelated model comparison");
            Verify(!Trend(Series(steady,null,false,66)).Estimate.Ready,"new model cannot display old token pool");
            Verify(!Trend(Series(steady,(i,q)=>{if(i>=66)q["plan_type"]="plus";})).Estimate.Ready,"new plan starts empty");
            Verify(!Trend(Series(steady,(i,q)=>{if(i>=66)q.Obj("primary")["used_percent"]=1;})).Estimate.Ready,"early refill removes old volume estimate");
            var log=stable.Latest;
            var read=QuotaState.Parse(Meter(log.Windows[0].Reset,50),now.AddHours(4));read.Direct=true;
            var active=QuotaMonitor.Merge(log,read).Windows[0].Trend;
            Verify(!active.Ready&&active.Estimate.Ready&&active.Estimate.Remaining(50,true)==250000,"refresh can scale same-week estimate, no stale alert");
            read.Windows[0].Reset=reset.AddDays(1.5);
            Verify(!QuotaMonitor.Merge(log,read).Windows[0].Trend.Estimate.Ready,"new boundary invalidates projection");
            var item=Json(new {session_id="S",thread_id="S",turn_id="T",response_id="one",model="gpt-6.3-astra",
                usage=new {input_tokens=2000,cached_input_tokens=1600,output_tokens=100,total_tokens=2100}});
            var parsed=QuotaReceipt.Parse(item,"S","T",now);
            Verify(parsed.Model=="gpt-6.3-astra"&&parsed.Key!="one"&&parsed.Input==2000&&parsed.Cache==1600,"use minimal numeric receipt and digest");
            Verify(QuotaReceipt.Parse(item,"S","other",now)==null&&QuotaReceipt.Parse(item,"X","T",now)==null,"receipt checks session and turn");
            Verify(parsed.Matches(now,0,0,0,105,105)&&!parsed.Matches(now.AddSeconds(11),0,0,0,105,105)&&
                !parsed.Matches(now,0,0,0,105,101),"zero counter recovery only adjacent to a real, unchanged counter");
            Verify(!parsed.Matches(now,2000,1600,100,4201,2100)&&!parsed.Matches(now.AddMinutes(4),2000,1600,100,4200,2100),
                "mismatched or late request cannot replace a token counter");
            item.Obj("usage")["total_tokens"]=100;
            Verify(QuotaReceipt.Parse(item,"S","T",now)==null,"bad detailed totals abstain");
            QuotaReceiptReplay(now,reset);
            TierViews(now);
        }
        static void QuotaReceiptReplay(DateTime now,DateTime reset){
            var monitor=new QuotaMonitor();
            var tail=new Tail{Reader=new TurnReader("S",r=>{},null,monitor)};
            var stream=new StringBuilder();
            var clock=now.ToUniversalTime().AddMinutes(-2);
            Action<string,object> write=(k,p)=>{
                stream.Append(new JavaScriptSerializer().Serialize(new {timestamp=clock.ToString("o"),type=k,payload=p})).Append('\n');
                clock=clock.AddMilliseconds(250);
            };
            write("turn_context",new {turn_id="T",model="gpt-6.2-astra"});
            int total=0;
            for(int i=0;i<36;i++){
                var usage=new {input_tokens=2000,cached_input_tokens=1600,output_tokens=100,reasoning_output_tokens=30,total_tokens=2100};
                bool zero=i==9||i==15;
                var receipt=new {session_id="S",thread_id="S",turn_id="T",response_id="R"+i,model="gpt-6.3-astra",usage=usage};
                write("token_usage_record",receipt);
                if(!zero)total+=2100;
                write("event_msg",new {type="token_count",info=new {total_token_usage=new {total_tokens=total},last_token_usage=zero?(object)Usage(0,0,0):usage},
                    rate_limits=Meter(reset,i/5)});
                if(i==13){
                    write("token_usage_record",receipt);
                    write("event_msg",new {type="token_count",info=new {total_token_usage=new {total_tokens=total},last_token_usage=Usage(0,0,0)},rate_limits=Meter(reset,i/5)});
                }
            }
            using(var input=new MemoryStream(Encoding.UTF8.GetBytes(stream.ToString()))){
                tail.Read(input,173);
                tail.Read(input,input.Length);
            }
            monitor.Publish(now);
            var estimate=Trend(monitor).Estimate;
            Verify(estimate.Ready&&estimate.Model=="gpt-6.3-astra"&&estimate.UsedPoints==6,"itemized request model overrides selection in token analysis");
            Verify(estimate.Raw==63000&&estimate.Weighted==29400&&estimate.CacheRate==80,"zero counter recovery, no double counts even on replay");
            Verify(estimate.RawTotal==1050000&&estimate.EquivalentTotal==490000&&estimate.Remaining(93,true)==455700,
                "weighted and raw weekly totals from 6 points");
            var preview=new LensApp(true,monitor);
            DatedSampleViews(preview);
            preview.Open("quota");
            Verify(DetailsText(preview).Contains("每 1% 用量")&&DetailsText(preview).Contains("原始")&&DetailsText(preview).Contains("同档"),
                "estimates and example visible before trend is ready");
            preview.UpdateQuota(now.AddMinutes(20),false);
            Verify(!DetailsText(preview).Contains("每 1% 用量")&&!DetailsText(preview).Contains("同档周折算"),"hide projections when stale");
            preview.UpdateQuota(reset.AddMinutes(1),false);
            Verify(!DetailsText(preview).Contains("每 1% 用量"),"do not imply a new period has the old token allowance");
        }
        static void QuotaAccountTests(DateTime now,DateTime reset,QuotaMonitor stable){
            var rpc=new {limitId="codex",planType="prolite",primary=new {usedPercent=29,windowDurationMins=10080,resetsAt=Epoch(reset)}};
            var result=Json(new {rateLimitsByLimitId=new {codex=rpc},rateLimits=new {limitId="codex",primary=new {usedPercent=99}},
                rateLimitResetCredits=new {availableCount=1,credits=new[]{new {status="available",expiresAt=Epoch(now.AddHours(8))}}}});
            var reading=QuotaState.FromAccount(result,now);
            Verify(reading.Direct&&reading.Windows[0].Left==71&&reading.Resets==1&&reading.ResetCreditExpiry>now,"official bucket and separate reset credits");
            Verify(QuotaState.FromAccount(Json(new {rateLimits=rpc}),now).Windows.Single().Left==71,"older single bucket API");
            Verify(QuotaState.FromAccount(Json(new {rateLimitsByLimitId=new {premium=rpc},rateLimits=rpc}),now)==null,"avoid unrelated special bucket");
            var serialized=new JavaScriptSerializer().Serialize(new {id=2,result=result});
            var commands=new StringWriter();
            using(var reader=new StreamReader(new MemoryStream(Encoding.UTF8.GetBytes(
                "{\"id\":1,\"result\":{}}\n{\"method\":\"notification\",\"params\":{}}\n"+serialized+"\n")))){
                Verify(QuotaReader.Query(commands,reader).Windows.Single().Used==29,"account read with notification");
            }
            Verify(String.Join(",",commands.ToString().Split(new[]{'\n'},StringSplitOptions.RemoveEmptyEntries).Select(x=>Data.Parse(x).Str("method")))==
                "initialize,initialized,account/rateLimits/read","read-only protocol has no turn, login or credit operations");
            var declined=new StringWriter();
            using(var reader=new StreamReader(new MemoryStream(Encoding.UTF8.GetBytes("{\"id\":1,\"error\":{\"code\":-1}}\n"))))
                Verify(QuotaReader.Query(declined,reader)==null&&!declined.ToString().Contains("account/"),"stop cleanly on protocol error");
            var log=stable.Latest;
            Verify(!QuotaMonitor.Merge(log,reading).Windows[0].Trend.Ready,"unmatched direct reading receives no trend");
            reading.At=DateTime.Now;reading.Windows[0].Reset=log.Windows[0].Reset;reading.Windows[0].Used=log.Windows[0].Used;
            Verify(QuotaMonitor.Merge(log,reading).Windows[0].Trend.Ready&&!reading.Windows[0].Trend.Ready,"reuse only matching independent comparison without mutation");
            reading.Plan="plus";
            Verify(!QuotaMonitor.Merge(log,reading).Windows[0].Trend.Ready,"account plan differs");
            reading.At=log.At.AddSeconds(-1);
            Verify(QuotaMonitor.Merge(log,reading)==log,"late older query does not roll back logs");
            var quota=new QuotaMonitor();
            var turns=new TurnReader("thread",r=>{},null,quota);
            turns.Read(Event("turn_context",new {turn_id="active",model="gpt-6.3-astra"}));
            var info=new {total_token_usage=new {total_tokens=100},last_token_usage=Usage(100)};
            turns.Read(Event("event_msg",new {type="token_count",info=info,rate_limits=Meter(reset,31)}));
            System.Threading.Thread.Sleep(5);
            turns.Read(Event("event_msg",new {type="token_count",info=info,rate_limits=Meter(reset,33)}));
            quota.Publish(DateTime.Now);
            Verify(quota.Count==2&&quota.Latest.Windows.Single().Left==67,"unchanged token total can still update the allowance");
        }
        static Button[] Periods(LensApp view){
            return view.UI<StackPanel>("Panel").Children.OfType<Grid>()
                .SelectMany(g=>g.Children.OfType<Button>()).Where(b=>b.Tag is int).ToArray();
        }
        static string PeriodText(LensApp view){
            return String.Join("|",Periods(view).SelectMany(b=>((StackPanel)b.Content).Children.OfType<Grid>())
                .SelectMany(g=>g.Children.OfType<TextBlock>()).Select(t=>t.Text));
        }
        static void TierViews(DateTime now){
            var q=new QuotaMonitor();
            var reset=now.AddDays(4);
            var usage=Usage(110000,108000,900);
            for(int i=0;i<=160;i++){
                var snapshot=Meter(now.AddHours(3),i/2,"plus",300);
                snapshot["secondary"]=Meter(reset,i/10,"plus").Obj("primary");
                q.Observe("main",now.AddSeconds(i-161),snapshot,"gpt-6.3-astra","standard",usage,(i+1)*110900,i*110900);
            }
            q.Publish(now);
            var shortWin=q.Latest.Window(300);var week=q.Latest.Window(10080);
            Verify(shortWin.Trend.Ready&&week.Trend.Ready&&shortWin.Trend.Estimate.UsedPoints==79&&week.Trend.Estimate.UsedPoints==15,"both Plus periods produce complete independent blocks");
            Verify(shortWin.Trend.Estimate.RawTotal==22180000&&week.Trend.Estimate.RawTotal==110900000&&
                shortWin.Trend.Estimate.Remaining(20,false)==4436000,"5h and week never added");
            var view=new LensApp(true,q);DatedSampleViews(view);view.Accept(ProjectReport("示例项目","a","b",10,30));
            view.Open("quota");Render(view,"quota-plus-week");
            Verify(Periods(view).Length==2&&DetailsText(view).Contains("15→16%")&&DetailsText(view).Contains("11.9 万")&&!DetailsText(view).Contains("本周总量"),"Plus defaults to its own week");
            ClickProjectButton(Periods(view).Single(b=>(int)b.Tag==300));Render(view,"quota-plus-short");
            Verify(DetailsText(view).Contains("79→80%")&&DetailsText(view).Contains("2.4 万")&&!DetailsText(view).Contains("15→16%"),"switch to Plus short estimate and matching comparison");
            view.UpdateQuota(DateTime.Now,true);
            view.Accept(ProjectReport("示例项目","a","c",5,3));
            Verify(DetailsText(view).Contains("79→80%"),"selected period survives live updates");
            ClickProjectButton(Periods(view).Single(b=>(int)b.Tag==10080));
            Verify(DetailsText(view).Contains("15→16%"),"return to week");
            var pro=Series(Enumerable.Repeat(550000,7).ToArray(),(i,d)=>d["plan_type"]="pro");
            var p=new LensApp(true,pro);DatedSampleViews(p);p.Accept(ProjectReport("示例项目","c","d",12,30));p.Open("quota");Render(p,"quota-pro200");
            Verify(!Periods(p).Any()&&DetailsText(p).Contains("278 万")&&DetailsText(p).Contains("275 万")&&
                !DetailsText(p).Contains("1.42 亿"),"Pro 200 gets the proper reference, no imitation short window");
        }
        static void QuotaViewTests(DateTime now,Dictionary<string,object> pair,QuotaMonitor warning){
            var lens=new LensApp(true);
            var button=lens.UI<Button>("Quota");
            Verify((string)button.Content=="额度 —","never assume an allowance");
            ClickProjectButton(button);
            Verify(lens.UI<TextBlock>("DrawerTitle").Text=="ChatGPT 额度"&&lens.UI<Button>("RefreshQuota").Visibility==Visibility.Visible,"drawer can refresh with no messages");
            Render(lens,"quota-empty");
            var active=new QuotaMonitor();
            active.Observe("thread",now,pair,"gpt-6.3-astra","",Usage(),1,0);active.Publish(now);
            var view=new LensApp(true,active);
            for(int i=0;i<8;i++)view.Accept(SampleTurn(i));
            Verify(view.UI<TextBlock>("Verdict").Text=="未见降智"&&view.UI<TextBlock>("Verdict").Foreground.ToString()=="#FF62E79C","consistent usage labeled as a limited signal");
            var successful=SampleTurn(9);successful.Stats.CheckExit=0;successful.Stats.CheckType="测试";view.Accept(successful);
            Verify(successful.Result.Verdict=="正常"&&view.UI<TextBlock>("Verdict").ToolTip.ToString().Contains("命令通过"),"normal after successful check");
            var quota=view.UI<Button>("Quota");
            ClickProjectButton(quota);Render(view,"quota-two");
            Verify((string)quota.Content=="5h余 7%"&&quota.Foreground.ToString()=="#FFFF8087"&&PeriodText(view).Contains("剩余 55%")&&
                PeriodText(view).Contains("剩余 7%")&&!DetailsText(view).Contains("疑似缩水"),"scarcity and shrinkage are different");
            view.UpdateQuota(now.AddMinutes(18),false);
            Verify((string)quota.Content=="上次 7%"&&DetailsText(view).Contains("等待更新"),"stale percentages are labelled");
            view.UpdateQuota(now.AddHours(3),false);
            Verify((string)quota.Content=="上次 55%","expired short window removed from header");
            view.UpdateQuota(now.AddDays(6),false);
            Verify((string)quota.Content=="额度 —"&&!DetailsText(view).Contains("剩余"),"reset cannot imply 100% remaining");
            var empty=Meter(now.AddHours(3),100);
            active.Observe("thread",now.AddSeconds(1),empty,"gpt-6.3-astra","",Usage(),2,1);active.Publish(now.AddSeconds(1));
            view.UpdateQuota(now.AddSeconds(2),false);
            Verify((string)quota.Content=="周余 0%"&&DetailsText(view).Contains("已用完")&&!DetailsText(view).Contains("疑似缩水"),"exhaustion alone is not a cut");
            Render(view,"quota-zero");
            ClickProjectButton(view.UI<Button>("Mini"));
            Verify(quota.Visibility==Visibility.Collapsed,"mini mode reserves space for verdict");
            ClickProjectButton(view.UI<Button>("Mini"));
            ClickProjectButton(view.UI<Button>("Pause"));
            Verify(!view.UI<Button>("RefreshQuota").IsEnabled,"paused monitoring cannot query account");
            var alarm=new LensApp(true,warning);
            alarm.Accept(ProjectReport("示例 A","one","a",5,3,true));
            alarm.Accept(ProjectReport("示例 B","two","b",20,4,true));
            var box=alarm.UI<StackPanel>("ProjectBox");
            Verify(box.Visibility==Visibility.Visible,"concurrent projects before opening quota");
            ClickProjectButton(alarm.UI<Button>("Quota"));
            Verify(!DetailsText(alarm).Contains("疑似缩水")&&box.Visibility==Visibility.Collapsed&&
                alarm.UI<Button>("Quota").Foreground.ToString()!="#FFFF8087","shared use cannot trigger personal alarm");
            Render(alarm,"quota-warning");
            ClickProjectButton(alarm.UI<Button>("Dismiss"));
            Verify(box.Visibility==Visibility.Visible&&alarm.UI<StackPanel>("Drawer").Visibility==Visibility.Collapsed,"project view restored when closing quota");
        }
    }
}
