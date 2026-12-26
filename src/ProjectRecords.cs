using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Lens {
    internal partial class LensApp {
        Report pinnedRecord;
        string backSession="",removing="",removeNotice="";
        bool trailWarnings;
        int historyPage=1,trailPage=1;
        const int PageSize=30;
        // While a turn streams, keep complete reply buttons attached to the
        // visual tree. Only its changing detail fields need to be redrawn.
        string staticPanel="",trailKey="";
        Report staticRecord;
        int trailLength;
        string TrailKey(){
            if(pane!="details"||following==""||chosen!="")return "";
            var b=archive.Get(following);
            return b==null?"":following+"|"+b.Revision+"|"+trailPage+"|"+trailWarnings+"|"+DateTime.Today.Ticks;
        }
        bool PrepareRecords(){
            string key="";
            if(pane=="history"){
                key="history|"+archive.Revision+"|"+filter+"|"+onlyWarnings+"|"+historyPage+"|"+
                    (chosen!=""||following!="")+"|"+archive.Status+"|"+DateTime.Today.Ticks;
                if(!onlyWarnings)key+="|"+String.Join(",",Filtered().Where(x=>!x.Live).Select(x=>x.RecordKey));
            }
            if(pane=="details"&&pinnedRecord!=null)
                key="fixed|"+pinnedRecord.RecordKey+"|"+backSession+"|"+removing+"|"+removeNotice+"|"+lastQuestion+"|"+expandedRecord;
            if(key!=""&&key==staticPanel&&Object.ReferenceEquals(staticRecord,pinnedRecord))return true;
            staticPanel=key;staticRecord=pinnedRecord;
            string current=TrailKey();
            if(current!=""&&current==trailKey&&trailLength>0&&panel.Children.Count>=trailLength){
                if(panel.Children.Count>trailLength)panel.Children.RemoveRange(trailLength,panel.Children.Count-trailLength);
            }else{
                trailKey="";trailLength=0;panel.Children.Clear();
            }
            return false;
        }
        void CancelRemoval(){removing=removeNotice="";}
        void ResetRecord(){
            CancelRemoval();
            chosen=backSession=expandedRecord="";pinnedRecord=null;trailWarnings=false;trailPage=1;
        }
        void ShowAllWarnings(){
            ResetRecord();onlyWarnings=true;filter="全部";following=renaming="";
            historyPage=1;pane="history";reviewingHook=false;
            UI<StackPanel>("Drawer").Visibility=Visibility.Visible;
            UI<ScrollViewer>("Scroll").ScrollToTop();Render();
        }
        void BackFromRecord(){
            if(backSession==""){FollowNewest();return;}
            string session=backSession;bool showFlags=trailWarnings;int pages=trailPage;
            ResetRecord();following=session;trailWarnings=showFlags;trailPage=pages;
            UI<ScrollViewer>("Scroll").ScrollToTop();Render();
        }
        void ShowRecord(Report r,string project){
            CancelRemoval();
            expandedRecord="";chosen=r.Id;pinnedRecord=r;backSession=project;
            following=renaming="";pane="details";
            UI<StackPanel>("Drawer").Visibility=Visibility.Visible;
            UI<ScrollViewer>("Scroll").ScrollToTop();Render();
        }
        void DrawHistory(){
            var row=new StackPanel{Orientation=Orientation.Horizontal};panel.Children.Add(row);
            foreach(var f in sources){
                var label=f;
                var b=ActionButton(f,()=>{filter=label;ResetRecord();following="";historyPage=1;Render();},row);
                b.Padding=new Thickness(7,5,7,5);if(f==filter)b.Foreground=mint;
            }
            if(chosen!=""||following!="")ActionButton("回到最新回复",FollowNewest);
            var flags=archive.Flags.Where(r=>filter=="全部"||r.Source==filter).OrderByDescending(r=>r.At).ToList();
            var flag=ActionButton("异常 "+flags.Count,()=>{onlyWarnings=!onlyWarnings;historyPage=1;Render();},row);
            flag.Foreground=flags.Count>0?danger:muted;
            if(onlyWarnings)flag.Background=selectedAlert;
            var records=onlyWarnings?flags:Filtered().Where(x=>!x.Live).ToList();
            if(!onlyWarnings){
                var known=new HashSet<string>(records.Select(x=>x.RecordKey));
                records=records.Concat(flags.Where(x=>!known.Contains(x.RecordKey))).OrderByDescending(x=>x.At).ToList();
            }
            if(archive.Status!="")Line(archive.Status,danger);
            if(records.Count==0)Line(onlyWarnings?"当前筛选下没有保留的异常。":"还没有记录。");
            else if(onlyWarnings)Line("异常持续保留。点开单条记录可确认删除。",muted,12);
            foreach(var item in records.Take(historyPage*PageSize))RecordButton(item,"");
            if(records.Count>historyPage*PageSize)ActionButton("显示更多",()=>{historyPage++;Render();});
        }
        void DrawProjectTrail(string session){
            if(trailLength>0){
                if(trailWarnings)Txt("DrawerTitle").Text="项目异常";
                return;
            }
            var b=archive.Get(session);
            if(b==null||b.Recent.Count+b.Warnings.Count==0){trailWarnings=false;return;}
            if(b.Warnings.Count==0)trailWarnings=false;
            if(b.Recent.Count==0)trailWarnings=true;
            var bar=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,0,0,3)};
            panel.Children.Add(bar);
            if(b.Recent.Count>0){
                var last=ActionButton("最近 "+b.Recent.Count+" 条",()=>{trailWarnings=false;trailPage=1;Render();},bar);
                if(!trailWarnings){last.Background=selectedProject;last.Foreground=mint;}
            }
            if(b.Warnings.Count>0){
                var flags=ActionButton("全部异常 "+b.Warnings.Count,()=>{trailWarnings=true;trailPage=1;Render();},bar);
                flags.Foreground=danger;
                if(trailWarnings)flags.Background=selectedAlert;
                flags.ToolTip="含最近 5 条以外的历史异常，仅手动确认后删除";
            }
            if(trailWarnings)Txt("DrawerTitle").Text="项目异常";
            var list=trailWarnings?b.Warnings.Values.OrderByDescending(x=>x.At).ToList():b.Recent;
            foreach(var entry in list.Take(trailPage*PageSize))RecordButton(entry,session);
            if(list.Count>trailPage*PageSize)ActionButton("更多异常",()=>{trailPage++;Render();});
            if(!trailWarnings)panel.Children.Add(new Border{Height=1,Background=dim,Opacity=.6,Margin=new Thickness(1,7,3,8)});
            trailKey=TrailKey();trailLength=panel.Children.Count;
        }
        void RecordButton(Report r,string session){
            var b=ActionButton("",()=>ShowRecord(r,session));
            b.Tag=r.RecordKey;
            b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            b.Padding=new Thickness(6,4,6,4);
            b.Margin=new Thickness(0,1,3,2);
            bool recent=session!="";
            var grid=new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(recent?87:49)});
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(105)});
            var t=new TextBlock{Text=recent?r.At.ToString(r.At.Date==DateTime.Today?"HH:mm:ss":"MM/dd HH:mm"):TimeLabel(r.At),
                ToolTip=r.At.ToString("yyyy/MM/dd HH:mm:ss"),Foreground=muted,FontSize=11.5,FontFamily=new FontFamily("Consolas")};
            grid.Children.Add(t);
            string label=HistoryLabel(r);
            if(recent)label=r.Identity.Best!=null?r.Identity.Best.Value:r.HasRequest&&!r.Mixed?r.Requests.Single:Metrics.TaskName(r.Stats.Kind);
            var m=new TextBlock{Text=label,ToolTip=label+"\n"+SummaryReason(r),Foreground=white,FontSize=12,Margin=new Thickness(0,0,3,0)};
            Grid.SetColumn(m,1);grid.Children.Add(m);
            var v=new TextBlock{Text=CompactHeadline(r),Foreground=Tint(r),FontSize=12,TextAlignment=TextAlignment.Right};
            Grid.SetColumn(v,2);grid.Children.Add(v);b.Content=grid;
            b.ToolTip=HistoryLabel(r)+" · "+r.At.ToString("MM/dd HH:mm:ss")+"\n"+SummaryReason(r);
            if(Warning(r))b.Background=ColorOf("#34252E");
        }
        void DrawRemoval(Report r){
            var group=archive.Get(r.SessionKey);
            if(!Warning(r)||group==null||!group.Warnings.ContainsKey(r.RecordKey))return;
            if(removing!=r.RecordKey){
                var begin=ActionButton("删除这条异常…",()=>{
                    if(backSession==""&&following!="")backSession=following;
                    pinnedRecord=r;chosen=r.Id;following="";
                    removing=r.RecordKey;removeNotice="";UI<ScrollViewer>("Scroll").ScrollToTop();Render();
                });
                begin.Foreground=danger;begin.Tag="begin-removal";begin.HorizontalAlignment=HorizontalAlignment.Left;
                return;
            }
            var key=r.RecordKey;var session=r.SessionKey;
            Line("删除这条异常记录？",white);
            Line(HistoryLabel(r)+"  ·  "+r.At.ToString("MM/dd HH:mm:ss"),muted,12);
            Line("只从 GPT Lens 移除，无法撤销。原对话不会改动。",muted,12);
            if(removeNotice!="")Line(removeNotice,danger);
            var row=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,0,0,6)};
            panel.Children.Add(row);
            ActionButton("取消",()=>{CancelRemoval();Render();},row).Tag="cancel-removal";
            var confirm=ActionButton("确认删除",()=>{
                if(pane!="details"||removing!=key||pinnedRecord==null||pinnedRecord.RecordKey!=key||
                    pinnedRecord.SessionKey!=session)return;
                if(!archive.RemoveConfirmed(session,key)){
                    removeNotice="删除未保存，原记录已保留。请检查本机存储。";Render();return;
                }
                if(local!=null)local.Forget(key);
                reports.RemoveAll(x=>x.RecordKey==key&&x.SessionKey==session);
                archive.Refill(session,reports,DateTime.Now);
                if(backSession!=""&&ProjectHead(session,DateTime.Now)!=null)BackFromRecord();
                else ShowAllWarnings();
            },row);
            confirm.Foreground=danger;confirm.Background=selectedAlert;confirm.Tag="confirm-removal";
        }
    }
}
