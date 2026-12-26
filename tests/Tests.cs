using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Text;
using System.Linq;
using System.Threading;
using System.Web.Script.Serialization;
namespace Lens {
    partial class Tests {
        static int count;
        static void Verify(bool ok,string name){if(!ok)throw new Exception(name);count++;}
        static void Render(LensApp a,string name){
            var root=(FrameworkElement)a.window.Content;
            for(int i=0;i<3;i++){
                root.InvalidateMeasure();root.Measure(new Size(410,1000));root.Arrange(new Rect(root.DesiredSize));root.UpdateLayout();
                root.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,new Action(()=>{}));
            }
            root.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,new Action(()=>{}));
            var bmp=new RenderTargetBitmap((int)Math.Ceiling(root.ActualWidth)+26,(int)Math.Ceiling(root.ActualHeight)+26,96,96,PixelFormats.Pbgra32);
            bmp.Render(root);
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bmp));
            using(var stream=File.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,name+".png")))encoder.Save(stream);
        }
        static string Event(string kind,object payload){
            return new JavaScriptSerializer().Serialize(new {timestamp=DateTime.UtcNow.ToString("o"),type=kind,payload=payload})+"\n";
        }
        static Report Check(string question,string answer){return Analysis.Evaluate(new Observation{Prompt=question,Answer=answer});}
        [STAThread]static void Main(string[] args){
            try{RunChecks(args);}catch(Exception e){Console.Error.WriteLine(e);Environment.ExitCode=1;}
        }
        static void RunChecks(string[] args){
            if(LocalChild.IsChild(args)){LocalChild.Serve(args[0]==LocalChild.FullArg,Environment.CurrentDirectory);return;}
            Console.OutputEncoding=Encoding.UTF8;
            if(args.Length==2&&args[0]=="--local-models"){WorkerTests(args[1]);Console.WriteLine("PASS "+count);return;}
            if(args.Length>=2&&args[0]=="--local-replay"){LocalReplay(args);return;}
            if(args.Contains("--answers")){Answers44();Console.WriteLine("PASS "+count);return;}
            if(args.Contains("--local")){RuleLocalTests();Console.WriteLine("PASS "+count);return;}
            if(args.Contains("--sample-check")){PeerSmoke();return;}
            if(args.Contains("--quota")){
                string notice;
                var result=QuotaReader.Read(out notice);
                if(result==null)throw new InvalidOperationException(notice);
                foreach(var w in result.Windows)Console.WriteLine("Account "+result.Plan+" "+w.Minutes+"m · "+w.Left+"% left · "+w.Reset.ToString("yyyy-MM-dd HH:mm:ss"));
                Console.WriteLine("Available resets "+result.Resets);
                return;
            }
            if(args.Contains("--observe")){
                // Read-only diagnostic. Never print text, paths, IDs or raw events.
                var home=Environment.GetEnvironmentVariable("CODEX_HOME");
                if(String.IsNullOrEmpty(home))home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex");
                var journal=new RequestJournal(RequestJournal.DefaultPath);
                if(!Directory.Exists(journal.DirectoryName)||!Directory.Exists(Path.Combine(home,"sessions")))throw new InvalidOperationException("Log or receipt directory unavailable");
                using(var stop=new CancellationTokenSource()){
                    int observed=0;
                    var monitor=new LogSource(Path.Combine(home,"sessions"),r=>{
                        if(r.Requests==null||r.Requests.Time<DateTime.UtcNow.AddHours(-1).Ticks)return;
                        observed++;
                        var now=DateTime.UtcNow;var lag=TimeSpan.FromTicks(now.Ticks-r.Requests.Time);
                        Console.WriteLine("callback "+(r.Live?"generating":r.Stats.Finished?"finished":"pending")+
                            " successes="+r.Requests.Completed+" failures="+r.Requests.Failed+" cancelled="+r.Requests.Cancelled+
                            " models="+String.Join(",",r.Requests.Models)+" exact="+r.Identity.ExactTrace+" field="+r.Identity.ResponseField+
                            " route="+(r.Identity.RouteKind!="")+" receipt age ms="+((long)lag.TotalMilliseconds));
                    },null,journal);
                    stop.CancelAfter(18000);monitor.Run(stop.Token);
                    Console.WriteLine("Observed changes="+observed+" "+monitor.Status+" "+journal.Status);
                }
                return;
            }
            if(args.Contains("--listener")){
                var fixture=new Baseline();
                var ws=new WebSource(x=>{
                    lock(fixture){
                        fixture.Review(x);
                        var a=x.Result.Audit;
                        Console.WriteLine(String.Join("/",x.ModelText,x.Strength,LensApp.Headline(x),ReplyProfile.Valid(x.Stats.Profile)?"profile":"-",
                            x.Stats.Criteria!=null?"criteria":"-",a!=null?a.Remembered:0,x.Stats.Rule,x.Fail,x.Result.Reliability));
                    }
                },0);
                new Thread(ws.Run){IsBackground=true}.Start();
                for(int n=0;n<80&&ws.BoundPort==0;n++)Thread.Sleep(25);
                Console.WriteLine(ws.BoundPort>0?"READY "+ws.BoundPort:"ERROR");Console.ReadLine();return;
            }
            if(args.Contains("--replay")){
                var replay=ReplayAudit.Run(args);
                Console.WriteLine("FileOnly="+replay.Count(r=>r.Result.Audit!=null&&r.Result.Audit.FileEvents>0&&r.Result.Audit.FileEvents==r.Result.Audit.Observed&&
                        r.Result.Audit.Passed+r.Result.Audit.Failed==r.Result.Audit.Observed)+
                    " documentedEarlier="+replay.Count(r=>r.Stats.Work!=null&&r.Stats.Work.PassedBeforeDocs>0)+
                    " calibrated="+replay.Count(r=>r.Result.Signals.Adjustment!=0)+" feedback="+replay.Count(r=>r.Result.Signals.Feedback!=0));
                return;
            }
            if(args.Contains("--summary")){SummaryTests();Console.WriteLine("PASS "+count);return;}
            if(args.Contains("--upgrade")){PassiveUpgradeTests();Console.WriteLine("PASS "+count);return;}
            if(args.Contains("--audit")){TaskAuditTests();Console.WriteLine("PASS "+count);return;}
            if(args.Contains("--coverage")){LiteCoverage();return;}
            if(args.Contains("--light")){LightweightTests();Console.WriteLine("PASS "+count);return;}
            EvidenceTests();
            RealtimeTests();
            RequestTests(args.Contains("--offline"));
            if(!args.Contains("--history-only"))Personal(args.Contains("--offline"));
            Verify(Check("56×34=?","1904").Pass==1,"calc");
            Verify(Check("1+1","3").Fail==1,"bad sum");
            Verify(Check("你好","我使用了 GPT-6").Strength==0,"text cannot self-identify");
            Verify(Check("你好","好").Status=="无法判断","short response");
            Verify(Check("请仅输出 JSON 对象","{\"x\":2}").Pass==1,"json");
            Verify(Check("只输出JSON","invalid").Fail==1,"json only");
            Verify(Check("请只回复「hey」","hey!").Fail==1,"exact");
            Verify(Check("[Lens-321-12-10] 独立完成以下四项 这四个键","{\"a\":3842,\"b\":\"0121123\",\"c\":[10,12,321],\"d\":322}").TestScore==5,"challenge");
            Verify(Check(Analysis.Challenge(),"x").TestScore==0,"challenge parse");
            Verify(Check("test",String.Join("\n",Enumerable.Repeat(new String('f',30),4))).Status=="需复核","repeat");
            Verify(Data.Annotation("Used GPT-5.4 Thinking")=="GPT-5.4 Thinking","annotation");
            Verify(Data.Annotation("已使用 GPT-5.4")=="GPT-5.4","cn annotation");
            Verify(Data.Annotation("本次回答使用了 GPT-5.4")=="GPT-5.4","expanded cn annotation");
            Verify(Data.Annotation("Model used: GPT-5.4")=="GPT-5.4","english model tooltip");
            Verify(Data.Annotation("由 GPT-5.4 回覆")=="GPT-5.4","traditional tooltip");
            Verify(Data.Annotation("我使用了 gpt-5.4")=="","model self-report ignored");
            Verify(Data.CleanModel("GPT-5.4<script>")=="","invalid");
            Verify(Analysis.Evaluate(new Observation{Selection="Auto"}).Strength==0,"auto");
            var changed=Analysis.Evaluate(new Observation{Selection="GPT-5",Model="gpt-5-mini",Strength=2,Answer="text"});
            Analysis.Compare(changed,null);
            Verify(changed.Status=="疑似降档","explicit smaller variant");
            var cross=Analysis.Evaluate(new Observation{Selection="GPT-5.4",Model="gpt-5-mini",Strength=2,Answer="text"});
            Analysis.Compare(cross,null);Verify(cross.Status=="无法判断","different families are ambiguous");
            Verify(Analysis.Trend(new[]{4,3,3,5,5,5}.Select(n=>new Report{TestScore=n})).Contains("成绩下降"),"trend");
            Verify(Analysis.Trend(new[]{4,3,3,5,5}.Select(n=>new Report{TestScore=n}))=="","too few tests");
            WorkIndex.Add("这是一条用于模拟工作视图去重的进度消息，附带一些其他文字。",false);
            Verify(WorkIndex.Matched(new[]{new Observation{Answer="进度 · 这是一条用于模拟工作视图去重的进度消息！"}}),"match commentary");
            Verify(!WorkIndex.Matched(new[]{new Observation{Answer="短消息"}}),"short messages cannot be matched");
            Verify(LogSource.IsUser(@"{""type"":""session_meta"",""payload"":{""thread_source"":""user""}}"),"user log");
            Verify(!LogSource.IsUser(@"{""type"":""session_meta"",""payload"":{""thread_source"":""guardian_review""}}"),"ignore helper");
            var all=new List<Report>();
            var tail=new Tail{Reader=new TurnReader("unit",o=>all.Add(Analysis.Evaluate(o)))};
            var stream=new MemoryStream();
            Action<string> append=s=>{stream.Position=stream.Length;byte[] bytes=Encoding.UTF8.GetBytes(s);stream.Write(bytes,0,bytes.Length);tail.Read(stream,stream.Length);};
            append(Event("event_msg",new{type="task_started",turn_id="a"}));
            append(Event("turn_context",new{model="gpt-6.3-astra",turn_id="a",effort="high"}));
            Verify(all.Count==1&&all[0].Live&&all[0].Strength==1,"live");
            append(Event("event_msg",new{type="item_completed",turn_id="a",item=new{type="UserMessage",content=new[]{new{text="只回复「猫」"}}}}));
            append(Event("response_item",new{type="message",phase="commentary",role="assistant",content=new[]{new{text="no"}}}));
            Verify(all.Count==1,"skip interim");
            var line=Event("response_item",new{type="message",phase="final_answer",role="assistant",content=new[]{new{text="猫"}}});
            append(line.Substring(0,line.Length-2));Verify(all.Count==1,"partial");
            append(line.Substring(line.Length-2));Verify(all.Last().Pass==1&&!all.Last().Live,"complete");
            append(Event("event_msg",new{type="task_complete",turn_id="a",last_agent_message="猫"}));
            Verify(all.Last().Pass==1,"final event");
            append(Event("event_msg",new{type="task_started",turn_id="b"}));
            append(Event("event_msg",new{type="model_reroute",to_model="gpt-5-mini",reason="fallback",turn_id="b"}));
            append(Event("event_msg",new{type="task_complete",turn_id="b",last_agent_message="ok"}));
            Verify(all.Last().Status=="模型回退"&&all.Last().Strength==2,"fallback");
            append(Event("event_msg",new{type="task_started",turn_id="c"}));
            append(Event("event_msg",new{type="task_complete",turn_id="c",last_agent_message="ok"}));
            Verify(all.Last().Strength==0,"no leaked model");
            var back=new List<Report>();
            var prior=new Tail{Reader=new TurnReader("test",o=>back.Add(Analysis.Evaluate(o)))};
            string log=Event("turn_context",new{model="gpt-5",turn_id="x"})+new string(' ',1024*1024)+"\n";
            log+=Event("event_msg",new{type="task_complete",turn_id="x",last_agent_message="ok"});
            var longStream=new MemoryStream(Encoding.UTF8.GetBytes(log));
            prior.Read(longStream,longStream.Length);
            Verify(back.Count==2&&back.Last().ModelText=="gpt-5","long turn recovery");
            var lab=new[]{new Label("ChatGPT GPT-5",true),new Label("你说："),new Label("1+1"),new Label("ChatGPT 说："),
                new Label("2"),new Label("复制",true),new Label("使用了 GPT-5.4",true),new Label("You said:"),new Label("Hello"),new Label("ChatGPT said:"),new Label("Used GPT-4")};
            var items=Transcript.Extract(lab,"桌面","chat");
            Verify(items.Count==2&&Analysis.Evaluate(items[0]).Strength==3&&Analysis.Evaluate(items[0]).Pass==1,"desktop read");
            Verify(Analysis.Evaluate(items[1]).Strength==1&&items[0].Selection=="","ignore claim and old selections");
            var textHint=Transcript.Extract(new[]{new Label("ChatGPT said:"),new Label("hello"),new Label("Copy",true),new Label("Used GPT-5")},"桌面","chat");
            Verify(textHint.Single().Strength==2,"model note near actions");
            Verify(Transcript.Extract(lab.Concat(new[]{new Label("停止生成",true)}).ToList(),"桌面","chat").Count==1,"stream");
            var dict=new Dictionary<string,object>{{"id",new string('a',24)},{"thread",new string('b',24)},{"check","test:10101"},{"slug","gpt-5-mini"}};
            var sample=WebSource.Decode(dict);
            Verify(sample.TestScore==3&&sample.Strength==2,"web results");
            dict["check"]="bad";Verify(WebSource.Decode(dict)==null,"bad code");
            var app=new Application();
            QuotaTests();
            PeerTests();
            MergeTests();
            ProjectTests();
            AbilityTests();
            LightweightTests();
            TaskAuditTests();
            PassiveUpgradeTests();
            SummaryTests();
            RuleLocalTests();
            Answers44();
            var queued=new LensApp(true);
            for(int i=0;i<24;i++)queued.Queue(SampleTurn(i));
            queued.window.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,new Action(()=>{}));
            Verify(queued.reports.Count==24&&queued.baseline.Total==24,"batched hidden replay preserves entire baseline");
            var lens=new LensApp(true);
            Render(lens,"empty");
            foreach(var report in all)lens.Accept(report);
            Verify(lens.reports.Count==3,"dedupe");
            sample.At=DateTime.Now.AddSeconds(1);lens.Accept(sample);
            Render(lens,"web");
            Action<Button> click=btn=>btn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,btn));
            click(lens.UI<Button>("History"));Render(lens,"history");
            var panel=lens.UI<StackPanel>("Panel");
            Verify(lens.UI<TextBlock>("DrawerTitle").Text=="最近记录","history button");
            var flag=((StackPanel)panel.Children[0]).Children.OfType<Button>().Last();
            click(flag);
            Verify(panel.Children.OfType<Button>().Count()==2,"risk filter shows warnings only");
            click(panel.Children.OfType<Button>().First());
            Verify(lens.UI<TextBlock>("DrawerTitle").Text=="本条详情"&&lens.UI<Button>("Latest").Visibility==Visibility.Visible,"history drilldown");
            click(lens.UI<Button>("Latest"));
            Verify(lens.UI<Button>("Latest").Visibility==Visibility.Collapsed&&lens.UI<TextBlock>("Source").Text=="ChatGPT 网页","return to most recent");
            click(lens.UI<Button>("Dismiss"));
            Verify(lens.UI<StackPanel>("Drawer").Visibility==Visibility.Collapsed,"drawer closed");
            lens.Open("settings");Render(lens,"settings");
            click(lens.UI<Button>("Details"));Render(lens,"details");
            Verify(lens.UI<TextBlock>("DrawerTitle").Text=="本条详情"&&DetailsText(lens).Contains("调用模型"),"details button");
            DetailsTests();
            click(lens.UI<Button>("Mini"));
            Verify(lens.UI<StackPanel>("Body").Visibility==Visibility.Collapsed,"mini mode");
            click(lens.UI<Button>("Mini"));
            Verify(lens.UI<StackPanel>("Body").Visibility==Visibility.Visible,"restore");
            click(lens.UI<Button>("Pause"));Verify(lens.UI<TextBlock>("State").Text=="已暂停","pause state");
            click(lens.UI<Button>("Pause"));
            var recent=new List<Report>();
            var real=new LogSource(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex","sessions"),r=>recent.Add(r));
            var watch=System.Diagnostics.Stopwatch.StartNew();real.Poll();int initial=recent.Count;real.Poll();
            Console.WriteLine("Local log check: "+initial+" reports, "+recent.Count(r=>r.Live)+" live, "+recent.Count(r=>r.Strength>0)+" model hints. "+watch.ElapsedMilliseconds+" ms");
            // Other active projects and late receipts can legitimately advance
            // between scans. Re-delivering an unchanged revision is a duplicate.
            Func<Report,string> revision=r=>Data.Hash(String.Join("|",r.Id,r.At.Ticks,r.Pulse.Ticks,r.Live,r.Partial,
                r.Stats.Finished,r.Stats.Calls,r.Stats.Chars,r.Stats.Output,r.Stats.CheckExit,r.TraceKey,r.ModelText,r.Strength,
                r.Identity.RouteText,r.Identity.Conflict,r.Identity.ExactTrace,r.ProgressModel,r.ProgressMessages,r.Restored));
            var seenRevisions=new HashSet<string>(recent.Take(initial).Select(revision));
            Verify(recent.Skip(initial).All(r=>seenRevisions.Add(revision(r))),"no duplicate unchanged reports on rescan");
            if(recent.Count>initial)recent=recent.GroupBy(v=>v.Id).Select(g=>g.Last()).OrderBy(r=>r.At).ToList();
            if(initial>0){
                var actual=new LensApp(true,real.Quota);foreach(var r in recent)actual.Accept(r);Render(actual,"live");
                actual.Open("quota");Render(actual,"quota-live");actual.Open("points");Render(actual,"quota-live-points");
                actual.Open("samples");Render(actual,"quota-live-samples");actual.Open("samples");
                var currentQuota=real.Quota.Latest;
                if(currentQuota!=null)foreach(var w in currentQuota.Windows){
                    var q=w.Trend.Estimate;
                    if(q.Points.Length>0)Console.WriteLine("1% ticks {0}/{1} · raw {2} · equivalent {3:0} · local share {4:0.0}% · recent {5} -> {6}, raw {7}, equivalent {8:0}",
                        q.UsedPoints,q.Points.Length,q.RecordedRaw,q.RecordedEquivalent,q.Ready?100*q.RecordedEquivalent/q.EquivalentTotal:0,
                        q.Points.Last().End-1,q.Points.Last().End,q.Points.Last().Raw,q.Points.Last().Work);
                    if(q.Ready)Console.WriteLine("Token estimate "+q.UsedPoints+" of "+q.Points.Length+" ticks · "+q.RawTotal.ToString("F0")+" raw · "+q.EquivalentTotal.ToString("F0")+" equivalent · "+q.Remaining(w.Left,false).ToString("F0")+" left · "+q.CacheRate.ToString("F2")+"% cached");
                }
                if(currentQuota!=null)foreach(var w in currentQuota.Windows)
                    Console.WriteLine("Quota "+real.Quota.Count+" snapshots "+currentQuota.Plan+" "+w.Minutes+"m "+w.Left+"% left reset "+w.Reset.ToString("MM/dd HH:mm")+" · "+w.Trend.Status+
                        " "+w.Trend.CurrentCount+" vs "+w.Trend.PriorCount+" segments ("+w.Trend.Current.ToString("F0")+" vs "+w.Trend.Prior.ToString("F0")+" per point) delta "+w.Trend.Change.ToString("F1")+"%");
                var receiptLog=new RequestJournal(RequestJournal.DefaultPath);
                var connected=new LensApp(true,real.Quota);
                foreach(var v in recent){
                    var copy=v.Copy();copy.Requests=receiptLog.Read(Data.Hash(v.Id.ToLowerInvariant()));
                    if(copy.Requests!=null){copy.ProgressModel="";copy.ProgressMessages=0;}
                    if(copy.Requests!=null||copy.Live)connected.Accept(copy);
                }
                if(connected.reports.Count>0){
                    Console.WriteLine("Protected receipts joined "+connected.reports.Count(x=>x.Requests!=null)+" / active "+connected.reports.Count(x=>x.Live)+" / interim-only "+connected.reports.Count(x=>x.Live&&x.ProgressModel!="")+" / final events "+connected.reports.Count(x=>x.Identity.ExactTrace));
                    connected.Open("details");Render(connected,"connected");
                }
                var complete=recent.Where(x=>!x.Partial&&!x.Live&&x.Stats.Finished).ToList();
                LiteReport(complete);
                Console.WriteLine("Stream index "+real.TraceStatus+" / exact keys "+complete.Count(x=>x.TraceKey!="")+" / joined "+complete.Count(x=>x.Identity.ExactTrace)+" / conflicts "+complete.Count(x=>x.Identity.Conflict));
                Console.WriteLine("Response fields "+complete.Count(x=>x.Identity.ResponseField)+" / last 10 event matches "+complete.OrderByDescending(r=>r.At).Take(10).Count(x=>x.Identity.ExactTrace));
                Console.WriteLine("Distinct confidence values "+complete.Select(x=>x.Result.Reliability).Distinct().Count()+" | risk scored "+complete.Count(x=>x.Result.Risk>=0)+" | reroutes "+complete.Count(x=>x.Identity.RouteKind!=""));
                Console.WriteLine("Passive evidence: direct="+complete.Count(x=>x.Pass+x.Fail>0)+" commands="+complete.Count(x=>x.Stats.CheckExit>=0)+" matched outcomes="+complete.Count(x=>x.Result.Trend!="")+" declined="+complete.Count(x=>x.Result.Decline));
                Console.WriteLine("Complete: "+complete.Count+" / learned "+actual.baseline.Total+
                    " / reasoning "+complete.Count(x=>x.Stats.Reason>=0)+" / first "+complete.Count(x=>x.Stats.First>=0)+" / speed "+complete.Count(x=>x.Stats.Speed>0));
                foreach(var group in complete.GroupBy(v=>v.Stats.Mode)){
                    Console.WriteLine(group.Key+" "+group.Count()+" | "+String.Join("  ",group.GroupBy(x=>LensApp.Headline(x)).Select(g=>g.Key+"="+g.Count())));
                }
                var recentDone=complete.LastOrDefault();
                if(recentDone!=null){
                    Console.WriteLine("Most recent: "+String.Join("/",recentDone.Stats.Calls,recentDone.Stats.Reason,recentDone.Stats.Output,recentDone.Stats.Visible,recentDone.Stats.First,recentDone.Stats.Generation,recentDone.Result.Count));
                    var detail=new LensApp(true,real.Quota);
                    foreach(var v in complete){
                        var report=v.Copy();
                        report.Requests=receiptLog.Read(Data.Hash(v.Id.ToLowerInvariant()));
                        detail.Accept(report);
                    }
                    detail.Open("details");Render(detail,"replay");
                    var selected=detail.reports.First();
                    Console.WriteLine("Latest completed "+selected.At.ToString("HH:mm:ss")+" · "+LensApp.Headline(selected)+
                        " · risk "+selected.Result.Score+" · confidence "+selected.Result.Level+
                        " · identity "+selected.Confidence+" · event "+selected.Identity.ExactTrace+
                        " · response field "+selected.Identity.ResponseField+" · model "+selected.Model+
                        " · success "+(selected.HasRequest?selected.Requests.Completed.ToString():"-")+
                        " · conflict "+(selected.RequestDiff||selected.Identity.Conflict||selected.Mixed)+" · fallback "+selected.Fallback);
                }
                Verify(complete.All(x=>x.Result.Peers.All(y=>y.Time<x.At.ToUniversalTime().Ticks&&y.Key!=Data.Hash(x.Id)&&y.Mode==x.Stats.Mode)),"no future, self or other mode");
            }
            Console.WriteLine("PASS "+count);
        }
        static string DetailsText(LensApp lens){
            return String.Join("|",lens.UI<StackPanel>("Panel").Children.OfType<Grid>()
                .SelectMany(g=>g.Children.OfType<TextBlock>()).Select(t=>t.Text));
        }
        static void DetailsTests(){
            var view=new LensApp(true);view.Open("details");
            var turn=SampleTurn(25,"persistent");
            view.Accept(turn);
            Verify(DetailsText(view).Contains("所选模型|gpt-5|型号置信度|仅有所选型号  ·  0/100")&&!DetailsText(view).Contains("调用模型"),"configuration never fills active model");
            var eventOnly=turn.WithEvent("gpt-5-mini");view.Accept(eventOnly);
            Verify(DetailsText(view).Contains("调用模型|gpt-5-mini|型号置信度|最终事件  ·  68/100")&&!DetailsText(view).Contains("未确认"),"event and score shown directly");
            Verify(view.UI<TextBlock>("Verdict").Text=="未见降智"&&view.UI<TextBlock>("Verdict").Foreground.ToString()=="#FF62E79C"&&
                view.UI<StackPanel>("Panel").Children.OfType<Grid>().SelectMany(g=>g.Children.OfType<TextBlock>()).Any(t=>t.Text.Contains("最终事件")&&t.Foreground.ToString()=="#FF62E79C"),
                "model switch alone cannot change capability and final event stays green");
            Render(view,"event-only");
            var mixed=eventOnly.Copy();mixed.Requests=new RequestRecord{Completed=6,Models=new[]{"gpt-5","gpt-5-mini"}};
            view.Accept(mixed);
            Verify(DetailsText(view).Contains("调用模型|gpt-5-mini|同轮调用|gpt-5、gpt-5-mini"),"mixed and final model are both visible");
            var route=mixed.Copy();route.Identity.Route("gpt-5","gpt-5-mini",true);route.Identity.Resolve(route);view.Accept(route);
            Render(view,"mixed");
            Verify(DetailsText(view).Contains("明确回退|gpt-5 → gpt-5-mini"),"actual route survives compact view");
            var successful=turn.WithEvent("gpt-5");
            successful.Requests=new RequestRecord{Completed=6,Models=new[]{"gpt-5"}};
            view.Accept(successful);Render(view,"compact");
            var compact=DetailsText(view);
            Verify(compact.Contains("所选模型|gpt-5|调用模型|gpt-5")&&compact.Contains("成功调用|6 次"),"matching success in compact details");
            Verify(compact.Contains("推理 Token")&&compact.Contains("首 Token")&&compact.Contains("生成速度")&&!compact.Contains("判断规则"),"only parameters in details");
            Verify(view.UI<StackPanel>("Panel").ActualHeight<280&&view.UI<ScrollViewer>("Scroll").ScrollableHeight==0,"typical completion fits without scrolling");
            Verify(view.UI<TextBlock>("Type").Text.Contains(successful.Result.Level)&&view.UI<TextBlock>("Verdict").Text==LensApp.Headline(successful),"summary includes verdict and confidence");
            var routeOnly=turn.Copy();routeOnly.Identity.Route("gpt-5","gpt-5-mini",false);routeOnly.Identity.Resolve(routeOnly);view.Accept(routeOnly);
            Verify(DetailsText(view).Contains("路由型号|gpt-5-mini")&&!DetailsText(view).Contains("调用模型"),"route alone is not a successful request");
            routeOnly=routeOnly.Copy();routeOnly.Requests=new RequestRecord{Completed=6,Models=new[]{"gpt-5-mini"}};view.Accept(routeOnly);
            Verify(DetailsText(view).Contains("调用模型|gpt-5-mini"),"request identifies model even with route");
            var pending=Analysis.Evaluate(new Observation{Source="Codex",Live=true,Id="pending",Selection="gpt-5"});
            pending.Requests=new RequestRecord{Completed=1,Models=new[]{"gpt-5-mini"}};
            view.Accept(pending);
            Verify(DetailsText(view).Contains("调用模型|gpt-5-mini")&&!DetailsText(view).Contains("生成速度")&&view.UI<TextBlock>("Type").Text=="","in-flight details do not claim final metrics");
            var web=new LensApp(true);
            var resp=new Identity();resp.Add("response","actual_model","gpt-5",99);
            web.Accept(Analysis.Evaluate(new Observation{Source="网页",Identity=resp,Answer="hello",Selection="auto"}));web.Open("details");
            Verify(DetailsText(web).Contains("调用模型|gpt-5")&&!DetailsText(web).Contains("推理 Token"),"response field available on web, no invented usage");
        }
    }
}
