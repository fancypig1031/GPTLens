using System;
using System.Text.RegularExpressions;

namespace Lens {
    internal static partial class MeasureFacts {
        // Two comparable inputs and a complete, unqualified selection. Require
        // identical metrics and an explicit direction in the question and reply.
        const string Actor=@"[a-z0-9\u4e00-\u9fff]{1,9}?";
        const string Attribute=@"用时|耗时|时长|延迟|费用|售价|价格|单价|成本|距离|长度|容量|内存|占用空间|通过率|准确率|正确率|覆盖率|成功率";
        const string Direction=@"快|慢|长|短|高|低|贵|便宜|大|小|远|近";
        static readonly Regex PairChoice=LocalText.Re(
            @"^(?:已知[，,：: ]|实测[，,：: ])?\s*(?<a>"+Actor+@")\s*(?<kind>"+Attribute+@")\s*(?:是|为|:|：)?\s*(?<x>"+Num+@"\s*"+Unit+@")\s*[，,、；;。]\s*"+
            @"(?<b>"+Actor+@")\s*\k<kind>\s*(?:是|为|:|：)?\s*(?<y>"+Num+@"\s*"+Unit+@")\s*[，,；;。]\s*(?:请问|请判断)?(?:谁|哪一?[个家项组种款台方])(?:的?\k<kind>)?更(?<dir>"+Direction+@")[?？。]?$");
        static readonly Regex Pick=LocalText.Re(@"^(?:(?:答案|结论|结果)(?:是|为|：|:)\s*)?(?<name>"+Actor+@")\s*更(?<dir>"+Direction+@")[！!。.]?$");
        static readonly Regex UnsureName=LocalText.Re("据说|听说|有人说|假定|假如|如果|假设|预期|可能|大致|实际|错误|以前|原来|之前|不是|应当|至少|不到|不超过|预计|大约|要求|估计|应该|[不未仅约]");
        static int Way(string kind,string dim,string d){
            string more,less;
            switch(kind){
                case "用时":case "耗时":case "时长":case "延迟":
                    if(dim!="秒")return 0;
                    more="长慢";less="短快";
                    if(kind=="延迟"){more+="高大";less+="低小";}
                    break;
                case "价格":case "售价":case "单价":case "费用":case "成本":
                    if(dim!="元")return 0;
                    more="高贵";less="低便宜";break;
                case "距离":case "长度":
                    if(dim!="米")return 0;
                    more="长";less="短";if(kind=="距离"){more+="远";less+="近";}break;
                case "内存":case "容量":case "占用空间":
                    if(dim!="字节")return 0;
                    more="大";less="小";break;
                default:if(dim!="%")return 0;more="高";less="低";break;
            }
            return more.Contains(d)?1:less.Contains(d)?-1:0;
        }
        static void CompareChoice(string question,string answer,CheckBag bag){
            if(!question.Contains("更")||!answer.Contains("更"))return;
            var ask=PairChoice.Match(question.Trim());if(!ask.Success)return;
            var pick=Pick.Match(answer.Trim());if(!pick.Success)return;
            string first=ask.Groups["a"].Value,second=ask.Groups["b"].Value,label=pick.Groups["name"].Value;
            string k=ask.Groups["kind"].Value;
            if(String.Equals(first,second,StringComparison.OrdinalIgnoreCase)||UnsureName.IsMatch(first+second)||label!=first&&label!=second)return;
            Value x,y;
            if(!Parse(ask.Groups["x"].Value,out x)||!Parse(ask.Groups["y"].Value,out y)||x.Dim!=y.Dim||x.Norm==y.Norm||Math.Max(x.Norm,y.Norm)>9007199254740991m)return;
            int dir=Way(k,x.Dim,ask.Groups["dir"].Value);
            if(dir==0||dir!=Way(k,x.Dim,pick.Groups["dir"].Value))return;
            bool leftBigger=x.Norm>y.Norm;
            bag.Mark(AnswerChecks.Calculation,leftBigger?K("choice",y,x):K("choice",x,y),
                (label==first)==(leftBigger==(dir>0)));
        }

        // Exact total, elapsed time and rate in a single assertion. Rounded or
        // hypothetical statements and incomparable quantities are excluded.
        const string TimeSpanUnit=@"毫秒|秒钟|分钟|小时|秒|ms|min";
        static readonly Regex Rate=LocalText.Re(
            @"^(?:本次|本轮|总共|共计|共|总计|累计)?\s*(?<action>传输|复制|写入|读取|下载|上传|备份|处理|录入|完成|打印|导出|行驶|跑|生产|售出|消耗)(?:了)?\s*(?<total>"+Num+@"\s*"+Unit+@")\s*[，,]\s*"+
            @"(?:花费|耗时|用时|历时)(?:为|了)?\s*(?<duration>"+Num+@"\s*(?:"+TimeSpanUnit+@"))\s*[，,]\s*"+
            @"(?:平均)?每(?<unit>秒钟|秒|分钟|小时)(?:\k<action>|为|是)?\s*(?<actual>"+Num+@"\s*"+Unit+@")$");
        static void UnitRate(string plain,CheckBag bag){
            foreach(var s in Statements.Split(plain)){
                if(s.Length>160||!s.Contains("每")||Skip.IsMatch(s))continue;
                var r=Rate.Match(s.Trim());if(!r.Success)continue;
                Value total,elapsed,actual;
                if(!Parse(r.Groups["total"].Value,out total)||!Parse(r.Groups["duration"].Value,out elapsed)||
                    !Parse(r.Groups["actual"].Value,out actual)||elapsed.Dim!="秒"||elapsed.Norm<=0||
                    total.Dim!=actual.Dim||total.Dim=="%"||total.Dim=="秒"||total.Dim=="分"||total.Dim.Contains("点")||
                    total.Norm>9007199254740991m||actual.Norm>9007199254740991m)continue;
                decimal expected=total.Norm*Amount("1",r.Groups["unit"].Value).Scale/elapsed.Norm/actual.Scale;
                if(expected!=actual.Raw&&Close(expected,actual))continue;
                bag.Mark(AnswerChecks.Calculation,K("rate",total,elapsed),expected==actual.Raw);
            }
        }
    }
}
