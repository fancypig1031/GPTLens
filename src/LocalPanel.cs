using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Lens {
    internal partial class LensApp {
        readonly LocalMonitor local;
        TextBlock localStatus;
        void PostLocal(string key,string stamp,LocalReading result){
            if(window.Dispatcher.HasShutdownStarted)return;
            window.Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(()=>{
                if(paused||local==null||local.Mode==LocalMode.Rules)return;
                ApplyLocal(key,stamp,result);
            }));
        }
        internal void ApplyLocal(string key,string stamp,LocalReading result){
            var r=reports.FirstOrDefault(t=>t.RecordKey==key&&t.LocalStamp==stamp);
            if(r==null||stamp==""||archive.Deleted(r)||!Judgment.Complete(r)||r.Result.LocalApplied||
                result==null||!result.Valid())return;
            Outcome.Reset(r);
            r.Stats.Language=result;
            Judgment.WithLanguage(r);
            Outcome.Refresh(r,reports);
            // Enrich the existing slot only. Re-running the baseline here
            // would manufacture a new observation or relabel a later turn.
            archive.Observe(r);
            if(pinnedRecord!=null&&pinnedRecord.RecordKey==key&&pinnedRecord.At==r.At&&
                (!Warning(pinnedRecord)||Warning(r))&&(!Suspect(pinnedRecord)||Suspect(r))){
                pinnedRecord=r;staticPanel="";
            }
            if(window.IsVisible)Render();else redrawOnShow=true;
        }
        void LocalPanel(){
            Line(strictLocal?"本地回答核对 · 纯本地模式":"本地回答核对",white,13);
            var row=new StackPanel{Orientation=Orientation.Horizontal};panel.Children.Add(row);
            string[] labels={"自动","基础","语义","完整"};
            string[] tips={"按内存自动选择，首次使用按需下载组件","仅用本机规则，不下载模型","语义匹配，组件约 37 MB","语义与推断，组件合计约 161 MB"};
            for(int i=0;i<labels.Length;i++){
                var mode=(LocalMode)i;
                var b=ActionButton(labels[i],()=>{if(local!=null){local.SetMode(mode);Render();}},row);
                b.Tag="local-"+i;b.ToolTip=strictLocal?"只使用已经安装的组件，缺少组件时回退":tips[i];b.MinWidth=55;
                bool selected=(local==null?LocalMode.Auto:local.Mode)==mode;
                b.Foreground=selected?mint:white;
                if(selected)b.Background=ColorOf("#153C32");
            }
            localStatus=Line(local==null?"预览 · 不加载模型":local.Status,mint,12);
            localStatus.ToolTip="只在本机运行。检测到游戏或全屏、可用内存不足或空闲约 75 秒后释放模型。排队内容仅在内存中暂存。";
            Line(strictLocal?"仅使用本机已有模型和额度记录。已停用组件下载、账号刷新和公开样本同步。":"首次按需下载约 37 / 161 MB。基础模式免下载。游戏、全屏或内存紧张时自动让出资源。",muted,11.5);
            var retry=ActionButton("重新检查组件",()=>{if(local!=null){local.Retry();RefreshStatus();}});
            retry.ToolTip=strictLocal?"仅校验已有组件，不联网。":"校验已下载的文件，仅补齐损坏或缺少的组件。";
            retry.Tag="local-retry";
        }
        void LocalDetails(Metrics m){
            if(m.Facts!=null)Field("数字核对",m.Facts.Reason,m.Facts.Failed>0?danger:mint,
                "只检查明确给出的比例或原材料中同名、同单位的数值。不能验证原始数据本身。");
            var review=m.Checks;
            if(review!=null&&review.Valid()){
                if(review.Asked!=0){
                    string missing=OpenTasks.Names(review.Missing);
                    Field("回答要点",review.Coverage+(missing==""?"":" · 待核对 "+missing),missing==""?white:muted,
                        "识别到 "+OpenTasks.Names(review.Asked)+(review.Carried!=0?"，含前文任务":"")+"。只检查回应范围，未提及不等同于未实现。");
                }
                if(review.Total!=0)Field("本地核验",review.Detail,review.Failed>0?danger:mint,
                    "显示相符数和核验数。文件、链接和数字只核对对应声明，不能验证整份内容。");
                if(review.History>0)Field("前文对照",review.History+" 个同名字段",review.Errors[AnswerChecks.Material]>0?danger:white);
            }
            if(m.Citations>0)Field("引文追踪",m.Citations+" 个网址 · 其中 "+m.CitedPages+" 个有页面内容",white,
                "与本轮已成功的检索结果核对。出现网址不能证明引用的结论正确。");
            if(m.PreviewRead>0)Field("查看记录",m.PreviewRead+" 张项目内图片"+(m.PreviewFiles>0?" · "+m.PreviewFiles+" 张与链接一致":""),white,"只能确认本轮有查看记录，无法证明渲染或排版正确。");
            if(m.Written>0)Field("文件属性",m.Written+" 个非空文件在本轮写入",white,"仅查看项目内本地文件的大小和写入时间，不读取正文。");
            var v=m.Language;
            if(v==null||!v.Valid())return;
            Field(v.Mode==2?"本地复核":"本地语义",v.Summary+(v.Clipped?" · 节选":"")+(v.Inferences>0?" · 推断 "+v.Inferences+" 次":""),v.Concern?danger:white,
                "检查主题相关性和可能的矛盾。主题匹配不计为事实通过，模型输出不单独触发降智报警。");
            if(v.Required!=v.Addressed&&!v.Copied)
                Field("未提及",LocalDirectives.Names(v.Required&~v.Addressed),muted,"只检查回复有没有回应这些约束，无法据此判定软件功能没有实现。");
            if(v.Compared>0)Field("原文对照",v.Compared+" 处 · 支持 "+v.Supported+" · 冲突 "+v.Conflict,v.Conflict>0?danger:muted,
                "只对照用户给出的陈述，未把选中的历史回复当作事实来源。");
            if(v.CitedPairs>0)Field("引用对照",v.CitedPairs+" 组 · 支持 "+v.CitedAgreement+" · 冲突 "+v.CitedConflict,v.CitedConflict>0?danger:muted);
            if(v.InternalChecks>0)Field("前后一致",v.InternalConflict>0?v.InternalConflict+" 处可能矛盾":"已对照 "+v.InternalChecks+" 组陈述",v.InternalConflict>0?danger:muted);
        }
    }
}
