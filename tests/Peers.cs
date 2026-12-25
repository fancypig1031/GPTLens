using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
namespace Lens {
    partial class Tests {
        static void PeerSmoke(){
            DateTime now=DateTime.UtcNow;
            using(var stop=new CancellationTokenSource(TimeSpan.FromSeconds(65))){
                var fetched=PeerFetch.Run(now,stop.Token);
                Console.WriteLine("Public GitHub · "+fetched.Requests+" requests / "+fetched.Documents+" documents / "+fetched.Found.Count+" matched, incomplete="+fetched.Incomplete);
                var path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"public-smoke.json");
                var store=new PeerCache(path,now);
                store.Finish(fetched,now);
                var read=new PeerCache(path,now);
                if(read.StorageError||read.Saved.Length!=store.Saved.Length)throw new Exception("Cache round trip failed");
                foreach(var row in fetched.Found)
                    Console.WriteLine(row.Plan+" "+row.Minutes+" "+row.Source+" "+row.Comment+" "+row.Day.ToString("yyyy-MM-dd")+" "+row.Span+"% "+row.Value.ToString("0"));
                foreach(string plan in new[]{"prolite","pro","promax","plus"})foreach(int period in new[]{10080,300}){
                    var report=read.For(plan,period,now);
                    if(report!=null)Console.WriteLine(plan+" "+period+" unique="+report.Rows.Length+" median="+report.Mid.ToString("0")+" strict="+report.FreshCount);
                }
            }
        }

        static void PeerTests(){
            var now=new DateTime(2026,12,25,12,0,0,DateTimeKind.Utc);
            const string vertical="Pro $100. GPT-6.3 Astra. Standard speed. Only used Codex.\n"+
                "| At 50% weekly usage | Earlier | 2026-12-24 |\n|---|---|---|\n"+
                "| Uncached input | 8,317,998 | 8,462,840 |\n| Cached input | 967,980,416 | 281,195,086 |\n"+
                "| Output, including reasoning | 1,684,416 | 1,305,999 |\n| Reasoning output | 100 | 100 |";
            Func<string,PeerSample> parse=body=>PeerParser.Parse(body,"Demo-User",23,0,now,now);
            var a=parse(vertical);
            Verify(a!=null&&a.Strict&&a.Author!="Demo-User"&&a.Day==now.Date.AddDays(-1)&&Math.Abs(a.Value-581051.786)<.1,
                "parse one after column with separated cache and output");
            const string prompt="GPT-6.3 Astra $100 Pro plan\n| Metric | old | today | Change |\n|---|---|---|---|\n"+
                "| Uncached input tokens per prompt | 55,892 | 188,990 | 3.38x |\n| Cached input tokens per prompt | 6.90M | 27.81M | 4.03x |\n"+
                "| Output tokens per prompt | 8,062 | 25,308 | 3.14x |\n| Weekly allowance consumption per prompt | 0.301 pp | 1.208 pp | 4.01x |";
            var b=parse(prompt);
            Verify(b!=null&&b.Method=="prompt"&&Math.Abs(b.Value-1412276.490066)<.1&&!b.Strict,"ignore change and do not equate averages with controlled measurements");
            const string horizontal="GPT-6.3 Astra Pro $200 Standard speed. No other activity.\n"+
                "| Date | Uncached input | Cached input | Output | Reported weekly % |\n|---|---|---|---|---|\n"+
                "| 2026-12-22 | 1,200,000 | 200,000,000 | 600,000 | 5% |";
            var c=parse(horizontal);
            Verify(c!=null&&c.Plan=="pro"&&c.Value==2840000&&c.Strict,"horizontal totals are monthly-plan independent");
            const string list="ChatGPT Plus GPT-6.3 Astra\n- Approximately 10.02 million cached input tokens.\n- Approximately 144,374 uncached input tokens.\n"+
                "- Approximately 24,929 output tokens.\n- Five-hour allowance consumption increased from 23% to 55% within 18 minutes.";
            var plus=parse(list);
            Verify(plus!=null&&plus.Plan=="plus"&&plus.Minutes==300&&Math.Abs(plus.Value-24063.09375)<.01,"parse a Plus short-window report without substituting a week");
            foreach(string bad in new[]{vertical.Replace("50%","0%"),vertical.Replace("50%","101%"),vertical.Replace("50%","0.08%"),
                vertical.Replace("281,195,086","NaN"),vertical.Replace("281,195,086","1,00"),vertical.Replace("281,195,086","-1"),
                vertical.Replace("Standard speed","Fast mode enabled"),vertical.Replace("6.3","6.2"),vertical.Replace("weekly","daily"),
                vertical.Replace("Pro $100","Pro"),vertical+" Pro $500",vertical.Replace("Only used Codex","mixed models"),
                vertical.Replace("2026-12-24","2026-10-01"),vertical+"\n\n"+vertical,prompt.Replace("1.208 pp","1.208"),
                prompt.Replace("Uncached input tokens per prompt","Uncached input tokens"),horizontal.Replace("5%","0.1%"),list.Replace("23%","91%"),
                "hello\n"+new string('q',65536)})Verify(parse(bad)==null,"reject ambiguous or incomplete public measurements");
            Verify(PeerParser.Parse(vertical,"[bot]",17,0,now,now)==null&&PeerParser.Parse(vertical,"user",0,0,now,now)==null&&
                PeerParser.Parse(vertical,"user",42,0,now.AddDays(2),now)==null,"source and publication guards");
            var dupe=PeerParser.Parse(vertical,"other",123,0,now,now);
            Verify(PeerReport.Build(new[]{a,dupe},"prolite",10080,now).Rows.Length==1,"identical repost not independent");
            Verify(PeerReport.Build(new[]{a,b},"prolite",10080,now).Rows.Length==1,"different measurements by one author get one vote");
            Verify(PeerReport.Build(new[]{a},"pro",10080,now)==null&&PeerReport.Build(new[]{a},"prolite",300,now)==null&&
                PeerReport.Build(new[]{a},"prolite",10080,now.AddDays(46))==null,"tier, window and age separation");
            PeerRoundTrip(now,vertical);
            StepChecks(now);
        }

        static void PeerRoundTrip(DateTime now,string body){
            var serialize=new System.Web.Script.Serialization.JavaScriptSerializer();
            var sample=new {number=23,url="https://api.github.com/repos/openai/codex/issues/23",
                repository_url="https://api.github.com/repos/openai/codex",comments=1,user=new{login="demo",type="User"},
                body=body,created_at=now.ToString("o")};
            var response=serialize.Serialize(new {total_count=1,incomplete_results=false,items=new[]{sample}});
            var comment=serialize.Serialize(new[]{new {id=9876543210L,issue_url=sample.url,user=new{login="different",type="User"},
                body=body.Replace("50%","40%"),created_at=now.ToString("o")}});
            var result=PeerFetch.Run(now,CancellationToken.None,(url,stop)=>{
                Verify(url.StartsWith("https://api.github.com/")&&!url.Contains("demo")&&!url.Contains("prolite"),
                    "anonymous uniform public request");
                return url.Contains("/comments?")?comment:response;
            });
            Verify(!result.Incomplete&&result.Found.Count==2&&result.Requests==4&&result.Found[1].Comment==9876543210L,
                "discover comments using issue search, no stored endpoints");
            var partial=PeerFetch.Run(now,CancellationToken.None,(url,stop)=>url.Contains("/comments?")?"{}":response);
            Verify(partial.Incomplete&&partial.Found.Count==1,"preserve valid measurements after partial failure");
            var redirect=PeerFetch.Run(now,CancellationToken.None,(url,stop)=>url.Contains("/comments?")?"[]":
                response.Replace("openai/codex","other/project"));
            Verify(redirect.Found.Count==0&&redirect.Requests==3,"unrelated repository cannot supply URLs or measurements");
            var preflight=PeerFetch.Run(now,CancellationToken.None,(url,stop)=>url.EndsWith("/rate_limit")?
                serialize.Serialize(new{resources=new{core=new{remaining=0,reset=Epoch(now.AddMinutes(15))}}}):response);
            Verify(preflight.Requests==2&&preflight.Retry==now.AddMinutes(15).AddSeconds(30)&&preflight.Incomplete&&preflight.Found.Count==1,
                "rate limit preflight defers comments but keeps the independent public search");
            bool rejected=false;
            try{PeerFetch.Run(now,CancellationToken.None,(url,stop)=>"[]");}catch(InvalidDataException){rejected=true;}
            Verify(rejected,"bad search response rejected");
            var cts=new CancellationTokenSource();cts.Cancel();bool cancelled=false;
            try{PeerFetch.Run(now,cts.Token,(url,stop)=>{throw new Exception("network after pause");});}
            catch(OperationCanceledException){cancelled=true;}finally{cts.Dispose();}
            Verify(cancelled,"pause before any request");
            string file=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"sample-fixture-"+Guid.NewGuid().ToString("N")+".json");
            try{
                var cache=new PeerCache(file,now);
                Verify(cache.Due(now,false),"first background check");
                var retry=PeerFetch.NextAllowed("600",Epoch(now.AddMinutes(30)).ToString(),now);
                Verify(retry==now.AddMinutes(30).AddSeconds(30),"respect the later reported rate limit");
                cache.Finish(new PeerFetch{Failed=true,Incomplete=true,Retry=retry},now);
                var limited=new PeerCache(file,now);
                Verify(!limited.Due(now.AddMinutes(25),true)&&!limited.Due(now.AddMinutes(30),false)&&
                    limited.Due(retry,false),"no retry before server reset, resume after restart");
                cache.Finish(result,now);
                var contents=File.ReadAllText(file);
                Verify(!contents.Contains("demo")&&!contents.Contains("different")&&!contents.Contains("Uncached")&&!contents.Contains("github.com"),"only numerical cache and digests");
                var restored=new PeerCache(file,now);
                Verify(!restored.StorageError&&restored.LastSuccess==now&&restored.Saved.Length==2&&
                    restored.Saved.Any(x=>x.Comment==9876543210L&&x.Strict),"recover UTC schedule and sanitized cache after restart");
                Verify(!restored.Due(now,false)&&!restored.Due(now,true)&&restored.Due(now.AddMinutes(1),true)&&
                    !restored.Due(now.AddHours(23),false)&&restored.Due(now.AddHours(24),false),"automatic interval and manual cooldown");
                restored.Finish(result,now.AddDays(1));
                Verify(restored.Saved.Length==2&&restored.Saved.All(x=>x.Day==now.Date.AddDays(-1)),"refresh never duplicates or ages a report forward");
                restored.Finish(null,now.AddDays(2));
                var failed=new PeerCache(file,now.AddDays(2));
                Verify(failed.Failed&&failed.LastSuccess==now.AddDays(1)&&failed.Saved.Length==2&&
                    !failed.Due(now.AddDays(2).AddHours(1),false)&&failed.Due(now.AddDays(2).AddHours(2),false),"offline fallback and retry");
                failed.Disabled=true;failed.Save();
                var disabled=new PeerCache(file,now.AddDays(3));
                Verify(disabled.Disabled&&!disabled.Due(now.AddDays(3),false)&&disabled.Due(now.AddDays(3),true),"remember opt-out");
                disabled.Finish(new PeerFetch(),now.AddDays(50));
                Verify(disabled.Saved.Length==0,"evict expired data");
                File.WriteAllText(file,"{bad");
                var broken=new PeerCache(file,now);
                Verify(broken.StorageError&&broken.Disabled&&broken.Saved.Length==0,"damaged cache does not silently re-enable network");
            }finally{if(File.Exists(file))File.Delete(file);}
        }

        static void StepChecks(DateTime now){
            var stable=Series(Enumerable.Repeat(1000,7).ToArray());
            var estimate=Trend(stable).Estimate;
            Verify(estimate.Points.Length==14&&estimate.UsedPoints==14&&estimate.Points.First().End==2&&estimate.Points.Last().End==15&&
                estimate.Points.All(p=>p.Calls==5&&p.Raw==5000&&p.Work==5000&&!p.Outlier),"each actual edge contributes work once across three concurrent projects");
            Verify(estimate.RecordedRaw==76000&&estimate.RecordedCalls==76&&estimate.RecordedEquivalent==76000,
                "on-device sum includes partial head once, no duplicate receipts");
            var changed=Series(new[]{1000,1000,1000,1000,500,500,500});
            var t=Trend(changed);
            Verify(t.Estimate.Single&&t.Estimate.UsedPoints==8&&t.Estimate.Points.Length==14&&t.Estimate.Points.Last().Outlier&&
                t.Estimate.RawTotal==500000&&t.LowYield&&!t.Warning,"concurrent shared consumption cannot halve estimate or trigger red by itself");
            Verify(t.Review(null,t.ReviewId).Warning&&!t.Review(null,"previous").Warning&&!t.Warning,"per-span opt-in review, no worker mutation");
            var revised=t.Review(null,t.ReviewId).Estimate;
            Verify(revised.RecentOnly&&revised.UsedPoints==3&&revised.RawTotal==250000&&t.Estimate.RawTotal==500000,
                "corroborated change updates the projection while retaining the original");
            var refresh=QuotaState.Parse(Meter(changed.Latest.Windows[0].Reset,16),DateTime.Now.AddSeconds(1));
            var updated=QuotaMonitor.Merge(changed.Latest,refresh).Windows[0];
            Verify(updated.Trend.Gap&&!updated.Trend.Ready&&!updated.Trend.Review(null,t.ReviewId).Warning&&
                updated.Trend.Estimate.Remaining(updated.Left,false)==420000,"unpaired direct 1% consumption changes balance only");
            var first=stable.Latest;
            stable.Observe("no-activity",DateTime.Now,Meter(first.Windows[0].Reset,16),"gpt-6.3-astra","",Usage(0),0,0);
            stable.Publish(DateTime.Now);
            var gap=Trend(stable);
            Verify(gap.Gap&&gap.Estimate.Points.Length==14&&gap.Estimate.Interrupted==1&&!gap.Ready,"no local work during 1% change");
            var interleaved=Series(Enumerable.Repeat(1000,7).ToArray());
            var edge=interleaved.Latest.Windows[0];var at=DateTime.Now;
            var mobile=QuotaState.Parse(Meter(edge.Reset,16),at);
            mobile.Direct=true;
            interleaved.RememberDebit(mobile);interleaved.RememberDebit(mobile);
            interleaved.Observe("return",at.AddSeconds(1),Meter(edge.Reset,16),"gpt-6.3-astra","",Usage(321),321,0);
            interleaved.Publish(at.AddSeconds(1));
            Verify(Trend(interleaved).Gap&&Trend(interleaved).Estimate.Points.Length==14&&
                Trend(interleaved).Estimate.RecordedRaw==76321&&interleaved.Count==154,
                "an independent account debit is not reassigned to the first returning client request");
            interleaved.Observe("return",at.AddSeconds(2),Meter(edge.Reset,17),"gpt-6.3-astra","",Usage(321),642,321);
            interleaved.Observe("return",at.AddSeconds(3),Meter(edge.Reset,18),"gpt-6.3-astra","",Usage(5000),5642,642);
            interleaved.Publish(at.AddSeconds(3));
            Verify(!Trend(interleaved).Gap&&Trend(interleaved).Estimate.Points.Length==15&&
                Trend(interleaved).Estimate.Points.Last().Raw==5000,"re-anchor automatically after external use");
            var jump=Trend(Series(Enumerable.Repeat(1000,8).ToArray(),(i,x)=>{
                if(i>=75)x.Obj("primary")["used_percent"]=i/5+20;
            }));
            Verify(!jump.Warning&&jump.Estimate.Points.Count(p=>p.Span>1)==1&&jump.Estimate.Points.First(p=>p.Span>1).Outlier&&jump.Estimate.EquivalentTotal==500000,
                "one anomalous large debit is quarantined, never expanded into many incidents");
            var mix=Trend(Series(new[]{1000,1000,1000,1000,500,500,500},null,false,68));
            Verify(!mix.Ready&&mix.Estimate.Points.All(p=>p.Model=="gpt-6.2-astra"&&p.End>14),"mixed grid has no cross-model carryover");
            var meter=new StepMeter();var step=DateTime.Now;
            for(int i=0;i<8;i++){
                var point=new QuotaPoint{State=new QuotaState{At=step.AddSeconds(i)},Work=50,Raw=50,Model="gpt-6.3-astra",Tier=""};
                meter.Add(point,.5*i,true,1);
            }
            Verify(meter.Points.Count==7&&meter.Points.All(x=>x.Work==50&&x.Rate==100&&x.Span==.5),"one normalized observation per fractional change");
            foreach(int window in new[]{300,10080}){
                var variable=new QuotaMonitor();
                var reset=DateTime.Now.AddHours(window==300?2:72);
                double used=0;long total=0;int i=0;
                foreach(var change in new[]{0d,2,.5,1.5,5,.25,3,2,4,.75,3}){
                    used+=change;
                    int value=change==0?1000:(int)Math.Round(change*200000);
                    var time=DateTime.Now.AddSeconds(i-15);
                    variable.Observe("shared",time,Meter(reset,used,"plus",window),"gpt-6.3-astra","standard",
                        Usage(value),total+value,total);total+=value;i++;
                }
                variable.Publish(DateTime.Now);
                var normalized=Trend(variable);var stats=normalized.Estimate;
                Verify(stats.Points.Length==9&&stats.Points.All(x=>x.Rate==200000&&x.RawRate==200000)&&stats.UsedPoints==9,
                    "Plus variable meter steps including fractional consumption are each one 1%-normalized vote");
                Verify(stats.Points.Last().Raw==600000&&stats.Points.Last().Span==3&&stats.RawTotal==20000000&&
                    stats.RecordedRaw==total&&normalized.Ready&&!normalized.LowYield&&normalized.Change==0,"raw ledger separate from 1% estimation and trend");
                var preview=new LensApp(true,variable);
                preview.Open("quota");Render(preview,"quota-variable-"+window);
                Verify(DetailsText(preview).Contains("20 万")&&!DetailsText(preview).Contains("60 万"),"1% rate in primary view");
                preview.Open("points");Render(preview,"quota-variable-details-"+window);
                Verify(DetailsText(preview).Contains("实耗 3%")&&DetailsText(preview).Contains("60 万")&&
                    DetailsText(preview).Contains("20 万")&&DetailsText(preview).Contains("1560 万"),"actual interval, normalized rate and remaining in drill-down");
            }
            var donors=Enumerable.Range(0,6).Select(i=>{
                double v=i<3?4900+100*i:9000+100*i;
                return new PeerSample{Issue=200+i,Author=Data.Hash("tester"+i),Plan="prolite",Minutes=10080,
                    Span=10,Method="tokens",Standard=true,Isolated=true,Day=now.Date.AddDays(i<3?-1:-8),
                    Low=v,High=v,Value=v};
            }).ToArray();
            var peers=PeerReport.Build(donors,"prolite",10080,now);
            Verify(peers.Reliable&&peers.Falling&&peers.Current==5000&&peers.FreshCount==3&&peers.OldCount==3,
                "two independent contemporaneous cohorts");
            var steady=Trend(Series(Enumerable.Repeat(1000,7).ToArray()));
            steady.Estimate.Tier="standard";
            Verify(!steady.Review(peers,"").PeerLow&&!steady.Review(peers,"").Warning,"per-percent and total factor of 100, peer evidence alone insufficient");
            Verify(!t.Review(peers,"").Warning,"unknown local speed cannot auto-trigger");
            t.Estimate.Tier="standard";
            Verify(t.Review(peers,"").Warning&&t.Review(peers,"").Joint&&!t.Warning,"authenticated local tier plus independent sustained fall");
            var sparse=PeerReport.Build(donors.Take(5),"prolite",10080,now);
            Verify(!sparse.Falling&&!t.Review(sparse,"").Warning,"two historic authors insufficient");
            var store=new PeerCache(null,now);store.Finish(new PeerFetch(),now);store.Saved=donors;
            store.Finish(null,now.AddHours(1));
            Verify(!store.For("prolite",10080,now.AddHours(1)).Falling&&!store.For("prolite",10080,now.AddHours(1)).Reliable,
                "failed refresh cannot supply positive evidence");
            var app=new LensApp(true,changed);
            app.Open("quota");
            var original=app.UI<StackPanel>("Panel").Children[0];
            app.Accept(ProjectReport("active","example","a",5,1,true));
            Verify(Object.ReferenceEquals(original,app.UI<StackPanel>("Panel").Children[0]),"unrelated events keep quota controls mounted");
            ClickProjectButton(app.UI<StackPanel>("Panel").Children.OfType<Grid>().SelectMany(x=>x.Children.OfType<Button>())
                .Single(x=>Object.Equals(x.Content,"核对 1% 用量")));
            Verify(DetailsText(app).Contains("本机已记")&&DetailsText(app).Contains("每 1% 中位"),"quota -> per-step details");
            Render(app,"quota-review");
            ClickProjectButton(app.UI<StackPanel>("Panel").Children.OfType<Button>().Single(x=>Object.Equals(x.Content,"这段只用了本机 Codex")));
            Verify(DetailsText(app).Contains("疑似缩水")&&app.UI<Button>("Quota").Foreground.ToString()=="#FFFF8087",
                "red only after a specific first-party review");
            Render(app,"quota-reviewed");
            app.Open("points");
            ClickProjectButton(app.UI<StackPanel>("Panel").Children.OfType<Button>().Single(x=>Object.Equals(x.Content,"撤销仅本机标记")));
            Verify(!DetailsText(app).Contains("疑似缩水"),"unmark immediately clears single-device evidence");
            ClickProjectButton(app.UI<Button>("Samples"));
            Verify(app.UI<TextBlock>("DrawerTitle").Text=="同档样本"&&app.UI<Button>("BackToQuota").Visibility==Visibility.Visible,"samples accessible in drawer");
            ClickProjectButton(app.UI<Button>("BackToQuota"));
            Verify(app.UI<TextBlock>("DrawerTitle").Text=="ChatGPT 额度","return to the same allowance");
        }
    }
}
