using System;
using System.Linq;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Lens {
    internal partial class LensApp {
        static string SummaryReason(Report r){
            if(r.Result.Basis!="")return r.Result.Basis;
            return BriefReason(r);
        }
        internal static string BriefReason(Report r){
            var d=r.Result;
            if(r.SavedReason!=null)return r.SavedReason;
            if(r.Live)return "回复完成后自动判断";
            if(r.Partial)return "回复不完整，暂不评分";
            if(d.Risk<0&&d.Verdict=="证据不足"&&!Warning(r)){
                if(r.MetadataOnly)return "只收到消息标记，暂时无法校验正文";
                if(r.Source=="桌面"||r.Source=="网页")
                    return r.Identity.Best==null?"只读到文本，缺少可核验的答案":"已识别型号，缺少可核验的答案";
                if(r.Source=="Codex"&&d.Count<5)return "缺少可核验的答案，同类记录不足 5 条";
            }
            if(r.FormatOnly)return "自测格式异常，无法核对答案";
            if(r.TestScore>=0)return d.Reason;
            if(d.Verdict=="校验异常"||d.Verdict=="本条校验通过"){
                var note=(r.Detail??"").Split('\n').LastOrDefault(x=>x!=""&&!x.Contains("冲突事件"));
                if(!String.IsNullOrEmpty(note)&&note.Length<=42)return note.TrimEnd('。');
            }
            if(d.Verdict=="暂无法判断"&&r.Source=="桌面"&&r.Identity.Best==null)
                return "只读到文本，缺少可核验的答案";
            if(d.Verdict=="型号有冲突")return "响应与其他型号标记不一致";
            if(d.Verdict=="需核对型号")return r.Mixed?"本轮有多个型号，不能只看最后一次调用":"调用型号有差异，尚不能确定降档";
            if(d.Verdict=="正常"&&r.Stats.CheckExit==0)
                return r.Stats.CheckType+(r.Stats.CheckType.EndsWith("检查")?"脚本正常退出":"命令通过")+"，其他内容未核验";
            return d.Reason.Replace("，点开核对具体依据。","").Replace("。点开核对具体依据。","").TrimEnd('。');
        }

        static string Number(double v){
            return v<0?"—":v.ToString("#,0.#",CultureInfo.InvariantCulture);
        }
        static string Seconds(double ms){
            return ms<0?"—":(ms/1000).ToString("0.00",CultureInfo.InvariantCulture)+" s";
        }
        static string Elapsed(long ms){
            if(ms<60000)return Seconds(ms);
            return (ms/60000)+"分"+(ms/1000%60).ToString("00")+"秒";
        }
        static TextBlock Cell(Grid row,int col,string text,Brush color,bool value,string tip=null){
            var label=new TextBlock{Text=text,Foreground=color,FontSize=value?13:12,
                VerticalAlignment=VerticalAlignment.Center,TextAlignment=value?TextAlignment.Right:TextAlignment.Left,
                FontWeight=value?FontWeights.SemiBold:FontWeights.Normal,ToolTip=tip};
            Grid.SetColumn(label,col);
            row.Children.Add(label);
            return label;
        }
        void Field(string name,string value,Brush color=null,string tip=null){
            var line=new Grid{Margin=new Thickness(1,2,3,5)};
            line.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(77)});
            line.ColumnDefinitions.Add(new ColumnDefinition());
            Cell(line,0,name,muted,false);
            var text=Cell(line,1,value,color??white,true,tip??value);
            text.TextWrapping=TextWrapping.Wrap;
            text.TextTrimming=TextTrimming.None;
            text.LineHeight=19;
            panel.Children.Add(line);
        }
        void Pair(string first,string a,string second,string b,string aTip=null,string bTip=null){
            var row=new Grid{Margin=new Thickness(1,4,3,4)};
            foreach(double width in new double[]{0,0,18,0,0})
                row.ColumnDefinitions.Add(new ColumnDefinition{Width=width>0?new GridLength(width):new GridLength(1,GridUnitType.Star)});
            Cell(row,0,first,muted,false);
            Cell(row,1,a,white,true,aTip??a);
            Cell(row,3,second,muted,false);
            Cell(row,4,b,white,true,bTip??b);
            panel.Children.Add(row);
        }
        static string ToolMetric(Decision d,Func<Sample,double> pick,Func<double,string> format,string note){
            var peers=d.Peers.Select(pick).Where(n=>n>=0).ToArray();
            return peers.Length<3?note:note+"\n"+peers.Length+" 条可比记录中位数  "+format(Baseline.Median(peers));
        }
        static string Speed(double rate){return rate<0?"—":rate.ToString("0.0",CultureInfo.InvariantCulture)+" t/s";}
        // Only one copy of the best available name. The attribution source
        // stays on screen and the diagnostic score never changes risk scoring.
        internal static int DisplayModelScore(Report r){
            if(r.Identity.Best!=null)return r.IdentityScore;
            if(r.Live&&!r.HasRequest&&r.ProgressModel!=""&&r.ProgressMessages>0)
                return (int)Math.Floor(Identity.EventRank*r.ProgressMessages/(r.ProgressMessages+2.0));
            if(!r.HasRequest||r.Mixed)return 0;
            var a=r.Requests;
            // Request-only support is capped below a final-message event.
            // Missing attempts or failures dilute it. One unit is reserved
            // for the missing final message. These are points, not odds.
            double observed=Math.Max(r.Stats.Calls,(double)a.Completed+a.Failed+a.Cancelled);
            return (int)Math.Floor(Identity.EventRank*(double)a.Completed/(observed+1.0));
        }
        static Brush ModelTint(Report r){
            if(r.Identity.Conflict||r.Mixed||r.RequestDiff||r.Fallback)return danger;
            if(r.Partial)return muted;
            return r.HasRequest||r.Identity.Best!=null||r.Live&&r.ProgressModel!=""?mint:muted;
        }
        void ModelFields(Report r){
            var id=r.Identity;var best=id.Best;
            Field("所选模型",String.IsNullOrEmpty(r.Selection)?"未公开":r.Selection);
            string tip=id.Describe();
            string source=best==null?"":best.Channel=="event"?"最终事件":best.Channel=="response"?"响应字段":
                best.Channel=="route"?"路由终点":best.Channel=="label"?"使用标记":"页面标记";
            string observed="";
            if(r.HasRequest){
                observed=String.Join("、",r.Requests.Models.Take(2));
                if(r.Requests.Models.Length>2)observed+=" 等 "+r.Requests.Models.Length+" 个";
                tip+="\n成功调用  "+String.Join("、",r.Requests.Models);
            }
            if(best!=null){
                if(r.HasRequest&&!r.RequestDiff&&!r.Mixed)source+=r.SomeRequests?" + 部分调用":" + 调用";
                bool routeOnly=best.Channel=="route"&&(!r.HasRequest||r.RequestDiff||r.Mixed);
                Field(routeOnly?"路由型号":"调用模型",best.Value,ModelTint(r),tip);
                if(r.Mixed||r.RequestDiff)Field("同轮调用",observed,danger,tip);
            }else if(r.HasRequest){
                Field("调用模型",observed,ModelTint(r),tip);
                source=r.Mixed?"多个型号":r.SomeRequests?"部分调用":"成功请求";
            }else if(r.Live&&r.ProgressModel!=""){
                source="过程事件";
                tip="本轮 "+r.ProgressMessages+" 个消息事件的型号相同。等待最终消息。";
                Field("过程型号",r.ProgressModel,mint,tip);
            }else{
                source=r.Selection==""?"暂无证据":"仅有所选型号";
                if(r.Live){Field("调用模型","等待首次回调",muted);return;}
            }
            var score=DisplayModelScore(r);
            Field("型号置信度",source+"  ·  "+score+"/100",best!=null&&best.Channel=="event"?mint:ModelTint(r),
                "对单条型号归属的证据评分，和降智判断置信度分开计算。\n"+tip);
            var others=id.OtherModels;
            if(others.Length>0)Field("其他标记",String.Join("、",others.Take(2)),danger,tip);
            if(id.RouteKind!=""||r.Fallback){
                string path=(id.From!=""?id.From:"未知")+" → "+(id.To!=""?id.To:"未知");
                Field(r.Fallback?"明确回退":"路由改派",id.From==""&&id.To==""?"目标未公开":path,
                    r.Fallback||id.RouteConflict?danger:muted);
            }else if(r.Source=="Codex"||id.ResponseField)Field("路由","未见明确改派或回退",muted);
        }
        void ShowAudit(Report r){
            var v=r.Result.Audit;
            if(v==null||r.Live||r.Partial)return;
            int total=v.Passed+v.Pending+v.Failed;
            if(total>0){
                int requested=total-v.Observed,failed=v.Failed-(v.Observed-v.ObservedPass);
                if(requested>0){
                    string value=(v.Passed-v.ObservedPass)+"/"+requested+" 通过"+(failed>0?" · "+failed+" 未过":"")+(v.Pending>0?" · "+v.Pending+" 缺证":"");
                    Field("任务验收",value,failed>0?danger:v.Pending>0?white:mint,v.Summary+"\n只统计能识别的明确要求。");
                }
                if(v.Observed>0)Field(v.FileEvents==v.Observed?"文件记录":"实测记录",v.FileEvents==v.Observed?(v.ObservedPass==v.Observed?"已核对 "+v.FileEvents+" 项":"有记录冲突"):v.ObservedPass+"/"+v.Observed+" 通过",v.ObservedPass<v.Observed?danger:v.FileEvents==v.Observed?white:mint,
                    v.Summary+"\n仅核对本轮命令结果或交付链接对应的文件改动，不能证明所有功能正确。");
                if(v.Failed>0||v.Pending>0){
                    string line=(v.Failed>0?"未过 "+v.FailedNames:"")+(v.Failed>0&&v.Pending>0?" · ":"")+(v.Pending>0?"缺证 "+v.PendingNames:"");
                    Field("待核对",line.Length>26?line.Substring(0,25)+"…":line,v.Failed>0?danger:muted,v.Summary);
                }
            }
            if(v.Compressed)Field("上下文","已压缩 · 前文对照暂停",muted);
            else if(v.Carried>0)Field("前文要求",v.CarriedNames+(v.Broken>0?" · "+v.Broken+" 项未满足":""),
                v.Broken>0?danger:white,"同一会话内最近 7 天、最多 20 轮的明确持续要求。临时指令优先。");
            if(!String.IsNullOrEmpty(v.Reasked))Field("重复询问","前文已提供"+v.Reasked,white,"只记住信息类别。再次询问也可能是确认，不单独计入风险。");
            else if(v.Reminder&&v.Carried==0&&!v.Compressed)Field("上下文","收到遗忘提醒",muted,"用户反馈不单独计入风险。");
            if(v.Projects>=2)Field(r.Source=="Codex"?"跨项目":"跨会话",v.Aligned+"/"+v.Projects+" 异常"+(v.Discounted>0?" · 合并 "+v.Discounted+" 条":" · 30 分钟"),v.Cluster?danger:muted,v.ProjectNote);
        }
        void ShowBehavior(Report r){
            var b=r.Result.Behavior;
            if(b==null||r.Live||r.Partial)return;
            var w=r.Stats.Work;
            if(w!=null&&b.WorkTip!=""){
                if(w.Conflicts>0)Field("执行记录",w.Conflicts+" 项与退出状态冲突",danger,b.WorkTip);
                if(w.Reported>0)Field("测试报告",w.PassedCases+" 通过 · "+w.FailedCases+" 失败"+(w.SkippedCases>0?" · "+w.SkippedCases+" 跳过":""),
                    w.FailedCases+w.Conflicts>0?danger:mint,b.WorkTip);
                if(w.NoRuns>0)Field("无效检查",w.NoRuns+" 次未执行"+(w.SkippedOnly>0?" · 跳过 "+w.SkippedOnly+" 项":"或全跳过"),muted,b.WorkTip);
                if(w.OtherProject>0)Field("其他目录",(w.OtherProject-w.OutsideFailed)+"/"+w.OtherProject+" 通过 · 已排除",muted,
                    "按执行目录和命令去重，不能代表当前项目。");
                if(w.Comparable&&b.FirstTotal>0){
                    string rate=b.RecentChecks>1?" · 近 "+b.RecentChecks+" 轮 "+BehaviorReview.Rate(b.FirstGood,b.FirstTotal)+"%":"";
                    if(b.FirstDrop)rate=" · "+b.OlderRate+"% → "+b.NewRate+"%";
                    Field("首次通过",w.FirstPass+"/"+w.Sets+" 项"+rate,b.FirstDrop?danger:white,b.WorkTip);
                    if(w.DocsAfter>0&&w.DocsAfter==w.Superseded)Field("未复验",w.PassedBeforeDocs+" 项曾通过 · 仅见文档改动",muted,b.WorkTip);
                    else if(w.Superseded>0)Field("未复验",w.Superseded+" 项检查后又有改动",muted,b.WorkTip);
                    if(w.Failed>0&&w.Sets-w.Superseded>1)
                        Field("仍未通过",w.Failed+"/"+(w.Sets-w.Superseded)+" 项",danger,b.WorkTip);
                    if(w.Rework+w.Retried>0)
                        Field("返工记录",(w.Rework>0?"改动复测 "+w.Rework+" 次":"")+
                            (w.Rework>0&&w.Retried>0?" · ":"")+(w.Retried>0?"直接重试 "+w.Retried+" 次":""),white,b.WorkTip);
                }else if(w.PassedBeforeDocs>0)Field("未复验",w.PassedBeforeDocs+" 项曾通过 · 仅见文档改动",muted,b.WorkTip);
                else if(w.NoRuns==0&&w.Conflicts==0&&(w.OtherProject==0||w.Expected||w.Overflow||w.Preflight>0||w.Excluded>0))Field("首次通过",w.Expected?"预期失败，已排除":w.Overflow?"记录不全，已排除":
                    w.Preflight>0?"仅有改动前检查":"环境干扰，已排除",muted,b.WorkTip);
            }
            if(b.FollowUp&&r.Result.Signals.Feedback==0)Field("本轮任务","用户反馈后复核",muted,"检测到前一轮的纠错反馈，未计为本轮失分。");
            if(b.Reference>0){
                string state=b.Shift?"持续变化":b.Changed>=2?"单次变化":"接近";
                Field("行为指纹",state+(b.Broad?" · 近似参考 ":" · 对照 ")+b.Reference+" 条",b.Shift?white:muted,b.StyleTip);
            }
        }
        string expandedRecord="";
        void ShowDetails(Report r){
            var m=r.Stats;var d=r.Result;
            if(Judgment.Complete(r)){
                var reason=SummaryReason(r);
                string tip=d.SupportText;
                string detail=BriefReason(r);
                if(detail!=""&&detail!=reason&&detail!=tip)tip+="\n"+detail;
                bool problem=Suspect(r)||r.Fail>0||m.CheckExit>0||d.Audit!=null&&d.Audit.Failed>0||
                    m.Claims!=null&&m.Claims.Conflict>0||m.Work!=null&&m.Work.Conflicts>0;
                Field("判断依据",reason,problem||m.Language!=null&&m.Language.Concern?danger:white,tip);
            }
            var b=d.Behavior;
            bool more=Judgment.Complete(r)&&(m.Language!=null||m.Facts!=null||m.Checks!=null||m.Written>0||m.Citations>0||m.PreviewRead>0||d.Signals.Reviewed!=0||d.Trend!=""||d.Audit!=null||d.Signals.Feedback!=0||
                d.Signals.Shift||d.Signals.Adjustment!=0||m.Claims!=null&&(m.Claims.Missing>0||m.Claims.Conflict>0)||
                b!=null&&(b.Reference>0||b.FollowUp||b.WorkTip!="")||m.CommitMatch||m.TagMatch||m.NameMatches>0||m.ParsedDocuments>0);
            if(more){
                bool expanded=expandedRecord==r.RecordKey;
                var toggle=ActionButton(expanded?"收起核验明细":"展开核验明细",()=>{
                    expandedRecord=expanded?"":r.RecordKey;
                    Render();
                });
                toggle.Tag="evidence-toggle";
                toggle.HorizontalAlignment=HorizontalAlignment.Right;
                toggle.Background=Brushes.Transparent;
                toggle.Foreground=muted;
                toggle.FontSize=11.5;
                toggle.Padding=new Thickness(5,2,0,2);
                toggle.Margin=new Thickness(0,0,3,4);
                toggle.ToolTip=d.SupportText;
                if(expanded)EvidenceDetails(r);
            }
            if(r.Source!="手动")ModelFields(r);
            ShowParameters(r);
        }
        void EvidenceDetails(Report r){
            var m=r.Stats;var d=r.Result;
            LocalDetails(m);
            if(m.ParsedDocuments>0)Field("文档核对",m.ParsedDocuments+" 个 PDF 链接有解析记录",white,
                "本轮检查脚本在同项目的完整路径读到了页数。未核实文档内容和排版。");
            if(d.Trend!="")Field(d.Behavior!=null&&d.Behavior.FirstTotal>0?"最终结果":"同类核验",d.Trend,d.Decline?danger:white,d.TrendNote);
            if(m.CommitMatch||m.TagMatch||m.NameMatches>0)
                Field("输出核对",String.Join(" · ",new[]{m.CommitMatch?"提交号":"",m.TagMatch?"版本标签":"",
                    m.NameMatches>0?m.NameMatches+" 个文件名":""}.Where(v=>v!=""))+"相符",white,
                    "只与本轮成功命令的输出核对引用，无法证明功能正确或已发布。");
            var s=d.Signals;
            if(s.Feedback!=0)Field("反馈追踪",s.FeedbackNote,muted,"仅关联相邻轮次或明确选中的同会话回复，纠错不算本轮失分。");
            if(s.Reviewed!=0)Field("后续反馈",(Math.Abs(s.Reviewed)==2?"复测":"用户")+(s.Reviewed<0?"未通过":"确认")+" · 原分 "+s.EarlyScore,s.Reviewed<0?danger:mint,"保留当时分数。后续确认不能抵消直接核验失败。");
            if(s.Shift)Field("持续变化",s.Watch+" 次中 "+s.Losses+" 次明显失分",danger,s.Drift);
            if(s.Adjustment!=0)Field("历史校准",s.Pairs+" 组 · 证据分 "+(s.Adjustment>0?"+":"")+s.Adjustment,muted,s.Calibration);
            if(m.Claims!=null&&(m.Claims.Missing>0||m.Claims.Conflict>0)){
                var c=m.Claims;
                Field("完成声明",(c.Conflict>0?c.Conflict+" 项冲突":"")+(c.Conflict>0&&c.Missing>0?" · ":"")+(c.Missing>0?c.Missing+" 项缺证":""),
                    c.Conflict>0?danger:muted,c.Note);
            }
            ShowAudit(r);
            ShowBehavior(r);
            panel.Children.Add(new Border{Height=1,Background=dim,Opacity=.6,Margin=new Thickness(1,5,3,7)});
        }
        void ShowParameters(Report r){
            var m=r.Stats;var d=r.Result;var req=r.Requests;
            if(r.Source=="Codex"){
                panel.Children.Add(new Border{Height=1,Background=dim,Opacity=.6,Margin=new Thickness(1,6,3,6)});
                string count=req==null?"—":req.Completed+" 次";
                string info=req==null?"没有成功请求回调":"失败 "+req.Failed+" 次 · 取消 "+req.Cancelled+" 次";
                if(req!=null&&req.Time>0)info+="\n最近回调 "+new DateTime(req.Time,DateTimeKind.Utc).ToLocalTime().ToString("HH:mm:ss");
                Pair("推理模式",m.Mode==""?"—":m.Mode,"成功调用",count,null,info);
                if(req!=null&&(req.Failed>0||req.Cancelled>0))Field("其他调用","失败 "+req.Failed+" 次 · 取消 "+req.Cancelled+" 次",req.Failed>0?danger:muted);
                if(r.SomeRequests)Field("记录缺口",m.Calls+" 条用量记录，"+req.Completed+" 次成功回调",muted);
                if(!r.Live&&!r.Partial){
                    Pair("推理 Token",Number(m.Reason),"输出 Token",Number(m.Output),
                        ToolMetric(d,v=>v.Reason,Number,"整轮推理用量"),ToolMetric(d,v=>v.Output,Number,"整轮输出，含工具交互"));
                    Pair("首 Token",Seconds(m.First),"生成速度",Speed(m.Speed),
                        ToolMetric(d,v=>v.First,Seconds,"首个 Token 的延迟"),ToolMetric(d,v=>v.Speed,Speed,"最终回复每秒生成的 Token 数"));
                    if(m.Visible>=0||m.Duration>=0)
                        Pair("最终 Token",Number(m.Visible),"整轮耗时",Elapsed(m.Duration),"最终回复长度","含工具调用和等待时间");
                }
            }else if(!r.MetadataOnly&&m.Chars>0){
                Field("回复长度",Number(m.Chars)+" 字符",white,ToolMetric(d,v=>v.Size,Number,"本条回复的字符数"));
            }
            if(r.TestScore>=0&&!r.FormatOnly){
                Field("自测得分",r.TestScore+" / 5",r.TestScore==5?mint:danger,r.Detail);
            }
        }
    }
}
