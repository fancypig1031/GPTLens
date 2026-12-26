using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace Lens {
    // The caller must first recognize an actual runner. Text emitted by a
    // listing, by the model, or by an arbitrary shell program is never parsed.
    internal sealed class RunEvidence {
        public int Passed,Failed,Skipped;
        public bool Reported,NoRun,Conflict,ReportFailed;
        public string Family="";
        static Regex Rx(string p){
            return new Regex(p,RegexOptions.IgnoreCase|RegexOptions.CultureInvariant|RegexOptions.Multiline,TimeSpan.FromMilliseconds(35));
        }
        static readonly Regex NoExecution=Rx(@"(?:^|\s)(?:--(?:help|version|collect[-_]?only|co|list(?:[-_]?tests?|Only)?|test[-_]?list|dry[-_]?run|no[-_]?run|fixtures(?:-per-test)?|markers|trace-config|setup-plan|showConfig|show-only|listTests|plan|explain)(?:=[^\s]+)?|-h|-\?|(?-i:-N)|-list(?:=[^\s]+)?|/\?)(?=\s|$)");
        static readonly Regex Empty=Rx(@"^\s*(?:=+\s*)?(?:no tests (?:ran|collected|found|to run)|ran 0 tests?\b|collected 0 items?\b|[0-9]+ tests? collected in\b|tests?:\s*0 total\b|total tests:\s*0\b|no test is available|未发现测试|未找到测试|没有收集到测试)");
        static readonly Regex Ansi=Rx(@"\x1b\[[0-9;]{0,48}m");
        static readonly Regex Totals=Rx(@"(?:^|[\s,;|:])(?<n>[0-9]{1,7})\s+(?<k>passed|failed|errors?|skipped|ignored|pending|todo|xfailed|xpassed|deselected|total)\b");
        static readonly Regex Named=Rx(@"\b(?<k>passed|failed|errors?|skipped|ignored|total(?: tests?)?)\s*:\s*(?<n>[0-9]{1,7})\b");
        static readonly Regex Summary=Rx(@"^(?:=+\s*)?(?:(?:Tests?\s*[: ]\s*|Test result:\s*(?:ok|failed)\.\s*)?[0-9]{1,7}\s+(?:passed|failed|skipped|ignored|errors?|pending|todo|xfailed|xpassed|deselected)\b|(?:Failed!|Passed!|Total tests?:|Failed\s*:|Passed\s*:|Skipped\s*:))");
        static readonly Regex Tap=Rx(@"^#\s+(?<k>tests|pass|fail|skipped|todo)\s+(?<n>[0-9]{1,7})\s*$");
        static readonly Regex Unit=Rx(@"^Ran (?<n>[0-9]{1,7}) tests? in [0-9.]+s\b");
        static readonly Regex UnitCounts=Rx(@"\b(?<k>failures|errors|skipped|expected failures|unexpected successes)=(?<n>[0-9]{1,7})");
        static readonly Regex FinalPass=Rx(@"^PASS\s+(?<n>[0-9]{1,7})\s*$");
        static readonly Regex BuildError=Rx(@"^(?:Build FAILED\.|BUILD FAILURE|构建失败|编译失败|npm (?:ERR!|error) code (?!0\b)|error TS[0-9]+:|[^\r\n]{1,210}:\s*error (?:CS|MSB|TS)[0-9]+:)");
        static readonly Regex TestError=Rx(@"^(?:FAIL(?:ED)?\s+(?:[A-Za-z]:[\\/]|[.a-z0-9_/-]+\.(?:[cm]?[jt]sx?|py|cs)\b)|FAILED(?:\s+\(|$)|Tests run:\s*\d+,\s*Failures:\s*[1-9])");
        static readonly Regex Crash=Rx(@"^[ \t]*(?:(?:Unhandled Exception|未经处理的异常|未处理的异常)\s*[:：]\s*)?System\.(?:Exception|InvalidOperationException)\s*[:：][^\r\n]{0,1200}[\s\S]{0,8000}\bLens\.Tests\.");
        internal static bool IsCrash(string tool,string output){
            if(!(tool.Contains("lenstests")||tool.Contains("build.ps1"))||String.IsNullOrEmpty(output))return false;
            return Crash.IsMatch(output.Length>12288?output.Substring(output.Length-12288):output);
        }
        static readonly Regex UnitEnd=Rx(@"^(?:OK|FAILED)(?:\s*\([^\r\n]{1,150}\))?$");
        internal static bool Preview(string args){
            try{return NoExecution.IsMatch(args??"");}catch(RegexMatchTimeoutException){return true;}
        }
        int total=-1;
        void Tally(Match m){
            string k=m.Groups["k"].Value.ToLowerInvariant();
            int n=int.Parse(m.Groups["n"].Value);
            if(k=="pass"||k=="passed")Passed+=n;
            else if(k=="failed"||k=="fail"||k=="failures"||k=="error"||k=="errors"||k=="unexpected successes")Failed+=n;
            else if(k=="tests"||k=="total"||k.StartsWith("total test"))total=n;
            else if(k!="deselected")Skipped+=n;
        }
        void Read(string tool,string output,int exit,bool test){
            // Do not interpret multiple runs as a sum. The final explicit
            // summary belongs to the final invocation in a recognized command.
            if(output.Length>12288)output=output.Substring(output.Length-12288);
            output=Ansi.Replace(output,"");
            if(!test){ReportFailed=BuildError.IsMatch(output);return;}
            bool empty=Empty.IsMatch(output);
            string[] lines=output.Split('\n');
            int unit=-1;bool terminal=false;string previous="";
            bool lens=tool.Contains("lenstests.exe")||tool.Contains("build.ps1");
            ReportFailed=IsCrash(tool,output);
            foreach(var raw in lines.Skip(Math.Max(0,lines.Length-96))){
                var line=raw.Trim();
                if(line.Length==0||line.Length>430)continue;
                Match hit;
                if(lens&&(hit=FinalPass.Match(line)).Success){
                    Passed=int.Parse(hit.Groups["n"].Value);Skipped=Failed=0;total=Passed;
                    Reported=true;terminal=true;continue;
                }
                if((hit=Unit.Match(line)).Success){
                    unit=int.Parse(hit.Groups["n"].Value);continue;
                }
                if(unit>=0&&UnitEnd.IsMatch(line)){
                    Passed=Failed=Skipped=0;total=unit;
                    foreach(Match m in UnitCounts.Matches(line))Tally(m);
                    if(line.StartsWith("FAILED")&&Failed==0)Failed=1;
                    Passed=Math.Max(0,unit-Failed-Skipped);
                    Reported=true;terminal=true;unit=-1;continue;
                }
                if((hit=Tap.Match(line)).Success){
                    if(previous!="tap"||hit.Groups["k"].Value=="tests"){Passed=Failed=Skipped=0;total=-1;}
                    Tally(hit);previous="tap";Reported=true;terminal=true;continue;
                }
                if(Summary.IsMatch(line)){
                    bool named=Named.IsMatch(line);
                    var hits=named?Named.Matches(line):Totals.Matches(line);
                    if(hits.Count==0)continue;
                    if(!named||previous!="named"||line.StartsWith("Total tests",StringComparison.OrdinalIgnoreCase)){
                        Passed=Failed=Skipped=0;total=-1;
                    }
                    foreach(Match m in hits)Tally(m);
                    previous=named?"named":"totals";
                    Reported=true;terminal=true;continue;
                }
                if(TestError.IsMatch(line)){ReportFailed=true;terminal=false;}
            }
            if(Reported){
                if(Failed>0)ReportFailed=true;
                if(total>=0&&total!=Passed+Failed+Skipped)Conflict=true;
                if(Passed+Failed==0&&!ReportFailed)NoRun=true;
                if((long)Passed+Failed+Skipped>10000000){NoRun=true;Passed=Failed=Skipped=0;}
                if(!terminal&&exit==0&&ReportFailed)Conflict=true;
            }else if(empty||tool=="go test"&&Regex.IsMatch(output,@"(?im)^\?\s+\S+\s+\[no test files\]\s*$")&&
                !Regex.IsMatch(output,@"(?im)^(ok|FAIL)\s+\S+"))NoRun=true;
        }
        internal static RunEvidence Inspect(string tool,string args,string kind,string output,int exit){
            var finding=new RunEvidence();
            if(Preview(args)){finding.NoRun=true;return finding;}
            try{
                finding.Read(tool.ToLowerInvariant(),output??"",exit,kind=="测试");
                if(!finding.NoRun){
                    if(exit==0&&finding.ReportFailed)finding.Conflict=true;
                    if(exit!=0&&finding.Reported&&finding.Passed>0&&finding.Failed==0)finding.Conflict=true;
                    if(exit!=0||finding.ReportFailed||finding.Conflict){
                        string reason=Regex.Replace((output??"").Substring(0,Math.Min(600,(output??"").Length)),@"(?i)(?:[A-Za-z]:)?[/\\]\S+|\b[0-9]+\b|\s+"," ").Trim().ToLowerInvariant();
                        if(reason.Length>=10)finding.Family=Data.Hash(kind+"|"+reason);
                    }
                }
            }catch(RegexMatchTimeoutException){return new RunEvidence{NoRun=true};}
            return finding;
        }
    }
}
