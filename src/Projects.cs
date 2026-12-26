using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Lens {
    // A project label is for display only. Use the source and conversation
    // identity for selection, so two chats in the same folder remain separate.
    internal partial class LensApp {
        enum ProjectMode { Automatic, Open, Closed }
        ProjectMode projectMode;
        string following="";
        string renaming="";
        readonly Dictionary<string,string> aliases=new Dictionary<string,string>();
        DateTime nextProjectRefresh=DateTime.MaxValue,nextArchiveCheck=DateTime.Now.AddMinutes(1);
        readonly Dictionary<string,int> projectNumbers=new Dictionary<string,int>();
        readonly HashSet<string> duplicateNames=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static readonly Brush selectedProject=ColorOf("#21392E"),selectedAlert=ColorOf("#462A31"),selectedWaiting=ColorOf("#2A343D");
        const int IdleMinutes=2;
        internal static bool Stale(Report r,DateTime now){return r.Live&&r.Activity<=now.AddMinutes(-IdleMinutes);}
        internal static bool ProjectActive(Report r,DateTime now){
            return r.Live&&!r.Partial&&!r.Stats.Finished&&!Stale(r,now);
        }
        string NameFor(Report r){
            string alias;if(aliases.TryGetValue(r.SessionKey,out alias))return alias;
            if(r.Source=="Codex"&&r.Project!="")return r.Project;
            return r.Source=="Codex"?"Codex 会话":r.Source+"对话";
        }
        internal void BeginRename(string key){
            var r=ProjectHead(key,DateTime.Now);
            if(r==null)return;
            renaming=key;
            var field=UI<TextBox>("ProjectAlias");field.Text=NameFor(r);
            UI<Grid>("ProjectLegend").Visibility=Visibility.Collapsed;
            UI<Grid>("RenameBar").Visibility=Visibility.Visible;
            field.Focus();field.SelectAll();
        }
        void EndRename(bool save){
            var field=UI<TextBox>("ProjectAlias");
            if(save&&renaming!=""){
                var name=System.Text.RegularExpressions.Regex.Replace(field.Text,@"[\p{Cc}\p{Cf}]","").Trim();
                if(name=="")aliases.Remove(renaming);else aliases[renaming]=name;
                archive.Rename(renaming,name);
                archive.Flush(DateTime.Now);
                projectNumbers.Remove(renaming);
            }
            renaming="";field.Text="";Render();
        }
        string ProjectLabel(Report r){
            string label=NameFor(r);
            int number;
            if(duplicateNames.Contains(label)&&projectNumbers.TryGetValue(r.SessionKey,out number))
                label+=" #"+number;
            return label;
        }
        string SourceTitle(Report r){
            if(r.Source=="手动")return Src(r);
            if(aliases.ContainsKey(r.SessionKey))return r.Source+" · "+ProjectLabel(r);
            if(r.Source=="Codex"&&r.Project!="")return "Codex · "+ProjectLabel(r);
            if(duplicateNames.Contains(NameFor(r)))return ProjectLabel(r);
            return Src(r);
        }
        string HistoryLabel(Report r){
            return r.Source=="手动"?"手动 · 自测":aliases.ContainsKey(r.SessionKey)||r.Project!=""||duplicateNames.Contains(NameFor(r))?
                ProjectLabel(r)+" · "+Metrics.TaskName(r.Stats.Kind):r.Source+" · "+Metrics.TaskName(r.Stats.Kind);
        }
        void NumberProjects(IEnumerable<Report> groups){
            duplicateNames.Clear();
            foreach(var set in groups.GroupBy(NameFor,StringComparer.OrdinalIgnoreCase)){
                if(set.Count()<2)continue;
                duplicateNames.Add(set.Key);
                int number=0;
                var assigned=new HashSet<int>();
                foreach(var r in set){
                    int n;
                    if(projectNumbers.TryGetValue(r.SessionKey,out n)){
                        if(assigned.Add(n))number=Math.Max(number,n);else projectNumbers.Remove(r.SessionKey);
                    }
                }
                foreach(var r in set.OrderBy(r=>r.At).ThenBy(r=>r.SessionKey,StringComparer.Ordinal))
                    if(!projectNumbers.ContainsKey(r.SessionKey))projectNumbers[r.SessionKey]=++number;
            }
        }
        void FollowNewest(){
            ResetRecord();following="";
            UI<ScrollViewer>("ProjectScroll").ScrollToTop();
            UI<ScrollViewer>("Scroll").ScrollToTop();
            Render();
        }
        void ToggleProjects(){
            CancelRemoval();
            var visible=UI<StackPanel>("ProjectBox").Visibility==Visibility.Visible;
            if(pane=="settings"||pane=="history"||pane=="quota"||QuotaSubpage){
                reviewingHook=false;pane="";
                UI<StackPanel>("Drawer").Visibility=Visibility.Collapsed;
            }
            projectMode=visible?ProjectMode.Closed:ProjectMode.Open;
            UI<ScrollViewer>("ProjectScroll").ScrollToTop();
            Render();
        }
        void SelectProject(string session){
            ResetRecord();following=session;renaming="";
            reviewingHook=false;pane="details";
            UI<StackPanel>("Drawer").Visibility=Visibility.Visible;
            UI<ScrollViewer>("Scroll").ScrollToTop();
            Render();
        }
        Report ProjectHead(string session,DateTime now){
            var b=archive.Get(session);
            var newest=reports.FirstOrDefault(r=>r.SessionKey==session);
            var saved=b==null?null:b.Latest;
            if(newest!=null&&ProjectActive(newest,now)&&(saved==null||saved.At<=newest.Activity))return newest;
            if(newest!=null&&ProjectArchive.Completed(newest)&&(saved==null||saved.At<=newest.At)&&newest.At>now.AddDays(-ProjectArchive.Days))return newest;
            return saved;
        }
        static string TimeLabel(DateTime at){
            return at.ToString(at.Date==DateTime.Today?"HH:mm":"MM/dd");
        }
        void RenderProjects(Report selected){
            var box=UI<StackPanel>("ProjectBox");
            var list=UI<StackPanel>("ProjectList");
            var toggle=Btn("Projects");
            var now=DateTime.Now;
            // Keep the latest completed summaries even if unrelated sessions
            // have filled the ordinary history. Only actual live work is pinned.
            var latest=reports.Where(r=>r.Source!="手动").GroupBy(x=>x.SessionKey)
                .ToDictionary(g=>g.Key,g=>g.First());
            var map=new Dictionary<string,Report>();
            foreach(var b in archive.Groups){
                var head=b.Latest;
                if(head!=null&&head.Source!="手动"&&(head.At>now.AddDays(-ProjectArchive.Days)||b.Warnings.Count>0))
                    map[b.Key]=head;
            }
            foreach(var row in latest.Values){
                Report saved;
                if(ProjectActive(row,now)&&(!map.TryGetValue(row.SessionKey,out saved)||row.Activity>=saved.At))
                    map[row.SessionKey]=row;
            }
            var rows=map.Values.OrderByDescending(x=>ProjectActive(x,now))
                .ThenByDescending(x=>x.At).ThenBy(x=>x.SessionKey,StringComparer.Ordinal).ToList();
            if(projectNumbers.Count>300){
                foreach(var k in projectNumbers.Keys.Where(k=>!map.ContainsKey(k)).ToArray())projectNumbers.Remove(k);
            }
            var running=rows.Where(r=>ProjectActive(r,now)).ToArray();
            nextProjectRefresh=now.AddMinutes(1);
            foreach(var r in running)if(r.Activity.AddMinutes(IdleMinutes)<nextProjectRefresh)nextProjectRefresh=r.Activity.AddMinutes(IdleMinutes);
            foreach(var r in rows.Where(x=>!x.Live&&x.At>now.AddDays(-ProjectArchive.Days)))
                if(r.At.AddDays(ProjectArchive.Days)<nextProjectRefresh)nextProjectRefresh=r.At.AddDays(ProjectArchive.Days);
            var only=rows.Count==1?archive.Get(rows[0].SessionKey):null;
            bool duplicatesSummary=rows.Count==1&&selected!=null&&selected.SessionKey==rows[0].SessionKey&&
                (only==null||only.Warnings.Count==0);
            bool visible=!small&&pane!="settings"&&pane!="history"&&pane!="quota"&&!QuotaSubpage&&rows.Count>0&&
                projectMode!=ProjectMode.Closed&&(projectMode==ProjectMode.Open||!duplicatesSummary);
            NumberProjects(pane=="history"?map.Values.Concat(latest.Values.Where(x=>!map.ContainsKey(x.SessionKey))):rows);
            toggle.Content=rows.Count>0?"项目 "+rows.Count:"项目";
            toggle.ToolTip=rows.Count>0?"最近 7 天有活动的项目和所有未删除的异常":"没有近期项目";
            toggle.IsEnabled=rows.Count>0;
            toggle.Visibility=rows.Count>0?Visibility.Visible:Visibility.Collapsed;
            toggle.Foreground=visible?mint:muted;
            box.Visibility=visible?Visibility.Visible:Visibility.Collapsed;
            var drawer=UI<ScrollViewer>("Scroll");
            // Reserve space for the main card and use scrolling on small screens.
            var maxRows=SystemParameters.WorkArea.Height<760&&pane=="details"?2:4;
            UI<ScrollViewer>("ProjectScroll").MaxHeight=maxRows*34;
            drawer.MaxHeight=Math.Min(388,Math.Max(105,SystemParameters.WorkArea.Height-368-
                (visible?34+34*Math.Min(rows.Count,maxRows):0)));
            if(!visible||!rows.Any(r=>r.SessionKey==renaming)){
                if(renaming!="")UI<TextBox>("ProjectAlias").Text="";
                renaming="";
            }
            UI<Grid>("ProjectLegend").Visibility=renaming==""?Visibility.Visible:Visibility.Collapsed;
            UI<Grid>("RenameBar").Visibility=renaming!=""?Visibility.Visible:Visibility.Collapsed;
            if(!visible){list.Children.Clear();return;}
            int flags=archive.Groups.Sum(g=>g.Warnings.Count);
            Txt("ProjectTitle").Text=running.Length>0?"近 7 天  ·  "+running.Length+" 进行中":"近期项目  ·  7 天";
            Txt("ProjectTitle").ToolTip="进行中优先。超过 7 天的项目只保留未删除的异常。";
            Btn("ProjectWarnings").Content="异常记录 "+flags;
            Btn("ProjectWarnings").Visibility=flags>0?Visibility.Visible:Visibility.Collapsed;
            Btn("FollowLatest").Visibility=following!=""||chosen!=""&&pane!="details"?Visibility.Visible:Visibility.Collapsed;
            // Keep the same button for a session when a completion changes
            // the row's order. Never retarget an in-flight click to another job.
            var existing=list.Children.OfType<Button>().ToDictionary(x=>(string)x.Tag);
            int i=0;
            foreach(var item in rows){
                var r=item;
                Button b;
                if(!existing.TryGetValue(r.SessionKey,out b))b=ProjectButton(r.SessionKey);
                if(i>=list.Children.Count||list.Children[i]!=b){
                    if(b.Parent==list)list.Children.Remove(b);
                    list.Children.Insert(i,b);
                }
                bool active=selected!=null&&selected.SessionKey==r.SessionKey;
                Brush tint=Tint(r);
                var row=(Grid)b.Content;
                var mark=(System.Windows.Shapes.Ellipse)row.Children[0];
                var label=(TextBlock)row.Children[1];var state=(TextBlock)row.Children[2];var score=(TextBlock)row.Children[3];
                b.Background=active?(tint==danger?selectedAlert:tint==mint?selectedProject:selectedWaiting):Brushes.Transparent;
                var group=archive.Get(r.SessionKey);
                int warnings=group==null?0:group.Warnings.Count;
                mark.Fill=warnings>0?danger:tint;label.Text=ProjectLabel(r);label.Foreground=active?white:muted;
                bool old=r.At<=now.AddDays(-ProjectArchive.Days)&&!r.Live;
                state.Text=old?"历史异常":CompactHeadline(r);state.Foreground=old?danger:tint;
                score.Text=r.Live?(r.HasRequest?r.Requests.Completed+" 次":r.ProgressModel!=""?"事件 "+r.ProgressMessages:TimeLabel(r.At)):
                    warnings>0?"存档 "+warnings:TimeLabel(r.At);
                score.Foreground=warnings>0&&!r.Live?danger:muted;
                b.ToolTip=label.Text+" · "+r.Source+" · "+r.Activity.ToString("MM/dd HH:mm:ss")+
                    "\n"+CompactHeadline(r)+(warnings>0?" · 保留 "+warnings+" 条异常":"")+
                    "\n点击查看最近 5 条及所有异常，右键设置别名";
                i++;
            }
            if(list.Children.Count>i)list.Children.RemoveRange(i,list.Children.Count-i);
        }
        Button ProjectButton(string session){
            var b=new Button{Tag=session,Height=32,Margin=new Thickness(0,1,0,1),Padding=new Thickness(7,2,7,2),
                HorizontalContentAlignment=HorizontalAlignment.Stretch};
            b.Click+=delegate{SelectProject(session);};
            b.MouseRightButtonUp+=(s,e)=>{e.Handled=true;BeginRename(session);};
            var g=new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(16)});
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(105)});
            g.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(57)});
            g.Children.Add(new System.Windows.Shapes.Ellipse{Width=6,Height=6,HorizontalAlignment=HorizontalAlignment.Left});
            for(int col=1;col<=3;col++){
                var t=new TextBlock{TextAlignment=col==3?TextAlignment.Right:TextAlignment.Left,
                    FontSize=col==3?11.5:col==2?12:12.5,Margin=new Thickness(0,0,col==1?6:0,0)};
                Grid.SetColumn(t,col);g.Children.Add(t);
            }
            b.Content=g;
            return b;
        }
    }
}
