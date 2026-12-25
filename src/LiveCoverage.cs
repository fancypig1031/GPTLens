using System;
using System.Collections.Generic;
using System.Linq;

namespace Lens {
    // The denominator is completed local Codex turns since this process opened.
    // Never count replayed history or a pending/aborted turn as newly observed.
    internal sealed class LiveCoverage {
        const int Field=1,Event=2,Hook=4,Route=8,Conflict=16;
        readonly Dictionary<string,int> rows=new Dictionary<string,int>();
        DateTime since;
        public LiveCoverage(DateTime started){since=started;}
        public void Reset(){since=DateTime.Now;rows.Clear();}
        public void See(Report r){
            if(r.Source!="Codex"||r.Live||r.Partial||!r.Stats.Finished||r.At<since||r.At>DateTime.Now.AddMinutes(2))return;
            rows[r.Id]=(r.Identity.ResponseField?Field:0)|(r.Identity.ExactTrace?Event:0)|
                (r.HasRequest?Hook:0)|(r.Identity.RouteKind!=""?Route:0)|
                (r.Identity.Conflict||r.Mixed||r.RequestDiff?Conflict:0);
        }
        public int Count {get{return rows.Count;}}
        public int CountRequests {get{return rows.Count(r=>(r.Value&Hook)!=0);}}
        public static string SinceFirstReceipt(IEnumerable<Report> reports){
            // Use the visible history only. Keep every later finished turn in
            // the denominator, including turns with no callbacks at all.
            var done=reports.Where(r=>r.Source=="Codex"&&!r.Live&&!r.Partial&&r.Stats.Finished).OrderBy(r=>r.At).ToList();
            int first=done.FindIndex(r=>r.HasRequest);
            if(first<0)return "";
            var rows=done.Skip(first).ToArray();
            return "\n\n自首条有调用记录的 Codex 回复起（当前列表）"+
                "\n消息级型号 "+rows.Count(r=>r.Identity.Best!=null)+" / "+rows.Length+
                "   有成功调用 "+rows.Count(r=>r.HasRequest)+" / "+rows.Length;
        }
        public string ReceiptStatus(Report latest){
            var a=latest.Requests;
            var when=new DateTime(a.Time,DateTimeKind.Utc).ToLocalTime();
            var prefix=when<since?"上次回调":"最新回调";
            string state=latest.Live?"生成中":latest.Identity.ExactTrace?"已匹配最终消息事件":
                latest.Identity.ResponseField?"已读到响应型号":latest.Stats.Finished?"已完成，缺少最终消息型号":"等待轮次结束";
            return prefix+"  "+when.ToString(when.Date==DateTime.Today?"HH:mm:ss":"MM/dd HH:mm")+
                "  ·  "+state+"\n该轮成功 "+a.Completed+" 次   失败 "+a.Failed+" 次   取消 "+a.Cancelled+" 次";
        }
        public string Summary(){
            if(rows.Count==0)return "本次 Codex  ·  等待新回复";
            int both=rows.Count(r=>(r.Value&(Event|Hook))==(Event|Hook));
            return "本次 Codex  ·  "+rows.Count+" 条新回复"+
                "\n响应或最终事件 "+rows.Count(r=>(r.Value&(Event|Field))!=0)+" / "+rows.Count+"   有成功调用 "+CountRequests+" / "+rows.Count+
                "\n响应字段 "+rows.Count(r=>(r.Value&Field)!=0)+"   改派/回退 "+rows.Count(r=>(r.Value&Route)!=0)+
                "\n事件匹配 "+rows.Count(r=>(r.Value&Event)!=0)+"   事件与调用都有 "+both+
                "\n仅配置或未知 "+rows.Count(r=>r.Value==0)+"   型号需核对 "+rows.Count(r=>(r.Value&Conflict)!=0);
        }
    }
}
