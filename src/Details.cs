using System;
using System.Linq;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Lens {
    internal partial class LensApp {
        // The verdict, confidence and one explanation remain visible in the
        // header. Never use ModelText here: it can fall back to a selection.
        static string ModelSummary(Report r){
            if(r.Live)return r.LiveStatus;
            if(r.Partial)return "回复未完成";
            if(r.Identity.Conflict)return "不同来源的型号有冲突";
            if(r.RequestDiff)return "成功调用与回复型号不同";
            if(r.Mixed)return "本轮调用了多个型号";
            if(r.SomeRequests)return "只收到部分调用记录";
            if(r.Identity.RouteKind!="")return r.Identity.RouteKind;
            if(r.HasRequest&&r.Identity.ExactTrace)return "最终消息与调用型号一致";
            if(r.HasRequest&&r.Identity.ResponseField)return "响应与调用型号一致";
            if(r.HasRequest)return "已读取成功调用";
            if(r.Identity.Best==null)return r.Selection==""?"没有型号记录":"仅有所选型号";
            if(r.Identity.ExactTrace&&!r.Identity.ResponseField)
                return "最终事件"+(r.Comparison==""?"":"  ·  "+r.Comparison);
            return r.Badge+(r.Comparison==""?"":"  ·  "+r.Comparison);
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
        void ShowDetails(Report r){
            var m=r.Stats;var d=r.Result;var req=r.Requests;
            if(!r.Live&&!r.Partial&&d.Trend!="")Field("同类核验",d.Trend,d.Decline?danger:white,d.TrendNote);
            if(r.Source!="手动")ModelFields(r);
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
