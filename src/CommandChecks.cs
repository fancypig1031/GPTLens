using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Lens {
    // Consume only a completed execution's exit code. Never run a command or
    // accept an assistant's own statement that a check succeeded.
    internal static class CommandChecks {
        static Regex Pattern(string rule){
            return new Regex(rule,RegexOptions.IgnoreCase|RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(60));
        }
        static readonly Regex Runner=Pattern(
            @"(?:\A|;|&&|\n)\s*(?:&\s*)?(?:(?:[.\w:/\\\-]+[/\\])?"+
            @"(?<tool>(?:python(?:3)?|py)(?:\.exe)?\s+-m\s+(?:pytest|unittest|py_compile|compileall)|"+
            @"pytest(?:\.exe)?|dotnet\s+(?:test|build)|go\s+(?:test|build)|cargo\s+(?:test|check|build)|"+
            @"(?:npm|yarn|pnpm)(?:\.cmd)?\s+(?:run\s+)?(?:test|build|lint|typecheck)|"+
            @"node(?:\.exe)?\s+(?:--check|-c|--test|tests?[\\/][\w./\\\-]+\.[cm]?js)|"+
            @"tsc\s+--noEmit|ruff\s+check|eslint|vitest|ctest|build\.ps1(?:\s+-Test)?|LensTests\.exe))"+
            @"(?<args>(?:[ \t]+[\w.\-/:=,@+\\]+)*)[ \t]*;?\s*\z");
        static readonly Regex Validation=Pattern(
            @"(?:\A|;|\n)\s*if\s*\((?<rule>[^\r\n;'""#{}]{1,200})\)\s*\{\s*throw\s+['""]");
        static readonly Regex Condition=Pattern(
            @"(?:\.Hash\b|\.Length\b|\.Count\b|\.Size\b|\.FileVersion\b|Test-Path\b|\.Width\b|\.Height\b|\$LASTEXITCODE\b)");
        static readonly Regex Strict=Pattern(@"(?:\A|;|\n)\s*\$ErrorActionPreference\s*=\s*['""]Stop['""]");
        static readonly Regex PipePython=Pattern(
            @"(?:\A|\n)\s*@'\r?\n[\s\S]{0,32000}?\r?\n'@\s*\|\s*(?:&\s*)?['""]?(?:[^'""\r\n|]{1,240}[/\\])?(?:py|python3?|python\.exe|py\.exe)['""]?\s+(?:-3\s+)?-\s*\z");
        static readonly Regex AssertLine=Pattern(@"\nassert[ \t]+[^\r\n]{1,250}");
        static readonly Regex CheckedExit=Pattern(@"\A\s*if\s*\(\s*\$LASTEXITCODE(?:\s+-ne\s+0)?\s*\)\s*\{\s*throw\b");
        static readonly Regex ExitGuard=Pattern(@"\$LASTEXITCODE\s*(?:-ne\s+0)?\s*$");
        internal static void Read(Metrics metrics,Dictionary<string,object> item){
            if(!(item.Get("exit_code") is int))return;
            var parts=item.Get("command") as object[];
            string command=parts==null?item.Str("command"):parts.LastOrDefault() as string;
            if(parts!=null&&parts.Length>1&&parts.All(p=>p is string)&&
                Regex.IsMatch(parts[0].ToString(),@"^(?:npm(?:\.cmd)?|python3?|pytest|dotnet|go|node|cargo|pnpm)$",RegexOptions.IgnoreCase))
                command=String.Join(" ",parts.Cast<string>());
            if(String.IsNullOrWhiteSpace(command)||command.Length>32768)return;
            int code=(int)item.Get("exit_code")==0?0:1;
            try{
                command=command.Trim();
                bool multi=command.Contains("@'")||command.Contains("@\"");
                if(multi){
                    // Only direct input to the interpreter with a top-level
                    // assertion qualifies. Quoted source written to disk does not.
                    var py=PipePython.Match(command);
                    if(py.Success&&AssertLine.IsMatch(py.Value)&&py.Value.IndexOf("\n'@",StringComparison.Ordinal)==py.Value.LastIndexOf("\n'@",StringComparison.Ordinal))
                        metrics.SetCheck("脚本检查","",code,1);
                    return;
                }
                var runner=Runner.Match(command);
                if(runner.Success){
                    Result(metrics,runner,code);return;
                }
                if(command.IndexOf("$LASTEXITCODE",StringComparison.OrdinalIgnoreCase)>=0){
                    // In a chain, an explicit checked exit plus overall success
                    // is evidence that this step passed. A failed wrapper does
                    // not imply that this particular step was the one to fail.
                    if(code==0){
                        string[] lines=command.Split(new[]{';','\n'},StringSplitOptions.RemoveEmptyEntries);
                        for(int i=1;i<lines.Length;i++){
                            if(!CheckedExit.IsMatch(lines[i]))continue;
                            var test=Runner.Match(lines[i-1].Trim());
                            if(test.Success)Result(metrics,test,0);
                        }
                    }
                }
                if(!Strict.IsMatch(command)||Regex.IsMatch(command,@"\b(?:catch|trap|return|exit|Remove-Item|Move-Item)\b",RegexOptions.IgnoreCase))return;
                foreach(Match m in Validation.Matches(command)){
                    string rule=m.Groups["rule"].Value;
                    if(!Condition.IsMatch(rule)||ExitGuard.IsMatch(rule))continue;
                    // Guarded checks are weaker than a test suite. They cannot
                    // supply a cross-turn quality baseline or identify a model.
                    metrics.SetCheck("条件检查","",code,1);return;
                }
            }catch(RegexMatchTimeoutException){}
        }
        static void Result(Metrics metrics,Match match,int status){
            string tool=match.Groups["tool"].Value.ToLowerInvariant();
            string args=match.Groups["args"].Value.Trim().ToLowerInvariant();
            string kind=tool.EndsWith("build")||tool=="build.ps1"?"构建":
                Regex.IsMatch(tool,@"(?:--check| -c$|py_compile|compileall|lint|typecheck|tsc |ruff |cargo check)")?"静态检查":"测试";
            string key=Data.Hash(tool+" "+args);
            metrics.SetCheck(kind,key,status,kind=="测试"?4:kind=="构建"?3:2);
        }
    }
}
