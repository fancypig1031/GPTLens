using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace Lens {
    // Scoped to one actual transcript. Only typed values with opaque field
    // keys and intent bits survive a turn. Never learn facts from an answer.
    internal sealed class QuestionTrail {
        internal sealed class View {
            internal MeasureFacts.FieldSet Previous;
            internal EarlierFacts Claims;
            internal int Facets;
            internal bool Selection;
            internal string Target="";
        }
        sealed class Frame {
            internal int Order;internal long At;internal MeasureFacts.FieldSet Facts;internal EarlierFacts Claims;
        }
        readonly List<Frame> frames=new List<Frame>();
        string scope="",last="",lastContent="";
        long stamp;
        int turn,facets;
        View lastView;
        static readonly Regex Reset=LocalText.Re(@"换(?:一个|个|了)?(?:项目|问题|话题|需求|数据|任务|版本)|新(?:话题|项目|任务|数据集)|从头开始|无需沿用|忘掉|忽略(?:前|以|上|所)|取消(?:所有|之前)|(?:重新|另行)(?:开始|计算|设计)|以下为准|新口径|重置|改用|换成|换了|不再沿用|改了|更新配置|更新设备|撤回|作废|现在改|情况有变");
        static readonly Regex Refer=LocalText.Re(@"(?:刚才|之前|刚刚|上面|前面|前文|上文|上[一轮次条]|原来的|这些|同一|沿用|继续用|根据上述|以上(?:数据|材料|信息)|据此|这组|刚给|我给的|我提供|这台|我的电脑|本机)");
        static readonly Regex Carry=LocalText.Re(@"^(?:那|好[的吧]?[，, ]*|可以[，, ]*)?(?:请|请你|再|接着|你|帮我)?(?:继续(?:说|讲|做|分析|解释|刚才的|上次的)?|按(?:照)?(?:上[面述]|刚才|之前|前面|原来)(?:的)?(?:要求|问题|方式|格式|内容)?(?:继续|来|做)?|和上次一样|同上|照做|接着说|再来一次)[。！.! ]*$");
        static readonly Regex TurnId=LocalText.Re(@"\A[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}\z");
        static readonly Regex Selection=LocalText.Re(@"(?s)<response-annotations>\s*(\[[^\x00]{1,24000}?\])\s*</response-annotations>");
        // A selected passage identifies the target of explicit feedback.
        // It can focus topic retrieval but is never used as a source of truth.
        internal static string Selected(string raw,out string turn){
            turn="";
            if(String.IsNullOrEmpty(raw)||raw.Length>64000||!raw.StartsWith("# ")||!raw.Contains("## My request"))return "";
            try{
                var m=Selection.Match(raw);if(!m.Success)return "";
                var list=new JavaScriptSerializer{MaxJsonLength=25000,RecursionLimit=12}.DeserializeObject(m.Groups[1].Value) as object[];
                if(list==null||list.Length!=1)return "";
                var item=list[0] as Dictionary<string,object>;if(item==null)return "";
                string parent=item.Obj("source").Str("turnId");
                if(!TurnId.IsMatch(parent))return "";
                turn=parent;
                return LocalText.Cut(item.Str("text").Trim(),136);
            }catch(ArgumentException){}catch(InvalidOperationException){}catch(RegexMatchTimeoutException){}
            return "";
        }
        internal View Read(string id,DateTime time,string workspace,string raw,bool reset){
            string text=raw??"";
            string digest=Data.Hash(text.Length>64000?"over":text);
            if (!reset&&id!=""&&id==last&&scope==workspace&&digest==lastContent)return lastView;
            var v=new View();
            try{
                var q=LocalText.Prompt(text);
                long now=time.ToUniversalTime().Ticks;
                if(reset||id==last||scope!=workspace||now<stamp||now-stamp>TimeSpan.TicksPerDay||Reset.IsMatch(q)){
                    frames.Clear();facets=0;
                }
                last=id;lastContent=digest;scope=workspace;stamp=now;lastView=v;turn++;
                string parent;
                v.Selection=Selected(text,out parent)!="";
                if(v.Selection)v.Target=parent;
                frames.RemoveAll(f=>turn-f.Order>6||now-f.At>TimeSpan.TicksPerDay);
                if(q==""||q.Length>8192){facets=0;return v;}
                if(!reset&&!v.Selection&&Carry.IsMatch(q))v.Facets=facets;
                facets=OpenTasks.Goals(q)|v.Facets;
                bool changed=MeasureFacts.Rewrite.IsMatch(q);
                if(changed&&Regex.IsMatch(q,"纠正|更正|改成|改为|换成|上调|下调|修改|不再|调整为|改用|更新为|修正为"))frames.Clear();
                if(!reset&&!changed&&!v.Selection&&frames.Count>0&&Refer.IsMatch(q)){
                    v.Previous=new MeasureFacts.FieldSet();v.Claims=new EarlierFacts();
                    foreach(var frame in frames){
                        v.Claims.Merge(frame.Claims);
                        foreach(var key in frame.Facts.Ambiguous){v.Previous.Values.Remove(key);v.Previous.Ambiguous.Add(key);}
                        foreach(var kv in frame.Facts.Values)v.Previous.Add(kv.Key,kv.Value);
                    }
                }
                if(!changed&&!LocalText.QuotedTask(q)&&!q.Contains("\x60\x60\x60")){
                    var set=MeasureFacts.Extract(q);var claims=EarlierFacts.Collect(q);
                    if(set.Values.Count>0||set.Ambiguous.Count>0||!claims.Empty)
                        frames.Add(new Frame{Order=turn,At=now,Facts=set,Claims=claims});
                }
            }catch(ArgumentException){}catch(OverflowException){}catch(RegexMatchTimeoutException){}
            return v;
        }
    }
}
