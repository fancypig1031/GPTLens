using System;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Globalization;

namespace Lens {
    internal static partial class MeasureFacts {
        static readonly Regex HanCount=LocalText.Re(@"(?<=[为是有共计达：:])(?<n>[零一二两三四五六七八九十百千]{1,11})(?=人|件|项|个|条|张|元|页|天|分钟|秒|次|台|份|组|例)");
        const string Han="零一二三四五六七八九";
        static string Canonical(int n){
            if(n==0)return "零";
            int scale=1000;var s=new StringBuilder();bool gap=false;
            for(int j=3;j>=0;j--,scale/=10){
                int k=n/scale%10;
                if(k==0){gap=s.Length>0;continue;}
                if(gap)s.Append("零");
                if(j!=1||k!=1||s.Length>0)s.Append(Han[k]);
                if(j>0)s.Append("十百千"[j-1]);
                gap=false;
            }
            return s.ToString();
        }
        internal static string NormalizeCount(string raw){
            if(raw.Length>32000||raw.Length<3)return raw;
            return HanCount.Replace(raw,h=>{
                string x=h.Value.Replace('两','二');
                int result=0,t=0;
                foreach(char c in x){
                    int i=Han.IndexOf(c);
                    if(i>=0){t=i;continue;}
                    if(c=='十'&&t==0)t=1;
                    result+=t*(c=='十'?10:c=='百'?100:1000);t=0;
                }
                result+=t;
                // Never guess what "二百三" means.
                return result>=0&&result<10000&&Canonical(result)==x?result.ToString(CultureInfo.InvariantCulture):h.Value;
            });
        }
        static readonly Regex TotalPeople=LocalText.Re(@"^(?:参与者|参会者|出席者|报名者|参与人数|参会人数|报名人数|参加者|出席人数|到场人数)(?:共有|总共|合计|为|是|共计|共)\s*(?<a>"+Num+@")\s*人[。！\s,，;；]*(?:请)?(?:简要|简短|仅|只)?(?:汇报|复述|说明|回答|告诉我|报出|给出|重述|列出|输出)(?:一下)?(?:总人数|人数|多少人|数量|总数)[。！. ]*$");
        static readonly Regex PeopleAnswer=LocalText.Re(@"^(?:共有|共计|合计|共|总共|总人数为|人数为|人数是|人数[:：])?\s*(?<a>"+Num+@")\s*人[。！. ]*$");
        static readonly Regex RatioAverage=LocalText.Re(@"(?:^|[，,：:\s])(?:在|共|过去|近|连续|这|最近)?\s*(?<days>1[0-9]|[1-9]|[2-9][0-9]|[1-9][0-9]{2})\s*(?<period>天|小时|周|个月|次|人|份)(?:内|中|里)?(?:共计|共|一共|总计|合计)?(?:完成|用时|收到|消费|消耗|发出|使用|耗用|处理|支付|花了|花费|支出|下载|上传|卖出|售出|收入|产出|产生|花费了)?\s*"+A+@"\s*[，,]\s*(?:平均每|每)(?<per>天|日|小时|周|月|次|人|份)(?:平均|均)?(?:完成|最多|用时|处理|使用|消耗|约为|为|约|是|[:：])?\s*"+C+End);
        static readonly Regex FullWeek=LocalText.Re(@"(?:^|[，,：:\s])(?:完整一周|整周|一周内|全周|上周|整整一周)(?:共计|共|一共|总计|合计)(?:完成|收到|消费|消耗|发出|使用|处理|花费|支付|支出|下载|上传|售出|收入)?\s*"+A+@"\s*[，,]\s*(?:平均每(?:天|日)|日均)(?:约为|为|约|是|[:：])?\s*"+C+End);
        static readonly Regex Compare=LocalText.Re(@"^(?:(?:比较|数值|判断|核对|结果|校验|对比|验证)[:：]\s*)?"+A+@"\s*(?<op>大于等于|小于等于|大于|小于|高于|低于|超过|>=|<=|>|<|≥|≤)\s*"+B+@"[。.\s]*$");
        static void Logical(string text,CheckBag b){
            foreach(var raw in Statements.Split(text).Take(190)){
                if(raw.Length<3||raw.Length>300||!raw.Any(Char.IsDigit)||raw.Contains("|")||SkipMath.IsMatch(raw)||
                   Regex.IsMatch(raw,@"最多|最少|工作日|节假日|累计至|均值约|约莫|去重|示例|估计|约数|例子|实则|反驳|错误|未必|不是|不等式|判断题|判断对错|假定|[？?]"))continue;
                string line=raw.Trim();
                foreach(var pattern in new[]{FullWeek,RatioAverage}){
                    if(!line.Contains("平均")&&!line.Contains("日均"))break;
                    var m=pattern.Match(line);
                    if(!m.Success||Skip.IsMatch(line))continue;
                    int n=7;
                    if(pattern==RatioAverage){
                        if(m.Groups["period"].Value.Replace("个","")!=m.Groups["per"].Value.Replace("日","天"))continue;
                        n=Int32.Parse(m.Groups["days"].Value,CultureInfo.InvariantCulture);
                    }
                    var x=Get(m,"a");var z=Get(m,"c");
                    if(n<2||x.Dim==""||x.Dim=="%"||x.Dim.Contains("点")||x.Dim!=z.Dim)continue;
                    decimal answer=x.Norm/n/z.Scale;
                    bool round=m.Value.Contains("约")||z.Half<.5m;
                    b.Mark(AnswerChecks.Calculation,K("mean/"+n,x,new Value()),round?Close(answer,z):answer==z.Raw);
                }
                var c=Compare.Match(line);if(!c.Success)continue;
                var lhs=Get(c,"a");var rhs=Get(c,"b");
                if(lhs.Dim!=rhs.Dim)continue;
                string op=c.Groups["op"].Value;
                bool ok;
                switch(op){
                    case "大于等于":case ">=":case "≥":ok=lhs.Norm>=rhs.Norm;break;
                    case "小于等于":case "<=":case "≤":ok=lhs.Norm<=rhs.Norm;break;
                    case "大于":case "高于":case "超过":case ">":ok=lhs.Norm>rhs.Norm;break;
                    default:ok=lhs.Norm<rhs.Norm;break;
                }
                b.Mark(AnswerChecks.Calculation,K("compare",lhs,rhs),ok);
            }
        }
        internal static void SingleCount(string question,string answer,CheckBag bag){
            if(question.Length>100||answer.Length>48||bag.Row.Checked[AnswerChecks.Material]!=0)return;
            var q=TotalPeople.Match(NormalizeCount(question.Trim()));var a=PeopleAnswer.Match(answer.Trim());
            if(q.Success&&a.Success)bag.Mark(AnswerChecks.Material,"single",Get(q,"a").Raw==Get(a,"a").Raw);
        }
    }
}
