using System;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;

namespace Lens {
    internal partial class LensApp {
        CancellationTokenSource fetching;
        string lastPanel="";
        // Streaming replies may update many times a second. Keep the existing
        // controls, keyboard focus and scroll position while the view is equal.
        bool SameQuotaPanel(){
            if(pane!="samples"&&pane!="quota"){lastPanel="";return false;}
            var now=DateTime.UtcNow;
            var id=pane+"|"+chosenPeriod+"|"+paused+"|"+fetching+"|"+refreshing+"|"+quotaNotice+
                "|"+peerCache.LastTry.Ticks+"|"+peerCache.Disabled+"|"+peerCache.Due(now,true)+"|"+peerCache.StorageError+
                "|"+now.Date.Ticks;
            if(displayed!=null){
                id+="|"+displayed.Plan+"|"+displayed.Direct+"|"+displayed.Resets;
                if(pane=="quota")id+="|"+displayed.At.ToString("yyyyMMddHHmm")+"|"+(int)(quotaNow-displayed.At).TotalMinutes+
                    "|"+(account==null?0:account.At.Ticks)+"|"+exclusive;
                foreach(var w in displayed.Windows){
                    id+="|"+w.Minutes+"|"+(w.Reset>quotaNow);
                    if(pane=="quota"){
                        var t=w.Trend;var e=t.Estimate;
                        id+="|"+w.Used+"|"+w.Reset.ToString("yyyyMMddHHmm")+"|"+t.Status+"|"+t.ReviewId+
                            "|"+e.Model+"|"+e.Tier+"|"+e.Points.Length+"|"+e.UsedPoints+"|"+t.Prior+"|"+t.PriorRaw;
                    }
                }
            }
            if(id==lastPanel)return true;
            lastPanel=id;return false;
        }
        bool QuotaSubpage {get{return pane=="samples"||pane=="points";}}
        QuotaWindow ActiveWindow(){
            if(displayed==null)return null;
            return displayed.Windows.FirstOrDefault(w=>w.Minutes==chosenPeriod&&w.Reset>quotaNow)??displayed.Focus(quotaNow);
        }
        void CancelPeers(){
            if(fetching!=null)fetching.Cancel();
        }
        void CheckPeers(bool manual){
            if(offline||paused||fetching!=null||!peerCache.Due(DateTime.UtcNow,manual))return;
            var stop=fetching=new CancellationTokenSource(TimeSpan.FromSeconds(65));
            if(pane=="samples"&&!small)DrawPanel();
            Worker(()=>{
                PeerFetch result=null;
                try{result=PeerFetch.Run(DateTime.UtcNow,stop.Token);}catch(Exception){}
                if(window.Dispatcher.HasShutdownStarted){stop.Dispose();return;}
                window.Dispatcher.BeginInvoke(new Action(()=>{
                    if(fetching==stop)fetching=null;
                    if(!paused&&(!peerCache.Disabled||manual))peerCache.Finish(result,DateTime.UtcNow);
                    stop.Dispose();
                    if(window.IsVisible)Render();else redrawOnShow=true;
                }));
            });
        }
        static string When(DateTime time){
            return time==DateTime.MinValue?"尚未成功":time.ToLocalTime().ToString("MM/dd HH:mm");
        }
        void DrawPeers(){
            var focus=ActiveWindow();var now=quotaNow.ToUniversalTime();
            var actions=new StackPanel{Orientation=Orientation.Horizontal};
            panel.Children.Add(actions);
            var refreshPeer=ActionButton(fetching!=null?"检查中…":"刷新样本",()=>CheckPeers(true),actions);
            refreshPeer.IsEnabled=!strictLocal&&!paused&&fetching==null&&peerCache.Due(DateTime.UtcNow,true);
            refreshPeer.ToolTip="匿名查询 GitHub 公开帖子，手动检查间隔 1 分钟";
            var toggle=ActionButton(strictLocal?"纯本地":peerCache.Disabled?"自动更新  关":"每天更新  开",()=>{
                peerCache.Disabled=!peerCache.Disabled;
                if(peerCache.Disabled)CancelPeers();
                peerCache.Save();Render();
            },actions);
            toggle.IsEnabled=!strictLocal;
            toggle.Foreground=peerCache.Disabled||strictLocal?muted:mint;
            toggle.ToolTip="GPT Lens 运行期间每天自动检查一次。不会上传本机数据。";
            string state=strictLocal?"纯本地 · 使用缓存":paused?"暂停":fetching!=null?"正在检查":peerCache.Retry>DateTime.UtcNow?
                "限流至 "+peerCache.Retry.ToLocalTime().ToString("HH:mm"):peerCache.Failed?"检查失败，沿用缓存":
                peerCache.Partial?"部分更新":peerCache.LastSuccess==DateTime.MinValue?"尚未联网":"扫描 "+peerCache.Checked+" 条";
            Line("上次同步 "+When(peerCache.LastSuccess)+"  ·  "+state,muted,11.5)
                .ToolTip="上次尝试 "+When(peerCache.LastTry)+"。失败后 2 小时重试，部分更新后 6 小时重试。";
            if(peerCache.StorageError)Line("未能读写缓存，请检查本机文件。",danger,12);
            QuotaDivider();
            if(focus==null){Line("读到账户套餐后，将显示对应的同档记录。");return;}
            var peers=peerCache.For(displayed.Plan,focus.Minutes,now);
            if(peers==null){Line("暂无该套餐和周期的近期记录。");return;}
            string period=focus.Minutes==10080?"周额度":focus.Label;
            Field(PlanLabel(displayed.Plan),period+"  ·  GPT-6.3 Astra");
            if(peers.Included>0){
                string text=peers.Included==1&&peers.Lower!=peers.Upper?
                    Equivalent(peers.Lower)+" – "+Equivalent(peers.Upper):Equivalent(peers.Mid);
                Field("每 1% 折算",text);
            }
            Line("近期 "+peers.Included+" 份  ·  历史 "+(peers.Rows.Length-peers.Included)+" 份  ·  "+
                (peers.Falling?"同期样本走低":peers.Reliable&&peers.OldCount>=3?"可比较两期":"同期对照不足"),muted,11.5)
                .ToolTip="按来源和用量去重。报警对照须注明日期、标准速度、单端使用及用量，近 7 天与此前 14 天各至少 3 份。";
            TokenRow("记录日期","来源","每 1% 折算","无精确测量日期时显示发帖日期。悬停查看条件。",true);
            foreach(var s in peers.Rows){
                bool old=s.Historical||s.Day<now.Date.AddDays(-20);
                string when=s.Seed=="Reddit"?"12 月":s.Day.ToString("MM/dd");
                string tip=s.Url+"\n"+(s.Aggregate?"多账户范围":s.Method=="prompt"?"单次提问平均消耗 "+Percent(s.Span):
                    "采样用量 "+s.Span.ToString("0.###",CultureInfo.InvariantCulture)+"%")+"。"+
                    (s.Isolated?"自报无其他用量。":"无法排除共享用量。")+(s.Standard?"标准速度。":"速度未核实。");
                if(old)tip+="\n仅作历史参考。";
                if(s.Low!=s.High)tip+="\n每 1% 范围 "+Equivalent(s.Low)+" – "+Equivalent(s.High);
                TokenRow(when+(old?"  历史":""),s.Source,s.Aggregate&&s.Plan=="promax"?(s.Low/1e4).ToString("0")+"–"+(s.High/1e4).ToString("0")+" 万":Equivalent(s.Value),tip);
            }
            QuotaDivider();
            Line("公开自报仅供参考。未注明实测日时用发帖日。",muted,11.5);
            Line("仅查询 GitHub 公开讨论，不上传个人用量。",muted,11.5);
        }

        static string PointTip(QuotaStep p){
            return p.From.ToString("MM/dd HH:mm:ss")+" → "+p.To.ToString("MM/dd HH:mm:ss")+"  ·  "+p.Calls+" 次\n"+
                "实际消耗 "+Charge(p.Span)+"% · 每 1% 按实际用量 ÷ "+Charge(p.Span)+" 换算\n"+
                "未缓存输入 "+Number(p.Input-p.Cache)+"  ·  缓存 "+Number(p.Cache)+"\n输出 "+Number(p.Raw-p.Input)+
                "  ·  合计 "+Number(p.Raw)+(p.Outlier?"\n偏离原参考值。":"");
        }
        static string Charge(double n){return n.ToString("0.######",CultureInfo.InvariantCulture);}
        static string Edges(QuotaStep p){
            var range=Charge(p.Start)+"→"+Charge(p.End)+"%";
            return range.Length>10?"Δ"+Charge(p.Span)+"%":range;
        }
        void DrawPoints(){
            var w=ActiveWindow();
            if(w==null){Line("等待本期额度。");return;}
            var t=w.Trend;var e=t.Estimate;
            Field(w.Label+"额度",PlanLabel(displayed.Plan)+"  ·  "+e.Model);
            bool stale=paused||w.Left<=0||(quotaNow-displayed.At).TotalMinutes>=15;
            if(stale)Line("以下是上次记录，回到额度页可刷新。",muted,12);
            if(t.Gap)Line("账户有未匹配的消耗，已跳过，无法区分手机或其他来源。",muted,12);
            if(t.Ready){
                string compare=t.Change.ToString("+0.#;-0.#;0",CultureInfo.InvariantCulture)+"%";
                Field("近期趋势","近 3 段较历史  "+compare,t.Warning&&!stale?danger:white);
                Pair("近 3 段",Equivalent(t.Current),"历史 "+t.PriorCount+" 段",Equivalent(t.Prior));
            }
            if(!stale&&!t.Gap&&(t.LowYield||t.PeerLow)){
                var id=t.ReviewId;
                if(t.Joint)Line("同期同档和本机的折算量都下降，仍不能确定上限变化。",muted,12);
                else{
                    Line("核对时段  "+t.RecentFrom.ToString("MM/dd HH:mm")+" 至 "+t.RecentTo.ToString("MM/dd HH:mm"),white,12);
                    bool confirmed=exclusive==id;
                    Line(confirmed?"你已标记这段仅使用本机 Codex。":"若还用过手机、网页或其他设备，请保留待核对。",muted,11.5);
                    ActionButton(confirmed?"撤销仅本机标记":"这段只用了本机 Codex",()=>{
                        if(!paused&&ActiveWindow()!=null&&ActiveWindow().Trend.ReviewId==id){
                            exclusive=confirmed?"":id;Open("quota");
                        }
                    }).ToolTip="仅对上面这段已完成的记录有效，不会发送请求或消耗额度。";
                }
            }
            if(e.Points.Length==0){
                Line("按实际扣量换算至每 1%。等待额度再次变化，长时间中断或混用型号的区间会跳过。",muted,12);
                return;
            }
            QuotaDivider();
            var latest=e.Points.Last();
            TokenRow("Token","原始","折算","原始为输入加输出。折算按公开费率统一缓存和输出权重。",true);
            TokenRow("实耗 "+Charge(latest.Span)+"%",TokenAmount(latest.Raw,false),TokenAmount(latest.Work,true),PointTip(latest));
            TokenRow("每 1% 换算",TokenAmount(latest.RawRate,false),Equivalent(latest.Rate),PointTip(latest));
            TokenRow("本段外推",TokenAmount(latest.RawRate*100,false),TokenAmount(latest.Rate*100,true),"每 1% 换算量 × 100。单段可能混入其他端的消耗。");
            if(e.Single){
                TokenRow("每 1% 中位",TokenAmount(e.PerPoint,false),TokenAmount(e.EquivalentPoint,true),"每段除以实际增加的百分点，再分别取中位数。");
                TokenRow("整期估算",TokenAmount(e.RawTotal,false),TokenAmount(e.EquivalentTotal,true),"每 1% 中位数 × 100");
                if(!stale)TokenRow("剩余可用",TokenAmount(e.Remaining(w.Left,false),false),TokenAmount(e.Remaining(w.Left,true),true),
                    "整期估算 × 账户当前剩余 "+Percent(w.Left)+"。仅按相同的本机用法估计。");
                TokenRow("本机已记",TokenAmount(e.RecordedRaw,false),TokenAmount(e.RecordedEquivalent,true),
                    e.RecordedCalls+" 次本机调用，含不完整的刻度。只合计相同模型与速度档位。");
                Line("本机折算占估值 "+Percent(100*e.RecordedEquivalent/e.EquivalentTotal)+"  ·  账户已用 "+Percent(w.Used),
                    muted,11.5).ToolTip="两者差值可能来自共享用量、刻度舍入、记录缺失或估算误差，不能直接归因于手机。";
                var reference=peerCache.For(displayed.Plan,w.Minutes,quotaNow.ToUniversalTime());
                if(e.Comparable(displayed.Plan,w.Minutes)&&reference!=null&&reference.Included>=2)
                    Field("同档每 1%",Equivalent(reference.Mid)+" 折算 · 本段 "+Difference(latest.Rate,reference.Mid));
            }
            Line(e.Points.Length+" 段完整  ·  "+e.UsedPoints+" 段用于估算  ·  "+e.Interrupted+" 次中断",muted,11.5);
            QuotaDivider();
            Line(e.RecentOnly?"仅按核对时段重估  ·  * 偏离原参考值":"按已用额度排列  ·  * 偏离参考值，未纳入估算",muted,11.5);
            TokenRow("已用","原始 / 1%","折算 / 1%","悬停查看时段、请求数和输入输出明细。",true);
            foreach(var p in e.Points.Reverse())TokenRow(Edges(p)+(p.Outlier?" *":""),TokenAmount(p.RawRate,false),Equivalent(p.Rate),PointTip(p));
        }
    }
}
