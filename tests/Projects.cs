using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Lens {
    partial class Tests {
        static void ClickProjectButton(Button b){b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,b));}
        static string ProjectText(Button b){return String.Join("|",((Grid)b.Content).Children.OfType<TextBlock>().Select(t=>t.Text));}
        static Report ProjectReport(string project,string session,string turn,int ago,int calls,bool live=false,bool downgrade=false){
            string model=downgrade?"gpt-5-mini":"gpt-5";
            var r=Analysis.Evaluate(new Observation{
                Id=session+"/"+turn,Thread=session,Source="Codex",Project=project,At=DateTime.Now.AddSeconds(-ago),
                Selection="gpt-5",Live=live,Prompt="1+1",Answer=live?"":downgrade?"3":"2",
                Stats=new Metrics{Finished=!live,Mode="high",Calls=calls,Reason=live?-1:320,Output=live?-1:1250,
                  First=live?-1:1320,Visible=live?-1:210,Generation=live?-1:3500,Duration=live?-1:58650}
            });
            if(!live)r=r.WithEvent(model);
            if(calls>0)r.Requests=new RequestRecord{Completed=calls,Models=new[]{model},Time=r.At.ToUniversalTime().Ticks};
            return r;
        }
        static void ProjectTests(){
            FileProjectTests();
            ProjectArchiveTests();
            var view=new LensApp(true);
            var list=view.UI<StackPanel>("ProjectList");
            Func<Button[]> buttons=()=>list.Children.OfType<Button>().ToArray();
            Func<Report,Button> row=r=>buttons().Single(b=>(string)b.Tag==r.SessionKey);
            var box=view.UI<StackPanel>("ProjectBox");
            var shop=ProjectReport("商城前端","shop","1",76,14,true);
            view.Accept(shop);
            Verify(box.Visibility==Visibility.Collapsed,"one conversation stays compact");
            var api=ProjectReport("订单接口","api","1",52,4,false,true);
            view.Accept(api);
            Verify(api.Result.Verdict=="校验异常"&&view.UI<TextBlock>("Verdict").Text=="未见降智"&&
                ((System.Windows.Shapes.Ellipse)((Grid)row(api).Content).Children[0]).Fill.ToString()=="#FFFF8087","one wrong answer is marked red in the archive without claiming a trend");
            var docs=ProjectReport("文档站","docs","1",23,6);
            view.Accept(docs);
            Verify(box.Visibility==Visibility.Visible&&buttons().Length==3&&row(docs)!=null,"show recently completed projects alongside running tasks");
            Verify(view.UI<TextBlock>("Verdict").Foreground.ToString()=="#FF62E79C"&&view.UI<TextBlock>("Verdict").Text=="未见降智","normal headline is green");
            var api2=ProjectReport("订单接口","api","2",14,1,true);view.Accept(api2);
            var title=view.UI<TextBlock>("ProjectTitle");
            Verify(title.Text.Contains("2 进行中")&&buttons().Length==3&&ProjectText(row(shop)).Contains("正在生成|14 次")&&row(docs)==buttons().Last(),"running rows first, followed by completed projects");
            Render(view,"projects");
            ClickProjectButton(row(shop));
            Verify(view.UI<TextBlock>("Source").Text.Contains("商城前端")&&view.UI<TextBlock>("DrawerTitle").Text=="本条详情","project opens its details");
            var update=shop.Copy();update.Requests=new RequestRecord{Completed=20,Models=new[]{"gpt-5"},Time=DateTime.UtcNow.Ticks};
            var button=row(shop);view.Accept(update);
            Verify(button==row(shop)&&buttons().Length==3&&ProjectText(button).Contains("20 次"),"same row updates in place");
            var other=ProjectReport("订单接口","other","1",12,7,true);view.Accept(other);
            Verify(buttons().Length==4&&ProjectText(row(other)).Contains("#2")&&ProjectText(row(api2)).Contains("#1"),"distinct running chats share an alias safely");
            var finished=ProjectReport("商城前端","shop","1",10,21);view.Accept(finished);
            Verify(DetailsText(view).Contains("21 次")&&buttons().Length==4&&row(shop)==button&&!ProjectText(button).Contains("正在生成"),
                "pinned completion remains in the weekly list and retains its button");
            var shop2=ProjectReport("商城前端","shop","2",5,2,true);view.Accept(shop2);
            Verify(DetailsText(view).Contains("2 次")&&view.UI<TextBlock>("Verdict").Text=="正在生成","pin follows next turn in same project");
            view.BeginRename(other.SessionKey);
            view.UI<TextBox>("ProjectAlias").Text="退款服务";
            view.Accept(shop2.Copy());
            Verify(view.UI<TextBox>("ProjectAlias").Text=="退款服务"&&view.UI<Grid>("RenameBar").Visibility==Visibility.Visible,"edits survive live updates");
            ClickProjectButton(view.UI<Button>("SaveAlias"));
            Verify(ProjectText(row(other)).StartsWith("退款服务")&&ProjectText(row(api2)).StartsWith("订单接口")&&other.Project=="订单接口","alias remains per session");
            view.BeginRename(other.SessionKey);view.UI<TextBox>("ProjectAlias").Text="取消";
            ClickProjectButton(view.UI<Button>("CancelAlias"));
            Verify(ProjectText(row(other)).StartsWith("退款服务"),"cancel rename");
            view.BeginRename(other.SessionKey);view.UI<TextBox>("ProjectAlias").Text="";
            ClickProjectButton(view.UI<Button>("SaveAlias"));
            Verify(ProjectText(row(other)).StartsWith("订单接口 #2"),"clear alias");
            var apiDone=ProjectReport("订单接口","api","2",2,2,false,true);view.Accept(apiDone);
            Verify(DetailsText(view).Contains("2 次")&&view.UI<TextBlock>("Source").Text.Contains("商城前端")&&buttons().Length==4,"completion cannot steal focus");
            var apiAgain=apiDone.Copy();apiAgain.Requests=new RequestRecord{Completed=30,Models=new[]{"gpt-5-mini"}};
            view.Accept(apiAgain);
            Verify(buttons().Length==4&&view.UI<TextBlock>("Source").Text.Contains("商城前端")&&row(apiDone)!=null,"late corrections leave the project in history without duplicate rows");
            Render(view,"project-focus");
            ClickProjectButton(view.UI<Button>("FollowLatest"));
            Verify(view.UI<TextBlock>("Source").Text.Contains("订单接口"),"release focus follows latest");
            ClickProjectButton(view.UI<Button>("Dismiss"));
            ClickProjectButton(view.UI<Button>("Projects"));Verify(box.Visibility==Visibility.Collapsed,"manual list collapse");
            ClickProjectButton(view.UI<Button>("Projects"));Verify(box.Visibility==Visibility.Visible,"manual list restore");
            var stale=ProjectReport("旧项目","stale","1",121,0,true);view.Accept(stale);
            Verify(buttons().Length==4&&!LensApp.ProjectActive(stale,DateTime.Now),"hide stale unfinished-only sessions while keeping completed projects");
            var fresh=stale.Copy();fresh.Requests=new RequestRecord{Completed=3,Models=new[]{"gpt-5"},Time=DateTime.UtcNow.Ticks};
            var pulse=stale.Copy();pulse.Pulse=DateTime.Now;
            Verify(LensApp.ProjectActive(pulse,DateTime.Now)&&!LensApp.ProjectActive(pulse,DateTime.Now.AddMinutes(3)),
                "recent local usage can keep a long task active independently of hooks");
            view.Accept(fresh);
            Verify(buttons().Length==5&&ProjectText(row(fresh)).Contains("3 次"),"new receipt brings back a resumed task");
            view.Accept(ProjectReport("编译","build","1",10,2,true));view.Accept(ProjectReport("报告","report","1",15,6,true));
            Render(view,"projects-all");
            Verify(view.UI<ScrollViewer>("ProjectScroll").ScrollableHeight>0&&buttons().Length==7,"five live and two completed projects scroll");
            ClickProjectButton(view.UI<Button>("History"));
            Verify(box.Visibility==Visibility.Collapsed&&view.reports.Any(x=>x.Id==apiDone.Id),"completed records are still accessible in history");
            ClickProjectButton(view.UI<Button>("Projects"));
            Verify(box.Visibility==Visibility.Visible&&view.UI<StackPanel>("Drawer").Visibility==Visibility.Collapsed,"switch from history to running projects");
            var req=shop.Copy();
            req.Requests=new RequestRecord{Completed=1,Models=new[]{"gpt-5"}};
            var low=LensApp.DisplayModelScore(req);
            Verify(low>0&&low<LensApp.DisplayModelScore(shop)&&LensApp.DisplayModelScore(shop)<Identity.EventRank,"partial requests have lower confidence than full coverage or a final event");
            req.Requests=new RequestRecord{Completed=14,Failed=2,Models=new[]{"gpt-5"}};
            Verify(LensApp.DisplayModelScore(req)<LensApp.DisplayModelScore(shop),"failures reduce confidence");
            req.Requests=new RequestRecord{Completed=14,Models=new[]{"gpt-5","gpt-5-mini"}};
            Verify(LensApp.DisplayModelScore(req)==0,"mixed requests do not identify one final model");
            var dynamic=new LensApp(true);dynamic.Accept(apiDone);dynamic.Open("details");
            Verify(DetailsText(dynamic).Contains("最终事件 + 调用")&&!DetailsText(dynamic).Contains("未确认"),"event and successful request share one row");
            var eventField=dynamic.UI<StackPanel>("Panel").Children.OfType<Grid>().SelectMany(g=>g.Children.OfType<TextBlock>()).First(t=>t.Text.StartsWith("最终事件"));
            Verify(eventField.Foreground.ToString()=="#FF62E79C","event confidence line green");
            var resolved=apiDone.Copy();resolved.Identity.Route("gpt-5","gpt-5",false);resolved.Identity.Resolve(resolved);
            Verify(resolved.Identity.Best.Channel=="event"&&resolved.Model=="gpt-5-mini"&&resolved.Identity.Conflict,"final message preferred over intermediate route");
            var desk=new[]{new Label("You said:"),new Label("q"),new Label("ChatGPT said:"),new Label("a")};
            Verify(Transcript.Extract(desk,"桌面","first").Single().Id!=Transcript.Extract(desk,"桌面","second").Single().Id,"same text in different chats stays distinct");
            Verify(TurnReader.ProjectName(@"C:\Users\private\One\app\")=="app"&&TurnReader.ProjectName("/root/ui/")=="ui"&&TurnReader.ProjectName(@"C:\")=="","retain only directory leaf");
            var read=new List<Observation>();var parser=new TurnReader("test",o=>read.Add(o));
            parser.Read(Event("turn_context",new{turn_id="A",cwd=@"C:\Private\Dev\Store",model="gpt-5"}));
            parser.Read(Event("event_msg",new{type="task_complete",turn_id="A",last_agent_message="done"}));
            parser.Read(Event("turn_context",new{turn_id="B",model="gpt-5"}));
            Verify(read.Count==3&&read[0].Project=="Store"&&read[1].Project=="Store"&&read[2].Project=="","project propagated without stale carryover");
        }
        static void FileProjectTests(){
            var home=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"fixture-"+Guid.NewGuid().ToString("N"));
            string sessions=Path.Combine(home,"sessions");
            Directory.CreateDirectory(sessions);
            var receipts=new RequestJournal(Path.Combine(home,"records"),b=>b,b=>b);
            var app=new LensApp(true);
            var source=new LogSource(sessions,app.Accept,null,receipts);
            string a=Guid.NewGuid().ToString(),bId=Guid.NewGuid().ToString();
            // Intentionally reuse a turn ID in separate sessions to exercise the
            // full join key. A turn-only implementation leaks across projects.
            string turn=Guid.NewGuid().ToString();
            Func<string,string> path=id=>Path.Combine(sessions,"rollout-2026-12-25T10-00-00-"+id+".jsonl");
            Action<string,string> start=(id,dir)=>File.WriteAllText(path(id),
                Event("session_meta",new{id=id,thread_source="user"})+
                Event("event_msg",new{type="task_started",turn_id=turn})+
                Event("turn_context",new{turn_id=turn,cwd=dir,model="gpt-5",effort="high"}));
            start(a,@"C:\Private\src\支付网关");start(bId,@"D:\Other\docs-site");
            source.Poll();
            var list=app.UI<StackPanel>("ProjectList");
            Verify(app.reports.Count==2&&list.Children.Count==2&&app.reports.All(r=>r.Live),"two raw project logs live");
            var first=app.reports.Single(r=>r.Project=="支付网关");
            ClickProjectButton(list.Children.OfType<Button>().Single(btn=>(string)btn.Tag==first.SessionKey));
            FixtureSql(home,"logs_2.sqlite","CREATE TABLE logs(id INTEGER PRIMARY KEY,thread_id TEXT,feedback_log_body TEXT,target TEXT);"+
                "INSERT INTO logs VALUES(1,'"+a+"','turn_id="+turn+" model=gpt-5-mini item_type=\"message\" item_id=\"msg_interim\"','codex_core::stream_events_utils');"+
                "INSERT INTO logs VALUES(2,'"+a+"','turn_id="+turn+" model=gpt-5-mini item_type=\"message\" item_id=\"msg_interim\"','codex_core::stream_events_utils');");
            source.Poll();
            first=app.reports.Single(r=>r.Thread==a);
            Verify(first.ProgressMessages==1&&first.ProgressModel=="gpt-5-mini"&&!first.Identity.ExactTrace&&first.Model==""&&first.Result.Risk<0,
                "deduplicated in-progress model does not count as final evidence");
            Verify(DetailsText(app).Contains("过程型号|gpt-5-mini")&&DetailsText(app).Contains("过程事件")&&
                app.reports.Single(r=>r.Thread==bId).ProgressMessages==0,"process tag separate by thread and turn");
            Render(app,"project-inflight");
            FixtureSql(home,"logs_2.sqlite","INSERT INTO logs VALUES(3,'"+a+"','turn_id="+turn+" model=gpt-5 item_type=\"message\" item_id=\"msg_later\"','codex_core::stream_events_utils');");
            source.Poll();
            Verify(app.reports.Single(r=>r.Thread==a).ProgressModel==""&&!DetailsText(app).Contains("过程型号"),"multiple interim models withdraw single name");
            receipts.Write(Attempt(bId,turn,"gpt-5-mini"));source.Poll();
            Verify(!DetailsText(app).Contains("gpt-5-mini")&&app.reports.Single(r=>r.Thread==bId).Requests.Single=="gpt-5-mini","same turn ID, foreign session rejected");
            receipts.Write(Attempt(a,turn,"gpt-5"));source.Poll();
            Verify(DetailsText(app).Contains("调用模型|gpt-5|型号置信度|成功请求")&&app.baseline.Total==0,"pinned live request without premature scoring");
            File.AppendAllText(path(bId),Event("event_msg",new{type="task_complete",turn_id=turn,last_agent_message="done",final_agent_item_id="msg_B"}));
            source.Poll();
            File.AppendAllText(path(a),Event("event_msg",new{type="task_complete",turn_id=turn,last_agent_message="done",final_agent_item_id="msg_A"}));
            source.Poll();
            FixtureSql(home,"logs_2.sqlite","INSERT INTO logs VALUES(4,'"+bId+"','turn_id="+turn+" model=gpt-5-mini item_type=\"message\" item_id=\"msg_B\"','codex_core::stream_events_utils');"+
                "INSERT INTO logs VALUES(5,'"+a+"','turn_id="+turn+" model=gpt-5 item_type=\"message\" item_id=\"msg_A\"','codex_core::stream_events_utils');");
            source.Poll();
            Verify(app.reports.Count==2&&app.baseline.Total==2&&app.reports.All(r=>r.Identity.ExactTrace&&!r.RequestDiff&&r.Model==r.Requests.Single),"two late final event models stay in their respective projects");
            Verify(DetailsText(app).Contains("最终事件 + 调用")&&!DetailsText(app).Contains("mini")&&app.UI<TextBlock>("Source").Text=="Codex · 支付网关","pinned project after out-of-order completion");
            var second=app.reports.Single(r=>r.Thread==bId);
            Verify(list.Children.Count==2&&app.UI<Button>("Projects").IsEnabled,"finished projects remain available after all sessions finish");
            app.Open("history");
            ClickProjectButton(app.UI<StackPanel>("Panel").Children.OfType<Button>().Single(b=>b.Content is Grid&&ProjectText(b).Contains("docs-site")));
            Verify(DetailsText(app).Contains("调用模型|gpt-5-mini")&&app.UI<TextBlock>("Source").Text=="Codex · docs-site","switch to independent project");
            Console.WriteLine("PASS interleaved raw sessions, encrypted-journal interface, late events, project focus and separate model attribution");
        }
    }
}
