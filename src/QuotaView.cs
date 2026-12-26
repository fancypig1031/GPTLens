using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Lens {
    internal partial class LensApp {
        readonly QuotaMonitor quotaMonitor;
        internal readonly PeerCache peerCache;
        string exclusive="";
        internal QuotaState Reviewed(QuotaState state,DateTime now){
            if(state==null)return null;
            var view=new QuotaState{At=state.At,Plan=state.Plan,Direct=state.Direct,Resets=state.Resets,
                ResetCreditExpiry=state.ResetCreditExpiry,Windows=state.Windows.Select(x=>x.Copy()).ToArray()};
            foreach(var w in view.Windows){
                var t=state.Window(w.Minutes).Trend;
                w.Trend=t.Review(peerCache.For(state.Plan,w.Minutes,now.ToUniversalTime()),exclusive);
            }
            return view;
        }
        readonly bool offline,strictLocal;
        QuotaState account,displayed,observed;
        DateTime quotaNow,nextQuotaPaint;
        bool refreshing;
        int chosenPeriod;
        string quotaNotice="";
        static string Percent(double amount){
            if(amount>0&&amount<.1)return "<0.1%";
            if(amount<100&&amount>99.9)return ">99.9%";
            return amount.ToString("0.#",CultureInfo.InvariantCulture)+"%";
        }
        static string Equivalent(double n){
            return n>=10000?(n/10000).ToString("0.#",CultureInfo.InvariantCulture)+" 万":Number(Math.Round(n));
        }
        static string TokenAmount(double n,bool weighted){
            if(n>=50000000)return (n/100000000).ToString(weighted?"0.00":n<1000000000?"0.##":"0.#",CultureInfo.InvariantCulture)+" 亿";
            return Equivalent(n);
        }
        static string PlanLabel(string code){
            switch(code){
                case "prolite":return "Pro 100";
                case "pro":return "Pro 200";
                case "promax":return "Pro 500";
                case "plus":return "Plus";
                default:return code;
            }
        }
        void QuotaDivider(){
            panel.Children.Add(new Border{Height=1,Background=ColorOf("#303C49"),Margin=new Thickness(1,3,3,7)});
        }
        void TokenRow(string name,string full,string left,string tip,bool heading=false){
            var row=new Grid{Margin=new Thickness(1,1,3,4),ToolTip=tip};
            row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(88)});
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition());
            Cell(row,0,name,heading?white:muted,false,tip);
            var a=Cell(row,1,full,heading?muted:white,!heading,tip);
            var b=Cell(row,2,left,heading?muted:white,!heading,tip);
            a.HorizontalAlignment=b.HorizontalAlignment=HorizontalAlignment.Right;
            panel.Children.Add(row);
        }


        static string Difference(double current,double reference){
            return reference<=0?"—":(100*(current/reference-1)).ToString("+0.#;-0.#;0",CultureInfo.InvariantCulture)+"%";
        }
        void SinglePoint(QuotaState data,QuotaWindow window){
            var t=window.Trend;var e=t.Estimate;
            if(paused||(quotaNow-data.At).TotalMinutes>=15)return;
            var p=e.Points.LastOrDefault();
            if(p==null)return;
            QuotaDivider();
            string tip=e.Model+" · 两次上升之间的用量 ÷ 实际增加的百分点。"+
                "\n原始为输入加输出。折算按公开费率统一缓存和输出权重。";
            TokenRow("每 1% 用量","原始 Token","折算 Token",tip,true);
            TokenRow(Edges(p)+(p.Outlier&&!e.RecentOnly?" *":""),TokenAmount(p.RawRate,false),Equivalent(p.Rate),PointTip(p));
            bool prior=t.PriorCount>=QuotaTrend.MinimumHistory&&t.Prior>0;
            TokenRow("个人历史",prior?TokenAmount(t.PriorRaw,false):"—",prior?Equivalent(t.Prior):"积累中",
                "同套餐、同模型和速度的 "+t.PriorCount+" 段历史用量先换算至每 1%，再取中位数。最新三段不计入。");
            var peers=e.Comparable(data.Plan,window.Minutes)?peerCache.For(data.Plan,window.Minutes,quotaNow.ToUniversalTime()):null;
            bool available=peers!=null&&peers.Included>0;
            string peerValue=available?Equivalent(peers.Mid):"暂无";
            if(available&&peers.Included==1&&peers.Lower!=peers.Upper&&data.Plan=="promax")
                peerValue=(peers.Lower/10000).ToString("0")+"–"+(peers.Upper/10000).ToString("0")+" 万";
            TokenRow(available?"同档 "+peers.Included+" 份":"同档参考","—",peerValue,
                "不同用户缓存比例不同，同档只比较每 1% 的折算量。\n"+
                (e.Tier==""?"本机未上报速度。":"")+"同档样本可查看来源和日期。");
            if(prior||available){
                string comparison=(prior?"较历史 "+Difference(p.Rate,t.Prior):"")+
                    (prior&&available?"  ·  ":"")+(available?"较同档 "+Difference(p.Rate,peers.Mid):"");
                Field("本次对比",comparison,white,"本段每 1% 的折算量除以对应参考值，减 1。正值表示能处理的用量更多。");
            }
        }
        Grid pointRow;
        Button openPoints;
        TextBlock pointNote;
        void PointButton(QuotaWindow focus){
            var est=focus.Trend.Estimate;
            if(pointRow==null){
                pointRow=new Grid{Margin=new Thickness(0,1,0,1)};
                pointRow.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
                pointRow.ColumnDefinitions.Add(new ColumnDefinition());
                openPoints=ActionButton("",()=>Open("points"),pointRow);
                pointNote=Cell(pointRow,1,"",muted,false,"查看各段用量换算、整期推算和本机累计记录。");
                pointNote.HorizontalAlignment=HorizontalAlignment.Right;
            }
            panel.Children.Add(pointRow);
            bool check=focus.Trend.LowYield||focus.Trend.PeerLow;
            openPoints.Content=check?"核对 1% 用量":"每 1% 明细";
            openPoints.Foreground=check&&focus.Trend.Warning?danger:mint;
            pointNote.Text=est.RecentOnly?"按核对的 "+est.UsedPoints+" 段重估":est.Single?
                "总量估算  ·  采纳 "+est.UsedPoints+" / "+est.Points.Length+" 段":est.Points.Length+" 段完整记录";
        }
        internal void UpdateQuota(DateTime now,bool rendering){
            var local=quotaMonitor.Latest;
            if(!rendering&&observed==local&&now<nextQuotaPaint)return;
            var button=Btn("Quota");
            button.Visibility=small?Visibility.Collapsed:Visibility.Visible;
            observed=local;
            displayed=Reviewed(QuotaMonitor.Merge(local,account),now);
            quotaNow=now;
            nextQuotaPaint=now.AddMinutes(1);
            var w=displayed==null?null:displayed.Tightest(now);
            bool old=displayed!=null&&(now-displayed.At).TotalMinutes>=15;
            bool risk=displayed!=null&&displayed.Windows.Any(x=>x.Reset>now&&x.Trend.Warning);
            if(displayed!=null){
                foreach(var win in displayed.Windows)if(win.Reset>now&&win.Reset<nextQuotaPaint)nextQuotaPaint=win.Reset;
                var expiry=displayed.At.AddMinutes(15);
                if(expiry>now&&expiry<nextQuotaPaint)nextQuotaPaint=expiry;
            }
            if(w==null){
                button.Content="额度 —";
                button.ToolTip=displayed==null?"查看 ChatGPT 额度和缩水检测":"已到重置时间，点击刷新账户";
            }else{
                string prefix=old?"上次":w.Short.Length>3?"余":w.Short+"余";
                button.Content=prefix+" "+Percent(w.Left);
                button.ToolTip=w.Label+"额度剩余 "+Percent(w.Left)+"  ·  "+w.Reset.ToString("MM/dd HH:mm")+" 重置\n"+
                    "更新于 "+displayed.At.ToString("MM/dd HH:mm")+"  ·  "+(risk?"疑似缩水":"点击查看缩水检测");
            }
            bool alert=w!=null&&(w.Left<=15||risk);
            button.Foreground=w==null||paused||old?muted:alert?danger:mint;
            button.Background=paused||old||w==null?ColorOf("#243141"):alert?selectedAlert:selectedProject;
            if(!rendering&&!small&&(pane=="quota"||QuotaSubpage))DrawPanel();
        }
        void ReadAccountQuota(){
            if(refreshing||offline||paused)return;
            refreshing=true;quotaNotice="";DrawPanel();
            Worker(()=>{
                string notice;
                var value=QuotaReader.Read(out notice);
                if(window.Dispatcher.HasShutdownStarted)return;
                window.Dispatcher.BeginInvoke(new Action(()=>{
                    refreshing=false;
                    if(!paused){
                        if(value!=null){account=value;quotaMonitor.RememberDebit(value);}
                        quotaNotice=notice;
                    }
                    Render();
                }));
            });
        }
        void Bar(QuotaWindow w,bool old){
            bool expired=w.Reset<=quotaNow;
            var brush=old||expired?muted:w.Left<=15?danger:mint;
            string title=w.Label+"额度";
            Field(title,expired?"等待更新":w.Left==0?"已用完": "剩余 "+Percent(w.Left),brush);
            if(expired){
                Line(w.Reset.ToString("MM/dd HH:mm")+" 已到重置时间，等待新数据",muted,12);
                return;
            }
            var track=new Grid{Margin=new Thickness(1,2,3,4),Height=6,ToolTip=title+"已用 "+Percent(w.Used)};
            panel.Children.Add(track);
            track.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(w.Left,GridUnitType.Star)});
            track.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(w.Used,GridUnitType.Star)});
            var baseBar=new Border{Background=dim,CornerRadius=new CornerRadius(3)};
            Grid.SetColumnSpan(baseBar,2);
            track.Children.Add(baseBar);
            if(w.Left>0)track.Children.Add(new Border{CornerRadius=new CornerRadius(3),Background=brush});
            var time=new Grid{Margin=new Thickness(1,1,3,9)};
            time.ColumnDefinitions.Add(new ColumnDefinition());
            time.ColumnDefinitions.Add(new ColumnDefinition());
            Cell(time,0,"已用 "+Percent(w.Used),muted,false);
            var right=Cell(time,1,w.Reset.ToString("MM/dd HH:mm")+" 重置",muted,false,w.Reset.ToString("yyyy-MM-dd HH:mm:ss")+"  本机时间");
            right.HorizontalAlignment=HorizontalAlignment.Right;
            panel.Children.Add(time);
        }
        void PeriodSelector(QuotaState state,QuotaWindow focus,bool old){
            var list=new Grid{Margin=new Thickness(0,0,0,5)};
            int col=0;
            foreach(var w in state.Windows.OrderBy(x=>x.Minutes)){
                list.ColumnDefinitions.Add(new ColumnDefinition());
                bool expired=w.Reset<=quotaNow,active=w==focus;
                var tint=expired||old?muted:w.Left<=15||w.Trend.Warning?danger:mint;
                var content=new StackPanel();
                var top=new Grid();
                top.ColumnDefinitions.Add(new ColumnDefinition());
                top.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
                Cell(top,0,w.Minutes==10080?"周额度":w.Label,active?white:muted,false);
                Cell(top,1,expired?"待更新":w.Left==0?"已用完":"剩余 "+Percent(w.Left),tint,true);
                content.Children.Add(top);
                var bar=new Grid{Height=4,Margin=new Thickness(0,5,0,4)};
                bar.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(w.Left,GridUnitType.Star)});
                bar.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(w.Used,GridUnitType.Star)});
                var track=new Border{Background=dim,CornerRadius=new CornerRadius(2)};Grid.SetColumnSpan(track,2);
                bar.Children.Add(track);
                if(!expired&&w.Left>0)bar.Children.Add(new Border{Background=tint,CornerRadius=new CornerRadius(2)});
                content.Children.Add(bar);
                content.Children.Add(new TextBlock{Text=expired?"已到重置时间":w.Reset.ToString("MM/dd HH:mm")+" 重置",
                    FontSize=11.5,Foreground=muted});
                var btn=new Button{Content=content,HorizontalContentAlignment=HorizontalAlignment.Stretch,
                    Padding=new Thickness(9,7,9,7),Margin=new Thickness(col==0?0:3,0,col==0?3:1,0),
                    Background=active?(tint==danger?selectedAlert:selectedProject):ColorOf("#202B38"),
                    Tag=w.Minutes,IsEnabled=!expired,ToolTip=w.Label+"额度已用 "+Percent(w.Used)+"。点此查看该周期的估算和缩水检测。"};
                int minutes=w.Minutes;
                btn.Click+=delegate{chosenPeriod=minutes;DrawPanel();};
                Grid.SetColumn(btn,col++);list.Children.Add(btn);
            }
            panel.Children.Add(list);
        }
        void DrawQuota(){
            var refreshButton=Btn("RefreshQuota");
            refreshButton.IsEnabled=!strictLocal&&!paused&&!refreshing;
            if(strictLocal)refreshButton.ToolTip="纯本地模式仅读取已有额度日志";
            refreshButton.Content=strictLocal?"仅读日志":paused?"已暂停":refreshing?"刷新中…":"刷新账户";
            refreshButton.Foreground=strictLocal||paused||refreshing?muted:mint;
            var data=displayed;
            if(data==null){
                Line("等待读取额度",white,14);
                Line("随 Codex 自动更新，也可点击「刷新账户」。");
                if(quotaNotice!="")Line(quotaNotice,danger,12);
                return;
            }
            bool old=(quotaNow-data.At).TotalMinutes>=15;
            var focus=ActiveWindow();
            if(data.Windows.Length>1)PeriodSelector(data,focus,old);
            else{chosenPeriod=0;Bar(data.Windows[0],old);}
            if(focus!=null){
                SinglePoint(data,focus);
                QuotaDivider();
                var t=focus.Trend;
                var name=data.Windows.Length>1?(focus.Minutes==10080?"本周趋势":focus.Label+"趋势"):"缩水检测";
                string status=t.Status;
                if(focus.Left==0)status="已用完，无法判断";
                else if(old||paused)status="等待更新";
                Field(name,status,old||paused||focus.Left==0?muted:t.Warning?danger:t.Ready&&!t.Gap&&!t.LowYield&&!t.PeerLow&&!t.BelowReference&&!t.Unstable&&!t.Estimate.Wide?mint:muted);
                if(old||paused)Line(paused?"监测暂停，显示上次读数。":"上次读数已超过 15 分钟，点击刷新账户。",muted,12);
                else if(focus.Left==0)Line("本期余额耗尽，不能据此认定上限缩水。",muted,12);
                else if(t.Gap)Line("有消耗未匹配本机记录，只更新余额。",muted,12);
                else if(t.Warning)Line(t.Joint?"本机和同期同档用量均下降。":"已核对这段仅使用本机 Codex，可在明细中撤销。",muted,11.5);
                else if(t.LowYield||t.PeerLow)
                    Line("近 3 段连续偏低，点明细核对是否有共享用量。",muted,11.5);
                else if(t.Estimate.Points.Length==0)
                    Line("等待额度再次变化，按实际扣量折算至每 1%。",muted,12);
                if(!old&&!paused)PointButton(focus);
            }
            if(account!=null&&account.Resets>0&&(quotaNow-account.At).TotalMinutes<15&&
                data.Plan==account.Plan&&data.Windows.All(w=>w.SamePeriod(account.Window(w.Minutes)))&&
                (account.ResetCreditExpiry==DateTime.MinValue||account.ResetCreditExpiry>quotaNow)){
                string valid=account.ResetCreditExpiry==DateTime.MinValue?"":"  ·  "+account.ResetCreditExpiry.ToString("MM/dd HH:mm")+" 前";
                Line("可用重置 "+account.Resets+" 次"+valid,white,12);
            }
            if(quotaNotice!="")Line(quotaNotice,danger,12);
            var source=data.Direct?"账户查询":"Codex 日志";
            Line((data.Plan==""?"":PlanLabel(data.Plan)+"  ·  ")+source+"  "+data.At.ToString("HH:mm")+"  ·  同档为参考",muted,11.5)
                .ToolTip="当前 Codex 账户的额度。仅支持共享额度且登录同一账户时，才与 ChatGPT 共用。";
        }
    }
}
