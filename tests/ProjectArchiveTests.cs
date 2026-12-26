using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Collections.Generic;

namespace Lens {
    partial class Tests {
        static Button ArchiveButton(Panel panel,string tag){
            foreach(var child in panel.Children){
                var btn=child as Button;
                if(btn!=null&&String.Equals(btn.Tag,tag))return btn;
                var sub=child as Panel;
                if(sub!=null){var found=ArchiveButton(sub,tag);if(found!=null)return found;}
            }
            return null;
        }
        static void ProjectArchiveTests(){
            string dir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"fixture-"+Guid.NewGuid().ToString("N"),"summaries");
            var archive=new ProjectArchive(dir);
            var app=new LensApp(true,null,null,archive);
            var evicted=ProjectReport("过期任务","old","1",8*86400,5);
            var week=ProjectReport("七天项目","within","1",7*86400-500,3);
            var olderFlag=ProjectReport("老项目","older","2",21*86400,2,false,true);
            var retired=ProjectReport("仅有中断","aborted","3",21,1);
            retired.Partial=true;
            app.Accept(evicted);app.Accept(week);app.Accept(olderFlag);app.Accept(retired);
            var list=app.UI<StackPanel>("ProjectList");
            Func<Report,Button> find=r=>list.Children.OfType<Button>().SingleOrDefault(b=>String.Equals(b.Tag,r.SessionKey));
            Verify(find(evicted)==null&&find(week)!=null&&find(retired)==null,"seven day completed-project boundary");
            Verify(find(olderFlag)!=null&&ProjectText(find(olderFlag)).Contains("历史异常"),"older flagged projects stay reachable");
            var seq=Enumerable.Range(1,8).Select(n=>ProjectReport("结算系统","private-session","turn-"+n,1500-90*n,n,false,n==1||n==7)).ToArray();
            foreach(var r in seq){
                r.Note="PRIVATE_NOTE";r.TraceKey="RAW_TRACE";r.RequestKey="PRIVATE_KEY";
                r.Requests.Key="PRIVATE_REQUEST";app.Accept(r);
            }
            var key=seq[0].SessionKey;var bucket=archive.Get(key);
            Verify(archive.Status==""&&bucket.Recent.Count==5&&bucket.Warnings.Count==2,"independent five latest and all anomalies");
            Verify(bucket.Recent.Select(x=>x.RecordKey).SequenceEqual(seq.Reverse().Take(5).Select(x=>x.RecordKey)),"latest five sorted by actual reply time");
            var correct=ProjectReport("结算系统","private-session","turn-1",1,2);
            app.Accept(correct);
            Verify(bucket.Warnings.ContainsKey(seq[0].RecordKey)&&bucket.Recent[0].RecordKey==seq[7].RecordKey,"reclassification cannot remove old warning or bump it to the top");
            var active=ProjectReport("数据同步","sync","a",23,12,true);app.Accept(active);
            Verify(list.Children[0]==find(active),"generating projects come first");
            ClickProjectButton(find(seq[0]));
            var panel=app.UI<StackPanel>("Panel");
            Func<Button[]> records=()=>panel.Children.OfType<Button>().Where(b=>b.Content is Grid).ToArray();
            Verify(records().Length==5&&FindBindingButton(panel,"全部异常 2")!=null,"project opens five completed rows and separate warnings");
            var lastButton=records().Last();
            var liveAgain=active.Copy();liveAgain.Requests=new RequestRecord{Completed=15,Time=DateTime.UtcNow.Ticks,Models=new[]{"gpt-5"}};
            app.Accept(liveAgain);
            Verify(lastButton==records().Last(),"other project updates preserve live WPF record buttons");
            var ownLive=ProjectReport("结算系统","private-session","streaming",0,1,true);
            app.Accept(ownLive);
            Verify(lastButton==records().Last()&&DetailsText(app).Contains("1 次"),"focused stream leaves recent buttons in place while refreshing parameters");
            Render(app,"weekly-projects");
            ClickProjectButton(records().Last());
            Verify(DetailsText(app).Contains("4 次")&&app.UI<Button>("Latest").Content.ToString()=="返回项目","older reply opens matching parameters");
            app.Accept(ProjectReport("其他任务","other","z",1,66));
            Verify(DetailsText(app).Contains("4 次"),"pinned details not stolen by a newer project");
            ClickProjectButton(app.UI<Button>("Latest"));
            ClickProjectButton(FindBindingButton(panel,"全部异常 2"));
            Verify(records().Length==2&&records().Last().Tag.ToString()==seq[0].RecordKey,"project warnings independent of five-row cap");
            Render(app,"weekly-flags");
            ClickProjectButton(records().Last());
            Verify(app.UI<TextBlock>("Verdict").Text=="未见降智"&&DetailsText(app).Contains("gpt-5-mini")&&DetailsText(app).Contains("算式结果有误"),"saved single failure keeps the specific failure and model in details");
            ClickProjectButton(ArchiveButton(panel,"begin-removal"));
            Verify(bucket.Warnings.Count==2&&ArchiveButton(panel,"confirm-removal")!=null,"first delete click changes nothing");
            var confirmButton=ArchiveButton(panel,"confirm-removal");
            app.Accept(liveAgain.Copy());
            Verify(confirmButton==ArchiveButton(panel,"confirm-removal"),"unrelated callbacks preserve pending confirmation");
            Render(app,"weekly-confirm");
            ClickProjectButton(ArchiveButton(panel,"cancel-removal"));
            Verify(bucket.Warnings.Count==2&&ArchiveButton(panel,"confirm-removal")==null,"cancellation preserves the exact record");
            app.Open("settings");
            ClickProjectButton(FindBindingButton(panel,"清空最近"));
            Verify(app.reports.Count==0&&archive.Flags.Count()==3&&bucket.Recent.Count==5,"ordinary clear cannot remove any warning or project record");
            app.Open("");
            app.BeginRename(key);app.UI<TextBox>("ProjectAlias").Text="结算后端";ClickProjectButton(app.UI<Button>("SaveAlias"));
            Verify(ProjectText(find(seq[0])).Contains("结算后端"),"weekly alias saved");
            var encrypted=File.ReadAllBytes(Path.Combine(dir,key+".lens"));
            Verify(!Encoding.UTF8.GetString(encrypted).Contains("结算系统"),"project name encrypted");
            string raw=Encoding.UTF8.GetString(ProtectedData.Unprotect(encrypted,null,DataProtectionScope.CurrentUser));
            Verify(!new[]{"private-session","turn-7","PRIVATE_","RAW_TRACE","1+1"}.Any(t=>raw.Contains(t)),"no raw session ids, request keys, notes or prompts on disk");
            var again=new ProjectArchive(dir);var restart=new LensApp(true,null,null,again);
            var after=again.Get(key);panel=restart.UI<StackPanel>("Panel");list=restart.UI<StackPanel>("ProjectList");
            Verify(again.Status==""&&after.Recent.Count==5&&after.Warnings.Count==2&&restart.baseline.Total==0,"restart restores encrypted projects without training on them");
            Verify(ProjectText(find(seq[1])).Contains("结算后端")&&find(olderFlag)!=null,"aliases and old alerts survive restart");
            for(int i=0;i<210;i++)restart.Queue(ProjectReport("批量任务","many","batch-"+i,500-i,1));
            restart.window.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,new Action(()=>{}));
            ClickProjectButton(restart.UI<Button>("ProjectWarnings"));
            Verify(restart.reports.Count==200&&records().Length==3,"warnings survive 200-row display limit");
            Render(restart,"weekly-history");
            ClickProjectButton(ArchiveButton(panel,seq[0].RecordKey));
            ClickProjectButton(ArchiveButton(panel,"begin-removal"));
            restart.Accept(ProjectReport("又一条异常","race","new",1,6,false,true));
            ClickProjectButton(ArchiveButton(panel,"confirm-removal"));
            Verify(again.Deleted(seq[0])&&!again.Deleted(seq[6])&&again.Flags.Count()==3,"confirmation only removes originally chosen row despite arriving callback");
            var reopen=new ProjectArchive(dir);var replay=new LensApp(true,null,null,reopen);
            replay.Accept(seq[0].Copy());replay.Accept(seq[6].Copy());
            Verify(reopen.Deleted(seq[0])&&replay.reports.Count==1&&reopen.Flags.Count()==3,"replay cannot reinsert dismissed id or duplicate warnings");
            reopen.Flush(DateTime.Now.AddDays(100));
            var past=new ProjectArchive(dir);
            Verify(past.Get(key).Recent.Count==0&&past.Get(key).Warnings.Count==1&&past.Flags.Count()==3&&past.Deleted(seq[0]),"anomalies and suppression markers do not expire after 100 days");
            var blockedPath=Path.Combine(dir,key+".lens");
            var broken=new byte[]{5,23,45};File.WriteAllBytes(blockedPath,broken);
            var brokenArchive=new ProjectArchive(dir);
            var bad=new LensApp(true,null,null,brokenArchive);bad.Accept(seq[6].Copy());
            Verify(brokenArchive.Status!=""&&!brokenArchive.RemoveConfirmed(key,seq[6].RecordKey)&&File.ReadAllBytes(blockedPath).SequenceEqual(broken),"unreadable file protected and delete failure leaves display intact");
            var unsupported=new LensApp(true);
            var unknown=Analysis.Evaluate(new Observation{Source="桌面",Thread="chat",Id="unknown",Prompt="给我讲一个故事",Answer="春天来了"});
            unsupported.Accept(unknown);
            Verify(unknown.Result.Risk<0&&unsupported.UI<TextBlock>("Verdict").Text=="未见降智"&&
                unsupported.UI<TextBlock>("Type").Text=="置信度  "+unknown.Result.Level&&unknown.Result.Reliability<15,"unverified text has limited support");
            Render(unsupported,"no-risk");
            unsupported.Accept(ProjectReport("有依据","known","answer",-1,5));
            Verify(unsupported.UI<TextBlock>("Type").Text.StartsWith("置信度")&&
                unsupported.UI<TextBlock>("Type").Text!="置信度  "+unknown.Result.Level,"objective check increases evidence, no second score");
            Console.WriteLine("PASS weekly project list, five latest replies, encrypted alert archive, scoped confirmation, replay suppression and unscored UI");
        }
    }
}
