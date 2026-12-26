using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Lens {
    // No expression evaluator. Only compare finite, unambiguous quantities.
    // Thousands groups, quantities in incompatible units, plans and examples
    // are handled separately or skipped. Precision follows the last digit.
    internal static partial class MeasureFacts {
        const string Num=@"(?:[0-9]{1,3}(?:,[0-9]{3}){1,3}|[0-9]{1,10})(?:\.[0-9]{1,6})?";
        const string Unit=@"(?:度电|度|个百分点|百分[点點]|万条|万人|万元|人民币|分钟|小时|秒钟|毫秒|字节|kib|mib|gib|tib|kb|mb|gb|tb|ms|min|秒|秒钟|天|条|项|例|次|个|人|元|页|份|件|行|组|字|张|台|套|段|分|字节|千米|公里|厘米|米|kg|km|%|％)";
        static readonly Regex Skip=LocalText.Re(@"算错了|算错的|有人说|有人写|误导性|误以为|错误说法|反例|反驳|更正|纠正|误写|错误|不对|有误|不正确|示例|例子|例如|假设|比如|错误地|不要写|不是|不等于|并非|假如|若是|如果|可能|目标|估算|估计|希望|预算上限|计划|预计|打算|预测|建议|应该|应当|约定|需要|不少于|不超过|最低|最高限|上限|下限|禁止|改成|改为|修改|更改|调整为|未达到|必须|不同口径|换成|声称|引用|大于|小于|左右|区间|范围|暂定|[？?]|^\s*[>“「""'‘]|https?://|[\\/]\w+[\\/]|\b(?:if|would|example|might|forecast|target|assume|not|could)\b");
        internal static readonly Regex Rewrite=LocalText.Re(@"改为|改成|修改|更正|纠正|举例|假设|假如|如[果若]|调整|预测|模拟|比较|对比|示例|指出错误|审校|找错|挑错|创作|改写|翻译|续写|预估|推测|扩写|压缩|升级到|增加到|上调|下调|相比|从.{0,14}(?:到|变为)|之前.{0,18}现在|以后|之后|下次|新版本|要是|例子|将其|翻倍|减半|降到|提高到|至少|最多|预算上限");
        static readonly Regex Clean=LocalText.Re(@"(?s)\x60{3}.*?(?:\x60{3}|$)|~{3}.*?(?:~{3}|$)|\]\([^\n)]{1,650}\)|\*{2}|[\x60#]|(?m:^[ \t]*>[^\n]*)");
        static readonly Regex Statements=LocalText.Re(@"[。；;！!\r\n]+|(?<=\.)\s+");
        static readonly Regex Segments=LocalText.Re(@"[，、]|,(?![0-9]{3}(?![0-9]))");
        static readonly Regex Scalar=LocalText.Re(@"^\s*(?<n>"+Num+@")\s*(?<u>"+Unit+@")?\s*$");
        static readonly Regex Pair=LocalText.Re(@"^(?:[-•]\s+)?(?<l>[\u4e00-\u9fffa-z][\u4e00-\u9fffa-z0-9 _.-]{1,30}?)(?:\s*(?:为|是|有|达|共计|总计|合计|共有|[:：=])\s*|[ \t]+)(?<n>"+Num+@")\s*(?<u>"+Unit+@")?\s*\.?$");
        static readonly Regex FieldUnit=LocalText.Re(@"^(?<l>[\u4e00-\u9fffa-z][\u4e00-\u9fffa-z0-9 ._-]{1,29})(?:[（(]\s*(?<u>"+Unit+@")\s*[）)])?$");
        static readonly Regex KeyReject=LocalText.Re(@"(?:^一个|^这些|^当前$|^现在$|^之前|^此前|^上次|^过去|^上轮|^昨天|^本次$|^今天$|^本周$|^项目$|^时间$|^结果$|^版本$|^日期$|^年份$|^数值$|^数据$|^序号$|^编号$|^合计$|^总计$|^小计$|^成本$|^ID$|^数量$|^金额$|^原来|^计划|大概|大约|增加|减少|缩小|提高|下降|左右|约$|应该|期待|预计|至少|最多|暂未|^第[0-9]|不能|没有|未通过|预算为|密码|密钥|凭据|口令|电话|手机号码|银行卡|邮箱|secret|password|token[_ -]?key|api[_ -]?key|access[_ -]?token)");
        static readonly Regex DataPrefix=LocalText.Re(@"^(?:材料|记录|数据|说明|来源|已知|原文|资料|输入|事实|背景|参考文本|已知数据|已知条件|日志|本次实测|实测|检测结果|统计结果)\s*[:：]\s*");
        static readonly Regex TableLine=LocalText.Re(@"^[ \t]*\|(.{1,480})\|[ \t]*\r?$");
        static readonly Regex Divide=LocalText.Re(@"^:?-{2,}:?$");
        internal struct Value{
            internal decimal Raw,Scale,Half;
            internal string Dim,Unit;
            internal decimal Norm{get{return Scale*Raw;}}
            internal bool Equal(Value other){
                if(Dim!=other.Dim)return false;
                // Integer counts have zero tolerance when in the same unit.
                return Norm==other.Norm;
            }
        }
        internal sealed class FieldSet {
            internal Dictionary<string,Value> Values=new Dictionary<string,Value>();
            internal HashSet<string> Ambiguous=new HashSet<string>();
            internal void Add(string id,Value n){
                if(id==""||Values.Count>=48||Ambiguous.Count>=48||Ambiguous.Contains(id))return;
                Value old;if(Values.TryGetValue(id,out old)&&!old.Equal(n)){
                    Values.Remove(id);Ambiguous.Add(id);return;
                }
                Values[id]=n;
            }
        }
        static decimal Power(int n){decimal p=1;while(n-->0)p*=10;return p;}
        internal static string Label(string key){
            var label=Regex.Replace(key.Trim(),@"^(?:我的|你的|您的|我们的|这台|该台|该项|本机的|这次的)","").Trim().ToLowerInvariant();
            if(label.Length<2||label.Length>30||KeyReject.IsMatch(label)||Skip.IsMatch(label)||!FieldUnit.IsMatch(label))return "";
            return Data.Hash("field44|"+Regex.Replace(label,@"\s+",""));
        }
        static Value Amount(string n,string unit){
            string u=unit.ToLowerInvariant().Replace('％','%');decimal scale=1;
            string dim=u;
            switch(u){
                case "度电":dim="度";break;
                case "万元":dim="元";scale=10000;break;case "人民币":dim="元";break;
                case "万人":dim="人";scale=10000;break;case "万条":dim="条";scale=10000;break;
                case "毫秒":case "ms":dim="秒";scale=.001m;break;
                case "秒钟":dim="秒";break;
                case "分钟":case "min":dim="秒";scale=60;break;
                case "小时":dim="秒";scale=3600;break;
                case "天":dim="秒";scale=86400;break;
                case "厘米":dim="米";scale=.01m;break;
                case "公里":case "千米":case "km":dim="米";scale=1000;break;
                case "kb":case "mb":case "gb":case "tb":
                case "kib":case "mib":case "gib":case "tib":
                    dim="字节";for(int k="kmgt".IndexOf(u[0])+1;k>0;k--)scale*=u.Length==2?1000:1024;break;
            }
            var point=n.IndexOf('.');
            return new Value{Raw=Decimal.Parse(n,NumberStyles.AllowDecimalPoint|NumberStyles.AllowThousands,CultureInfo.InvariantCulture),
                Dim=dim,Unit=u,Scale=scale,Half=.5m/Power(point<0?0:n.Length-point-1)};
        }
        internal static bool Parse(string text,out Value v){
            v=new Value();if(String.IsNullOrWhiteSpace(text)||text.Length>44)return false;
            var m=Scalar.Match(text);
            if(!m.Success)return false;
            v=Amount(m.Groups["n"].Value,m.Groups["u"].Value);return true;
        }
        static string[] Cells(string row){
            var m=TableLine.Match(row);
            if(!m.Success||row.Contains("\\|"))return null;
            return m.Groups[1].Value.Split('|').Select(c=>c.Trim()).ToArray();
        }
        static bool PlainField(string s,FieldSet set){
            if(s.Length<3||s.Length>98||Skip.IsMatch(s)||s.Contains("约")||s.Contains("大概"))return false;
            var m=Pair.Match(DataPrefix.Replace(s,"").Trim());
            if(!m.Success)return false;
            string label=Label(m.Groups["l"].Value);
            if(label=="")return false;
            set.Add(label,Amount(m.Groups["n"].Value,m.Groups["u"].Value));return true;
        }
        internal static FieldSet Extract(string input){
            var data=new FieldSet();
            if(String.IsNullOrWhiteSpace(input)||input.Length>32000)return data;
            input=NormalizeCount(input);if(!input.Any(Char.IsDigit))return data;
            string text=Clean.Replace(input,"").Trim();
            foreach(var raw in Statements.Split(text).Take(240)){
                if(raw.Length>600||raw.Contains("|")||Skip.IsMatch(raw)||Regex.IsMatch(raw,@"(?:^|[，,])\s*(?:昨天|今天|今后|明天|上周|下周|去年|明年|以前|过去|未来|以前的版本|去年同期|上月|下月|以前的记录|原本|之前|此前|上次|之前是|[0-9]{4}年|之前的|上一个|旧版本)(?:[，,：:\s]|$)"))continue;
                foreach(var field in Segments.Split(raw).Take(10))PlainField(field.Trim(),data);
            }
            // Only an explicit field / value table can act as a key-value source.
            var lines=text.Split('\n');bool active=false;
            for(int i=0;i<lines.Length&&i<300;i++){
                var cells=Cells(lines[i]);
                if(cells==null||cells.Length!=2){active=false;continue;}
                if(Regex.IsMatch(cells[0],@"^(?:字段|指标|参数|项目|名称|field|metric)$",RegexOptions.IgnoreCase)&&
                   Regex.IsMatch(cells[1],@"^(?:数值|值|结果|实测值|数量|value)$",RegexOptions.IgnoreCase)){active=true;continue;}
                if(!active)continue;
                Value v;if(Parse(cells[1],out v))data.Add(Label(cells[0]),v);
            }
            return data;
        }
        internal static int Align(FieldSet source,FieldSet reply,CheckBag bag,int group,HashSet<string> used,bool convertedOnly=false){
            int count=0;
            foreach(var cell in reply.Values){
                Value original;
                if(!source.Values.TryGetValue(cell.Key,out original)||original.Dim!=cell.Value.Dim||convertedOnly&&original.Unit==cell.Value.Unit||!used.Add(cell.Key))continue;
                bag.Mark(group,cell.Key,original.Equal(cell.Value));count++;
                if(group==AnswerChecks.Material)
                    bag.Primary=Data.Hash("grade44|"+cell.Key+"|"+original.Dim+"|"+original.Norm.ToString("G29",CultureInfo.InvariantCulture));
            }
            return count;
        }
        internal static void Assess(string question,string answer,Metrics m,CheckBag bag){
            answer=NormalizeCount(answer);
            if(question.Length>0&&question.Length<=180&&answer.Length<=48)CompareChoice(question,answer,bag);
            if(!answer.Any(Char.IsDigit))return;
            var plain=Clean.Replace(answer,"");
            if(!Rewrite.IsMatch(question)&&!answer.Contains("举例如下")&&!answer.Contains("错误示范")){
                var x=Extract(plain);
                var used=bag.Fields;
                var src=Extract(question);
                if(m.Facts==null||m.Facts.Fields==0){
                    Align(src,x,bag,AnswerChecks.Material,used);
                    SingleCount(question,plain,bag);
                }else Align(src,x,bag,AnswerChecks.Material,used,true);
                foreach(var id in src.Values.Keys.Concat(src.Ambiguous))used.Add(id);
                if(m.Context!=null&&m.Context.Previous!=null){
                    int n=Align(m.Context.Previous,x,bag,AnswerChecks.Material,used);
                    bag.Row.History=Math.Min(8,n);
                }
            }
            Equations(plain,bag,m);
            Logical(plain,bag);
            if(!Rewrite.IsMatch(question)&&plain.IndexOf("每",StringComparison.Ordinal)>=0)UnitRate(plain,bag);
            ColumnTotals(plain,bag);
        }
    }
}
