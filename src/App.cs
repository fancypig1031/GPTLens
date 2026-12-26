using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Markup;
using System.Windows.Threading;
using System.Diagnostics;
using Forms=System.Windows.Forms;

[assembly: AssemblyTitle("GPT Lens")]
[assembly: AssemblyVersion("4.4.1.0")]
[assembly: AssemblyFileVersion("4.4.1.0")]

namespace Lens {
    internal partial class LensApp {
        internal readonly Window window;
        internal readonly List<Report> reports=new List<Report>();
        internal readonly Baseline baseline;
        internal readonly ProjectArchive archive;
        readonly WebSource web;
        readonly ScreenSource screen;
        readonly LogSource logs;
        readonly LiveCoverage fresh=new LiveCoverage(DateTime.Now);
        readonly RequestJournal requests;
        readonly CodexBinding binding;
        readonly List<Report> pending=new List<Report>();
        bool redrawOnShow;
        bool reviewingHook;
        string setupNotice="";
        Forms.NotifyIcon tray;
        bool paused,small,onlyWarnings;
        string pane="",chosen="",filter="全部",lastQuestion="";
        DateTime copied,refresh;
        readonly string[] sources={"全部","Codex","桌面","网页"};
        static readonly Brush mint=ColorOf("#62E79C"),muted=ColorOf("#A7B6C7"),danger=ColorOf("#FF8087"),dim=ColorOf("#40505F"),white=ColorOf("#EAF1F6");
        static Brush ColorOf(string s){return (Brush)new BrushConverter().ConvertFromString(s);}
        internal T UI<T>(string name) where T:class{return window.FindName(name) as T;}
        TextBlock Txt(string name){return UI<TextBlock>(name);}
        Button Btn(string name){return UI<Button>(name);}
        void Bind(string name,Action action){Btn(name).Click+=delegate{action();};}
        StackPanel panel {get{return UI<StackPanel>("Panel");}}
        static void Worker(ThreadStart a){new Thread(a){IsBackground=true}.Start();}
        public LensApp(bool test,QuotaMonitor monitor=null,CodexBinding testBinding=null,ProjectArchive testArchive=null,bool localOnly=false){
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Lens.xaml"))window=(Window)XamlReader.Load(stream);
            string home=Environment.GetEnvironmentVariable("CODEX_HOME");
            if(String.IsNullOrEmpty(home))home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex");
            baseline=new Baseline(test?null:Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"GPTLens","chats-v2.dat"));
            archive=test?testArchive??new ProjectArchive():new ProjectArchive(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"GPTLens","projects-v38"));
            foreach(var b in archive.Groups)if(b.Alias!="")aliases[b.Key]=b.Alias;
            if(!test){
                requests=new RequestJournal(RequestJournal.DefaultPath);
                try{binding=new CodexBinding(home,Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"GPTLens"));}
                catch{setupNotice="无法加载本机绑定组件，请检查安装文件。";}
            }else binding=testBinding;
            Bind("BindCodex",()=>ChangeBinding(true));
            Bind("SkipBinding",()=>{if(binding!=null)binding.Dismiss();bindingError="";Render();});
            logs=new LogSource(Path.Combine(home,"sessions"),Queue,test?null:Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"GPTLens","receipts-v31.dat"),requests);
            quotaMonitor=monitor??logs.Quota;
            offline=test||localOnly;
            strictLocal=localOnly;
            peerCache=new PeerCache(test?null:Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"GPTLens","public-quota-v1.json"),DateTime.UtcNow);
            web=new WebSource(Queue);
            screen=new ScreenSource(Queue,()=>web.Connected);
            if(!test){
                local=new LocalMonitor(ModelPack.DefaultRoot,PostLocal,offline:localOnly);
                logs.CollectLocal=local.Capture;
                screen.Local=local;
            }
            UI<Border>("Summary").MouseLeftButtonUp+=delegate{Open("details");};
            Bind("Hide",()=>window.Hide());
            Bind("Pause",TogglePause);Bind("Mini",ToggleMini);
            Bind("History",()=>Open("history"));Bind("Details",()=>Open("details"));Bind("Settings",()=>Open("settings"));
            Bind("Dismiss",()=>Open(""));
            Bind("Latest",BackFromRecord);Bind("FollowLatest",FollowNewest);
            Bind("ProjectWarnings",ShowAllWarnings);
            Bind("Projects",ToggleProjects);
            Bind("Quota",()=>Open("quota"));Bind("RefreshQuota",ReadAccountQuota);
            Bind("Samples",()=>Open("samples"));Bind("BackToQuota",()=>Open("quota"));
            Bind("SaveAlias",()=>EndRename(true));Bind("CancelAlias",()=>EndRename(false));
            Bind("Challenge",()=>{
                try{
                    lastQuestion=Analysis.Challenge();Clipboard.SetText(lastQuestion);Btn("Challenge").Content="已复制 ✓";copied=DateTime.Now;
                    if(pane=="details")DrawPanel();
                }
                catch{Btn("Challenge").Content="请重试";copied=DateTime.Now;}
            });
            UI<Grid>("Handle").MouseLeftButtonDown+=(sender,e)=>{
                if(e.ClickCount==2)ToggleMini();
                else if(e.LeftButton==MouseButtonState.Pressed){try{window.DragMove();}catch(InvalidOperationException){} Clamp();}
            };
            window.PreviewKeyDown+=(s,e)=>{
                if(renaming!=""&&(e.Key==Key.Escape||e.Key==Key.Enter)){
                    e.Handled=true;EndRename(e.Key==Key.Enter);return;
                }
                if(e.Key==Key.Escape){if(pane!="")Open("");else window.Hide();}
            };
            window.SizeChanged+=delegate{Clamp();};
            window.IsVisibleChanged+=delegate{
                if(window.IsVisible&&redrawOnShow){redrawOnShow=false;Render();}
                else if(window.IsVisible)UpdateQuota(DateTime.Now,false);
            };
            window.Left=SystemParameters.WorkArea.Right-390;window.Top=SystemParameters.WorkArea.Top+62;
            window.Closing+=delegate{if(local!=null)local.Dispose();archive.Flush(DateTime.Now);CancelPeers();if(tray!=null){tray.Visible=false;tray.Dispose();}};
            window.StateChanged+=delegate{if(window.WindowState==WindowState.Minimized){window.Hide();window.WindowState=WindowState.Normal;}};
            Render();
            if(test)return;
            if(File.Exists(Path.Combine(requests.DirectoryName,"paused")))TogglePause();
            local.Start();
            Tray();
            var timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
            timer.Tick+=delegate{
                if(!paused)CheckPeers(false);
                if(DateTime.Now>=nextArchiveCheck){
                    nextArchiveCheck=DateTime.Now.AddMinutes(1);
                    archive.Flush(DateTime.Now);redrawOnShow=true;
                }
                if(!window.IsVisible)return;
                CheckBinding();
                UpdateQuota(DateTime.Now,false);
                if(copied!=DateTime.MinValue&&(DateTime.Now-copied).TotalSeconds>3){
                    Btn("Challenge").Content="复制自测题";copied=DateTime.MinValue;
                }
                if(!small&&pane=="settings"&&(DateTime.Now-refresh).TotalSeconds>4)RefreshStatus();
                if(!small&&!paused&&DateTime.Now>=nextProjectRefresh)Render();
            };
            timer.Start();
            Worker(logs.Run);Worker(web.Run);Worker(screen.Run);
        }
        void Tray(){
            tray=new Forms.NotifyIcon{Text="GPT Lens 4.4 · 双击显示 / 隐藏",Icon=System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location)};
            var menu=new Forms.ContextMenuStrip();
            menu.Items.Add("显示 / 隐藏",null,delegate{ShowHide();});
            menu.Items.Add("暂停 / 继续监测",null,delegate{TogglePause();});
            menu.Items.Add("连接与设置",null,delegate{Show();if(small)ToggleMini();pane="";Open("settings");});
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("退出 GPT Lens",null,delegate{window.Close();});
            tray.ContextMenuStrip=menu;tray.DoubleClick+=delegate{ShowHide();};tray.Visible=true;
        }
        void ShowHide(){if(window.IsVisible)window.Hide();else Show();}
        public void Show(){window.Show();window.Activate();Clamp();}
        void Clamp(){
            if(!window.IsLoaded||window.ActualWidth==0)return;
            var desktop=new Rect(SystemParameters.VirtualScreenLeft,SystemParameters.VirtualScreenTop,SystemParameters.VirtualScreenWidth,SystemParameters.VirtualScreenHeight);
            var bounds=new Rect(window.Left,window.Top,window.ActualWidth,window.ActualHeight);
            var area=SystemParameters.WorkArea.IntersectsWith(bounds)?SystemParameters.WorkArea:desktop;
            var left=Math.Max(area.Left-6,Math.Min(window.Left,area.Right-window.ActualWidth+6));
            var top=Math.Max(area.Top-5,Math.Min(window.Top,area.Bottom-window.ActualHeight+5));
            if(Math.Abs(window.Left-left)>.1)window.Left=left;
            if(Math.Abs(window.Top-top)>.1)window.Top=top;
        }
        void TogglePause(){
            paused=!paused;
            if(local!=null)local.Pause(paused);
            if(paused){CancelPeers();exclusive="";}
            if(requests!=null)try{requests.Pause(paused);}catch{setupNotice="无法切换请求记录。请在 Codex 中停用 GPT Lens 钩子。";}
            web.Enabled=logs.Enabled=screen.Enabled=screen.Web=!paused;
            Btn("Pause").Content=paused?"\uE768":"\uE769";Btn("Pause").ToolTip=paused?"继续监测":"暂停监测";
            Render();
        }
        void ToggleMini(){
            small=!small;
            UI<Border>("Card").Width=small?309:350;
            UI<StackPanel>("Body").Visibility=small?Visibility.Collapsed:Visibility.Visible;
            Btn("Mini").Content=small?"\uE740":"\uE73F";
            Btn("Mini").ToolTip=small?"展开":"收为迷你窗";
            Render();
        }
        // Process every observation in order for the baseline, but only paint
        // once for a burst of updates (in particular, startup history replay).
        internal void Queue(Report r){
            lock(pending){
                pending.Add(r);
                if(pending.Count>1)return;
            }
            window.Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(Drain));
        }
        void Drain(){
            Report[] batch;
            lock(pending){batch=pending.ToArray();pending.Clear();}
            if(paused)return;
            foreach(var r in batch)Accept(r,false);
            archive.Flush(DateTime.Now);
            if(window.IsVisible)Render();else redrawOnShow=true;
        }
        public void Accept(Report r){Accept(r,true);}
        void Accept(Report r,bool render){
            r.IndexKeys();
            if(archive.Deleted(r)){if(local!=null)local.Forget(r.RecordKey);return;}
            var old=reports.Find(x=>x.Id==r.Id&&x.Source==r.Source);
            if(old!=null){
                if(!old.Live&&r.Live)return;
                if(r.Source=="网页"){
                    var enriched=r.Identity.Copy();
                    enriched.Supplement(old.Identity);
                    if(r.MetadataOnly&&!old.MetadataOnly)r=old.Copy();
                    r.Identity=enriched;
                    if(r.Selection=="")r.Selection=old.Selection;
                    enriched.Resolve(r);
                }
                reports.Remove(old);
                if(!r.Live&&!old.Live&&!(r.Source=="Codex"&&!old.Stats.Finished&&r.Stats.Finished))r.At=old.At;
            }
            Analysis.Compare(r,reports.FirstOrDefault(prev=>prev.Id!=r.Id&&prev.Source==r.Source&&prev.Thread==r.Thread&&prev.At<=r.At&&prev.Strength>=2&&!prev.Live));
            if(binding!=null&&binding.Received(r)){confirmedUntil=DateTime.UtcNow.AddSeconds(5);bindingError="";}
            fresh.See(r);
            if(local!=null)local.Attach(r);
            baseline.Review(r);
            Revisit(r,old);
            archive.Observe(r);
            if(render)archive.Flush(DateTime.Now);
            reports.Add(r);reports.Sort((a,b)=>b.At.CompareTo(a.At));
            if(reports.Count>200)reports.RemoveRange(200,reports.Count-200);
            if(chosen!=""&&pinnedRecord==null&&!reports.Any(x=>x.Id==chosen))chosen="";
            if(render)Render();
        }
        // Feed later user/user-authorized retest outcomes into the old
        // display entry only. The chronological baseline never sees them early.
        void Revisit(Report r,Report old){
            if(!Judgment.Complete(r))return;
            string target=r.Result.FeedbackFor;
            string previous=old==null?"":old.Result.FeedbackFor;
            if(target!=""||previous!=""){
                var data=reports.Concat(new[]{r}).ToArray();
                foreach(var item in reports.Where(x=>x.SessionKey==r.SessionKey)){
                    string key=Data.Hash(item.Id);
                    if((key==target||key==previous)&&!archive.Deleted(item)&&Outcome.Refresh(item,data)){
                        archive.Observe(item);
                        if(pinnedRecord!=null&&pinnedRecord.RecordKey==item.RecordKey&&
                           (!Warning(pinnedRecord)||Warning(item))){pinnedRecord=item;staticPanel="";}
                    }
                }
            }
            Outcome.Refresh(r,reports);
        }
        List<Report> Filtered(){return reports.Where(r=>filter=="全部"||r.Source==filter).ToList();}
        internal static bool Warning(Report r){
            return r.Result.Tone=="alert"||r.Result.Tone=="warn"||r.Result.Signals.Reviewed<0||Suspect(r);
        }
        Report Current(){
            var data=Filtered();
            if(chosen!=""&&pinnedRecord!=null)return pinnedRecord;
            if(chosen!="")return data.FirstOrDefault(r=>r.Id==chosen)??data.FirstOrDefault();
            var now=DateTime.Now;
            if(following!=""){
                var focus=ProjectHead(following,now);
                if(focus!=null)return focus;
                following="";
            }
            return data.FirstOrDefault(x=>!Stale(x,now));
        }
        // Old archive entries hold the original diagnostic in Verdict.
        // Every surface shares the same two outcomes for a complete answer.
        internal static bool Suspect(Report r){
            return r.Result.Suspect||r.Result.Verdict=="确认降智"||r.Result.Verdict=="疑似降智";
        }
        internal static string Headline(Report r){
            if(r==null)return "等待首条回复";
            if(r.Live)return Stale(r,DateTime.Now)?"等待更新":"正在生成";
            if(r.Partial)return "回复中断";
            if(r.Source=="Codex"&&!r.Stats.Finished)return "正在生成";
            if(!Judgment.Complete(r))return "等待正文";
            return Suspect(r)?"疑似降智":"未见降智";
        }
        static string CompactHeadline(Report r){
            return Headline(r)+(Judgment.Complete(r)&&r.Result.Reliability>=0?"  "+r.Result.Level:"");
        }
        static Brush Tint(Report r){
            return !Judgment.Complete(r)?muted:Suspect(r)?danger:mint;
        }
        static string Src(Report r){return r.Source=="网页"?"ChatGPT 网页":r.Source=="桌面"?"ChatGPT 桌面":r.Source;}
        void Render(){
            var r=Current();
            var color=Tint(r);
            var text=Headline(r);
            bool scored=Judgment.Complete(r)&&r.Result.Reliability>=0;
            RenderProjects(r);
            ShowBinding();
            Txt("Brand").Text=small?text:"GPT Lens";
            Txt("Brand").MaxWidth=small?104:98;
            Txt("Brand").ToolTip=scored?CompactHeadline(r)+"\n"+r.Result.SupportText:text;
            Txt("Brand").Foreground=small?color:white;
            Txt("State").MaxWidth=small?85:95;
            Txt("State").Text=paused?"已暂停":archive.Status!=""?"存档异常":small&&scored?"置信度 "+r.Result.Level:small&&r!=null?r.Source:chosen!=""?"查看历史":following!=""?"跟随项目":filter=="全部"?"监测中":filter;
            Txt("State").ToolTip=archive.Status!=""?archive.Status:small&&scored?"置信度 "+r.Result.Level+"\n"+r.Result.SupportText:null;
            Txt("State").Foreground=archive.Status==""?muted:danger;
            UI<System.Windows.Shapes.Ellipse>("Lamp").Fill=paused?muted:small&&r!=null?color:mint;
            Txt("Source").Text=r==null?"本机":SourceTitle(r);
            Txt("Source").MaxWidth=r!=null&&r.At.Date==DateTime.Today?226:201;
            Txt("Source").ToolTip=Txt("Source").Text;
            Txt("Type").Text=scored?"置信度  "+r.Result.Level:"";
            Txt("Type").ToolTip=scored?r.Result.SupportText+"\n分数表示判断依据的强弱，不能当作后台降档概率。":null;
            Txt("Time").Text=r==null?"":r.At.ToString(r.At.Date==DateTime.Today?"HH:mm:ss":"MM/dd HH:mm");
            Txt("Verdict").Text=text;Txt("Verdict").Foreground=color;
            Txt("Reason").Text=r==null?"打开对话，或点击齿轮检查连接":"";
            Txt("Reason").Visibility=r==null?Visibility.Visible:Visibility.Collapsed;
            Txt("Verdict").ToolTip=r==null?null:SummaryReason(r);
            Btn("History").Content="最近  "+Filtered().Count(v=>!v.Live);
            Btn("History").ToolTip="最近记录及所有保留的异常";
            foreach(var button in new[]{"History","Details","Settings"})Btn(button).Foreground=pane==button.ToLowerInvariant()?mint:muted;
            UpdateQuota(DateTime.Now,true);
            if(pane!=""&&!small)DrawPanel();
        }
        internal void Open(string name){
            reviewingHook=false;CancelRemoval();
            if(name=="settings"&&binding!=null)binding.Inspect();
            if(name=="quota"&&!QuotaSubpage)chosenPeriod=0;
            pane=pane==name?"":name;
            expandedRecord="";
            UI<StackPanel>("Drawer").Visibility=pane==""?Visibility.Collapsed:Visibility.Visible;
            UI<ScrollViewer>("Scroll").ScrollToTop();Render();
        }
        TextBlock Line(string text,Brush brush=null,double size=12.5){
            var b=new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap,Foreground=brush??muted,
                FontSize=size,LineHeight=size+6,Margin=new Thickness(0,2,0,4)};
            panel.Children.Add(b);return b;
        }
        Button ActionButton(string text,Action action,Panel parent=null){
            var btn=new Button{Content=text,Background=ColorOf("#243141"),Margin=new Thickness(0,3,5,3),Padding=new Thickness(9,5,9,5)};
            btn.Click+=delegate{action();};
            (parent??panel).Children.Add(btn);return btn;
        }
        void DrawPanel(){
            if(SameQuotaPanel()||PrepareRecords())return;
            Txt("DrawerTitle").Text=pane=="history"?"最近记录":pane=="details"?"本条详情":pane=="quota"?"ChatGPT 额度":"连接与设置 · 4.4";
            Btn("RefreshQuota").Visibility=pane=="quota"?Visibility.Visible:Visibility.Collapsed;
            Btn("Samples").Visibility=pane=="quota"?Visibility.Visible:Visibility.Collapsed;
            Btn("BackToQuota").Visibility=QuotaSubpage?Visibility.Visible:Visibility.Collapsed;
            if(QuotaSubpage){
                Txt("DrawerTitle").Text=pane=="samples"?"同档样本":"每 1% 用量";
                if(pane=="samples")DrawPeers();else DrawPoints();
                return;
            }
            Btn("Latest").Content=backSession!=""?"返回项目":"回到最新";
            Btn("Latest").Visibility=pane=="details"&&(chosen!=""||following!=""&&UI<StackPanel>("ProjectBox").Visibility!=Visibility.Visible)?Visibility.Visible:Visibility.Collapsed;
            if(pane=="quota"){DrawQuota();return;}
            if(pane=="settings"){Settings();return;}
            if(pane=="history"){DrawHistory();return;}
            var r=Current();
            if(r!=null){
                if(following!=""&&chosen==""){
                    DrawProjectTrail(following);
                    if(trailWarnings)return;
                }
                DrawRemoval(r);
                ShowDetails(r);
            }
            else Line("等待可查看的回复。");
            if(lastQuestion!=""){
                ActionButton("核对剪贴板中的自测答案",()=>{
                    try{
                        string answer=Clipboard.GetText().Trim();
                        if(answer.Length==0||answer.Length>8192||answer==lastQuestion){Line("请先复制 GPT 返回的自测答案。",danger);return;}
                        var check=Analysis.Evaluate(new Observation{Source="手动",Thread="manual",Id="manual-"+Data.Hash(lastQuestion+answer),
                            Prompt=lastQuestion,Answer=answer,Note="按最近生成的题目核对，未获取模型标记"});
                        filter="全部";ResetRecord();following="";chosen=check.Id;Accept(check);
                    }catch{Line("无法读取剪贴板，请重试。",danger);}
                });
            }
        }
        TextBlock webStatus,appStatus,logStatus,counts,coverage,newStatus;
        internal string Coverage(){
            var all=Filtered().Where(x=>!x.Live&&!x.Partial&&x.Source!="手动"&&(x.Source!="Codex"||x.Stats.Finished)).ToArray();
            int fields=all.Count(x=>x.Identity.ResponseField);
            int events=all.Count(x=>!x.Identity.ResponseField&&x.Identity.ExactTrace);
            int other=all.Count(x=>!x.Identity.ResponseField&&!x.Identity.ExactTrace&&x.Identity.Best!=null);
            return "消息级型号  "+(fields+events+other)+" / "+all.Length+"   ·   明确路由 "+all.Count(x=>x.Identity.RouteKind!="")+
                "\n响应字段 "+fields+"   事件匹配 "+events+"   其他标记 "+other+
                "\n仅请求记录 "+all.Count(x=>x.Identity.Best==null&&x.HasRequest)+"   缓存恢复 "+all.Count(x=>x.Restored)+
                "\n仅有配置或未知 "+all.Count(x=>x.Identity.Best==null&&!x.HasRequest&&x.Identity.RouteKind=="")+
                (all.Length>10?"\n最近 10 条中有 "+all.Take(10).Count(x=>x.Identity.Best!=null)+" 条带消息级型号":"")+
                LiveCoverage.SinceFirstReceipt(all);
        }
        void RefreshStatus(){
            if(localStatus!=null&&local!=null)localStatus.Text=local.Status;
            refresh=DateTime.Now;coverage.Text="最近记录  ·  "+filter+"\n"+Coverage();newStatus.Text=fresh.Summary();
            counts.Text="个人基线 · "+baseline.Total+" 条   /   Codex "+baseline.Count("Codex")+"，桌面 "+baseline.Count("桌面")+"，网页 "+baseline.Count("网页");
            webStatus.Text="网页  ·  "+(paused?"已暂停":web.Connected?"扩展已连接":web.Failure!=""?web.Failure:"未连接扩展 / "+screen.BrowserStatus);
            appStatus.Text="桌面  ·  "+(paused?"已暂停":screen.Status);
            logStatus.Text="Codex  ·  "+(paused?"已暂停":logs.Status+" / "+logs.TraceStatus);
        }
        void Settings(){
            LocalPanel();
            newStatus=Line("",mint);
            HookPanel();
            if(archive.Status!="")Line(archive.Status,danger);
            coverage=Line("",white);counts=Line("",muted);logStatus=Line("",white);appStatus=Line("",white);webStatus=Line("",white);RefreshStatus();
            Line("桌面和无扩展网页需将聊天置于前台，并能读取对话标记。Codex 自动跟踪本地工作会话。");
            Line("网页增强  ·  在 Edge 或 Chrome 的扩展管理页打开开发人员模式，加载解压缩的 extension 文件夹，刷新对话页。");
            ActionButton("打开 extension 文件夹",()=>{
                string path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"extension");
                if(!Directory.Exists(path))path=Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"..","extension"));
                if(Directory.Exists(path))Process.Start(new ProcessStartInfo(path){UseShellExecute=true});else Line("未找到 extension，请完整解压。",danger);
            });
            var row=new StackPanel{Orientation=Orientation.Horizontal};panel.Children.Add(row);
            ActionButton(window.Topmost?"取消置顶":"恢复置顶",()=>{window.Topmost=!window.Topmost;Render();},row);
            ActionButton("清空最近",()=>{if(local!=null)local.Clear();reports.Clear();fresh.Reset();ResetRecord();following=renaming="";Render();},row);
            ActionButton("退出程序",()=>window.Close(),row);
            Line("清空最近只清除本次普通列表。近 7 天的项目和单独保存的异常不受影响。");
            if(baseline.Storage!="")Line(baseline.Storage,danger);
            ActionButton("清空 Codex 事件缓存",()=>{logs.ResetReceipts();});
            ActionButton("重置网页与桌面基线",()=>{baseline.ClearChat();Render();});
        }
    }

    static class Program {
        [STAThread]public static void Main(string[] args){
            if(LocalChild.IsChild(args)){LocalChild.Serve(args[0]==LocalChild.FullArg);return;}
            bool first;
            using(var mutex=new Mutex(true,@"Local\GPTLens_Desktop_v1",out first))
            using(var signal=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\GPTLens_Show_v1")){
                if(!first){signal.Set();return;}
                var app=new Application();
                bool localOnly=args.Contains("--local-only")||File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"local-only.flag"));
                var lens=new LensApp(false,localOnly:localOnly);
                var registration=ThreadPool.RegisterWaitForSingleObject(signal,(s,t)=>app.Dispatcher.BeginInvoke(new Action(lens.Show)),null,-1,false);
                app.Run(lens.window);registration.Unregister(null);
            }
        }
    }
}
