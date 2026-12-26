using System;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Lens {
    internal static partial class MeasureFacts {
        const string A=@"(?<a>"+Num+@")\s*(?<ua>"+Unit+@")?";
        const string B=@"(?<b>"+Num+@")\s*(?<ub>"+Unit+@")?";
        const string C=@"(?<c>"+Num+@")\s*(?<uc>"+Unit+@")?";
        const string End=@"(?=[，,。；;！!）)\s]|$)";
        static readonly Regex Equation=LocalText.Re(@"(?:^|[=：:（(，, \t])"+A+@"\s*(?<op>[+＋×*÷/−\-])\s*"+B+@"\s*(?<op2>=|＝|≈|等于|约为)\s*"+C+End);
        static readonly Regex ConvertEq=LocalText.Re(@"(?:^|[：:（(，, \t])"+A+@"\s*(?<op2>=|＝|≈|等于|折合|相当于|即)\s*"+C+End);
        const string Change=@"(?<sign>增长|上涨|上升|增加|提高|提升|多了|降低|下降|减少|下跌|缩水|缩短|下降了|减少了|降幅|增幅|涨幅)";
        static readonly Regex Trend=LocalText.Re(@"(?:从|由|(?<![\d/.\-])(?=\d))\s*"+A+@"\s*(?:→|->|(?:变为|变成|增至|达到|升至|降至|到|至))\s*"+B+@"\s*(?:[，,(（]\s*(?:(?:相比之下|一共|总共|相对|净|实际|即|约|共|累计|绝对)\s*){0,2})"+Change+@"(?:了|为|约|是|达|大约|[:：]){0,2}\s*"+C+End);
        static readonly Regex PartOf=LocalText.Re(@"(?:^|[，,：:\s])(?:共|共有|总计|一共|合计|总共)?\s*"+A+@"\s*(?:中|里面|当中|[，,]\s*其中)\s*(?:有|共)?\s*"+B+@"\s*[，,（(]?\s*(?:约占|占比|占总数|占|比例|通过率|覆盖率)(?:约为|为|约|是|[:：])?\s*"+C+End);
        static readonly Regex SkipMath=LocalText.Re(@"[=≈]\s*[+-]|\.\.\.|[±~～]|四舍五入前|误算|反例|错误示范|不要写|写错|据说|例子|前提|示意|大致|区间|总预算|先按|结果不对|并不|不相等|不正确|有误|不成立|公式错误|做不到|不是|并非|否定|以.*为例");
        static readonly Regex Down=LocalText.Re(@"下降|降低|减少|下跌|降幅|缩水|缩短");
        static bool Close(decimal value,Value c){return Math.Abs(value-c.Raw)<=c.Half;}
        static Value Get(Match m,string field){return Amount(m.Groups[field].Value,m.Groups["u"+field].Value);}
        static bool BindUnits(ref Value a,ref Value b){
            if(a.Dim==""&&b.Dim!=""){
                a.Dim=b.Dim;a.Unit=b.Unit;a.Scale=b.Scale;
            }else if(b.Dim==""&&a.Dim!=""){
                b.Dim=a.Dim;b.Unit=a.Unit;b.Scale=a.Scale;
            }
            return a.Dim==b.Dim;
        }
        static bool NumericTrend(Value a,Value b,Value c,string verb,out bool ok){
            ok=false;
            if(!BindUnits(ref a,ref b))return false;
            var delta=b.Norm-a.Norm;
            if(Down.IsMatch(verb))delta=-delta;
            if(c.Dim=="个百分点"||c.Dim=="百分点"){
                if(a.Dim!="%")return false;ok=Close(delta,c);
            }else if(c.Dim=="%"){
                // A rate changing "by X%" is ambiguous without an explicit
                // relative qualifier. Do not silently reinterpret it as pp.
                if(a.Norm==0||a.Dim=="%")return false;
                ok=Close(delta/a.Norm*100,c);
            }else if(a.Dim==c.Dim){
                ok=Close(delta/c.Scale,c);
            }else return false;
            return true;
        }
        static string K(string op,Value x,Value y){
            return op+"|"+x.Norm.ToString("G29",System.Globalization.CultureInfo.InvariantCulture)+x.Dim+"|"+y.Norm.ToString("G29",System.Globalization.CultureInfo.InvariantCulture)+y.Dim;
        }
        static void Equations(string text,CheckBag b,Metrics m){
            foreach(string raw in Statements.Split(text).Take(220)){
                if(raw.Length<4||raw.Length>500||!raw.Any(Char.IsDigit)||Skip.IsMatch(raw)||SkipMath.IsMatch(raw)||raw.Contains("|"))continue;
                // Refuse to match the tail of a multi-step equation or a date.
                string line=raw.Trim();
                foreach(Match hit in Trend.Matches(line)){
                    var x=Get(hit,"a");var y=Get(hit,"b");var z=Get(hit,"c");bool ok;
                    if(NumericTrend(x,y,z,hit.Groups["sign"].Value,out ok))
                        b.Mark(AnswerChecks.Calculation,K("delta",x,y),ok);
                }
                foreach(Match hit in PartOf.Matches(line)){
                    var x=Get(hit,"a");var y=Get(hit,"b");var z=Get(hit,"c");
                    if(x.Norm>0&&x.Dim!=""&&x.Dim==y.Dim&&z.Dim=="%")
                        b.Mark(AnswerChecks.Calculation,K("/",y,x),Close(y.Norm/x.Norm*100,z));
                }
                if(Regex.Matches(line,@"(?:[≈=＝]|等于|约为)").Count>1)continue;
                foreach(Match h in ConvertEq.Matches(line)){
                    var x=Get(h,"a");var z=Get(h,"c");
                    if(x.Dim==""||x.Dim!=z.Dim||x.Unit==z.Unit)continue;
                    if(Regex.IsMatch(line.Substring(0,h.Index),@"[+\-×−*/÷=\d]\s*$"))continue;
                    b.Mark(AnswerChecks.Calculation,K("convert",x,new Value()),h.Groups["op2"].Value=="≈"?Close(x.Norm/z.Scale,z):x.Norm==z.Norm);
                }
                foreach(Match h in Equation.Matches(line)){
                    string start=line.Substring(0,h.Index).TrimEnd();
                    if(Regex.IsMatch(start,@"[+\-×−*/÷=\d.]\s*$")||Regex.IsMatch(line.Substring(h.Index+h.Length),@"^\s*[+×−*/÷=\-]"))continue;
                    var x=Get(h,"a");var y=Get(h,"b");var z=Get(h,"c");
                    string op=h.Groups["op"].Value.Replace("＋","+").Replace("−","-").Replace("×","*").Replace("÷","/");
                    decimal expected;
                    if(op=="+"||op=="-"){
                        if(x.Dim!=y.Dim||x.Dim!=z.Dim||z.Dim=="%")continue;
                        expected=(op=="+"?x.Norm+y.Norm:x.Norm-y.Norm)/z.Scale;
                    }else if(op=="/"){
                        if(y.Norm==0)continue;
                        if(z.Dim=="%"&&x.Dim==y.Dim){
                            if(m.Facts!=null&&m.Facts.Ratios>0)continue;
                            expected=x.Norm/y.Norm*100;
                        }else if(x.Dim==y.Dim&&z.Dim=="")expected=x.Norm/y.Norm;
                        else if(y.Dim==""&&x.Dim==z.Dim)expected=x.Norm/y.Norm/z.Scale;
                        else continue;
                    }else{
                        if(x.Dim=="%"||y.Dim=="%"){
                            var ratio=x.Dim=="%"?x:y;var scalar=x.Dim=="%"?y:x;
                            if(scalar.Dim!=z.Dim||scalar.Dim=="%")continue;
                            expected=scalar.Norm*(ratio.Raw/100)/z.Scale;
                        }else{
                            if(x.Dim!=""&&y.Dim!=""||(x.Dim!=""?x.Dim:y.Dim)!=z.Dim)continue;
                            expected=x.Norm*y.Norm/z.Scale;
                        }
                    }
                    bool approximate=h.Groups["op2"].Value=="≈"||h.Groups["op2"].Value=="约为"||z.Dim=="%";
                    b.Mark(AnswerChecks.Calculation,K(op,x,y),approximate?Close(expected,z):expected==z.Raw);
                }
            }
        }

        // Only explicit additive columns with one final total. Counts, money
        // and durations can add; percentages, row indices and prices cannot.
        static readonly Regex SumLabel=LocalText.Re(@"^(?:数量|金额|实付金额|人数|人次|件数|费用|支出|收入|销量|销售额|总价|金额合计|数目|条数|耗时|用时|成本|工时|页数|次数|单数|字数|文件数|样本数|count|amount|total|cost)$");
        static readonly Regex LastRow=LocalText.Re(@"^(?:合计|总计|总和|共计|总共|total)$");
        static readonly Regex Subtotal=LocalText.Re(@"小计|累计|汇总|合计|总计|预估|约|示例|其中|另计|税后|减免|折后|净值|总量|含税|去重|平均|比例|占比|百分|备注|合并");
        static void ColumnTotals(string text,CheckBag b){
            if(!text.Contains("|")||!LastRowCandidate.IsMatch(text))return;
            var lines=text.Split('\n');
            for(int i=0;i<Math.Min(lines.Length-4,260);i++){
                var header=Cells(lines[i]);if(header==null||header.Length<2||header.Length>10)continue;
                var bar=Cells(lines[i+1]);
                if(bar==null||bar.Length!=header.Length||bar.Any(c=>!Divide.IsMatch(c)))continue;
                if(i>0&&Skip.IsMatch(lines[i-1]))continue;
                var rows=new List<string[]>();
                for(int n=i+2;n<lines.Length&&n<i+84;n++){
                    var cells=Cells(lines[n]);if(cells==null)break;
                    if(cells.Length!=header.Length){rows.Clear();break;}rows.Add(cells);
                }
                if(rows.Count<3||!LastRow.IsMatch(rows.Last()[0])||rows.Take(rows.Count-1).Any(r=>r[0]==""||LastRow.IsMatch(r[0])||Subtotal.IsMatch(r[0])))continue;
                if(rows.Select(r=>r[0]).Distinct().Count()!=rows.Count)continue;
                for(int j=1;j<header.Length;j++){
                    var name=FieldUnit.Match(header[j]);if(!name.Success||!SumLabel.IsMatch(name.Groups["l"].Value.Trim()))continue;
                    var group=new List<Value>();
                    foreach(var row in rows){
                        Value v;if(!Parse(row[j],out v)||v.Dim=="%"||v.Dim.Contains("点"))break;
                        group.Add(v);
                    }
                    if(group.Count!=rows.Count||group.Any(v=>v.Dim!=group[0].Dim))continue;
                    decimal nsum=group.Take(group.Count-1).Sum(v=>v.Norm);
                    b.Mark(AnswerChecks.Calculation,"column|"+header[j]+"|"+String.Join("+",group.Take(group.Count-1).Select(x=>x.Norm.ToString("G29"))),nsum==group.Last().Norm);
                }
                i+=rows.Count+1;
            }
        }
        static readonly Regex LastRowCandidate=LocalText.Re(@"\|\s*(?:合计|总计|总和|共计|总共|total)\s*\|");
    }
}
