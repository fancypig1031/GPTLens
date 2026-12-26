using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Lens {
    // A narrow local receipt for an inspection that the user's agent
    // ALREADY performed. No script is evaluated, no file or URL is opened.
    internal sealed partial class TaskProof {
        readonly HashSet<string> parsedPdfs=new HashSet<string>();
        readonly Dictionary<string,int> pageCounts=new Dictionary<string,int>();
        static readonly Regex DeclaredPages=Evidence(@"(?:整份|全篇|全文|总计|页数为|页数是|页数[：:]|一共|共计|共|总页数[：:]|文档为|合计)\s*[*]{0,2}(?<v>[1-9]\d{0,4})\s*[*]{0,2}\s*页(?!码|内|以上|以下|左右|到|至|以内)");
        static readonly Regex NotPageCount=Evidence(@"(?:预计|最多|至少|计划|原来|历史|以前|示例|例如|假设|目标|引用|之前|修改前|合并前|正文|部分|约|建议|要求|图表|附件另计|不含|不计|除了|以外|尚未|还没|错误|不对|每份|各有|[?？]|^>)");
        static readonly Regex PdfRun=Evidence(@"(?:\A|;|\r?\n)[ \t]*(?:&[ \t]*)?(?:python(?:3|\.exe)?|py|\$(?<exe>[a-z_]\w{0,23}))[ \t]+-c[ \t]+""(?<source>[^""$\x60]{1,3600})""\s*\z");
        static readonly Regex PdfInterpreter=Evidence(@"\A\$(?<exe>[a-z_]\w{0,23})\s*=\s*['""][^;|<>&'""\r\n\x60]{1,360}[/\\]python(?:3)?\.exe['""]\z");
        static readonly Regex PdfSetup=Evidence(@"\A(?:\$env:(?:pythonutf8|pythonioencoding)\s*=\s*['""]?(?:1|utf-8|utf8)['""]?|(?:Set-Location|cd)[ \t]+[^;|<>&$\r\n\x60]{1,330})\z");
        static readonly Regex PdfImport=Evidence(@"\bimport\s+(?:pypdfium2|fitz|pymupdf)(?:[ \t]+as\s+(?<alias>[a-z_]\w{0,23}))?\b");
        static readonly Regex PdfLoop=Evidence(@"^[ \t]*for[ \t]+(?:\w+[ \t]*,[ \t]*)?(?<item>[a-z_]\w{0,23})[ \t]+in[ \t]+(?:enumerate\()?(?:sorted\()?Path\('(?<folder>[^'""?*\r\n]{1,200})'\)\.glob\('\*\.pdf'\)[ \t,0-9)]*:\s*$");
        static readonly Regex PdfPrint=Evidence(@"^[ \t]+(?<obj>[a-z_]\w{0,23})\s*=\s*(?<lib>[a-z_]\w{0,23})\.(?:PdfDocument|open)\((?<item>[a-z_]\w{0,23})\)\s*;\s*print\(\s*\k<item>\s*,\s*len\(\s*\k<obj>\s*\)\s*(?:\)|,)");
        static readonly Regex RejectPdf=Evidence(@"\b(?:exec|eval|compile|os|system|subprocess|setattr|remove|unlink|rename|replace|move|lambda|def|class|stdout|write|write_text|write_bytes|globals|locals|__import__)\b|(?:[:/\\]|^)//|https?:|mailto:|\.pdf['""]\s*,\s*\d|\b(?:print|len|PdfReader|Path)\s*=");
        static readonly Regex PdfRow=Evidence(@"^[ \t]*(?<path>[^:'""\r\n?*<>|\[\]]{1,360}\.pdf)[ \t]+(?<pages>[1-9][0-9]{0,4})(?:[ \t]+\[[^\r\n]{0,1600}\])?[ \t]*\r?$");
        static readonly Regex WithoutExamples=Evidence(@"(?s)(?:\x60{3}[^\r\n]*\r?\n.*?(?:\x60{3}|\z)|~{3}[^\r\n]*\r?\n.*?(?:~{3}|\z))");
        static readonly Regex AbsolutePdf=Evidence(@"(?:^|[\x60<（「“ \t])(?<path>[a-z]:[/\\][^:\r\n\x60<>\[\]?*|]{1,380}?\.pdf)(?=$|[\x60>）」” \t。，；])");
        internal void ObservePdf(string cmd,string output,string cwd,string workspace){
            if(parsedPdfs.Count>=48||cmd.Length>4096||output.Length==0||output.Length>24000||
               String.IsNullOrEmpty(cwd)||String.IsNullOrEmpty(workspace)||cmd.IndexOf(".pdf",StringComparison.OrdinalIgnoreCase)<0||
               cmd.IndexOf("print(",StringComparison.Ordinal)<0)return;
            try{
                var run=PdfRun.Match(cmd);
                if(!run.Success||!InProject(workspace,cwd))return;
                string prefix=cmd.Substring(0,run.Index),source=run.Groups["source"].Value;
                string expected=run.Groups["exe"].Value;
                foreach(var raw in prefix.Split(';','\n')){
                    var s=raw.Trim();if(s=="")continue;
                    var env=PdfInterpreter.Match(s);
                    if(env.Success&&expected!=""&&env.Groups["exe"].Value.Equals(expected,StringComparison.OrdinalIgnoreCase)){expected="";continue;}
                    if(!PdfSetup.IsMatch(s))return;
                }
                if(expected!=""||RejectPdf.IsMatch(source)||source.IndexOf("print(",StringComparison.Ordinal)!=source.LastIndexOf("print(",StringComparison.Ordinal))return;
                string hint=CommandChecks.DirectoryHint(prefix);
                if(hint=="?")return;
                string directory=hint==""?Normal(cwd):AbsoluteChild(cwd,hint);
                if(directory==""||!InProject(workspace,directory))return;
                var module=PdfImport.Match(source);var loop=PdfLoop.Match(source);var check=PdfPrint.Match(source);
                if(!module.Success||!loop.Success||!check.Success||module.Index>=loop.Index||loop.Index+loop.Length>check.Index||
                   source.Substring(loop.Index+loop.Length,check.Index-loop.Index-loop.Length).Trim()!=""||
                   loop.Groups["item"].Value!=check.Groups["item"].Value)return;
                string alias=module.Groups["alias"].Value;
                if((alias!=""?alias:module.Value.Substring(6).Trim())!=check.Groups["lib"].Value)return;
                string folder=AbsoluteChild(directory,loop.Groups["folder"].Value);
                if(folder==""||folder.Length<3||folder[1]!=':'||!InProject(workspace,folder))return;
                foreach(Match row in PdfRow.Matches(Sgr.Replace(output,""))){
                    var path=AbsoluteChild(directory,row.Groups["path"].Value);
                    int slash=path.LastIndexOf('/');
                    if(slash<1||!path.Substring(0,slash).Equals(folder,StringComparison.OrdinalIgnoreCase))continue;
                    string filename=path.Substring(slash+1);
                    if(filename.Length<5||source.IndexOf(filename,StringComparison.OrdinalIgnoreCase)>=0)continue;
                    string key=RefKey(path);
                    parsedPdfs.Add(key);
                    int pages=Int32.Parse(row.Groups["pages"].Value);
                    int old;
                    pageCounts[key]=pageCounts.TryGetValue(key,out old)&&old!=pages?0:pages;
                    if(parsedPdfs.Count>=48)break;
                }
            }catch(RegexMatchTimeoutException){}
        }
        internal void PageAssertions(string text,CheckBag b){
            if(pageCounts.Count==0||text.Length>16000||!text.Contains("页")||text.Contains("\x60\x60\x60"))return;
            foreach(string raw in text.Split('\n').Take(130)){
                if(raw.Length>720||!raw.Contains("页")||NotPageCount.IsMatch(raw))continue;
                var links=ReplyFile.Matches(raw);
                if(links.Count!=1)continue;
                int pages;
                if(!pageCounts.TryGetValue(RefKey(LinkPath(links[0])),out pages)||pages<=0)continue;
                var counts=DeclaredPages.Matches(raw.Replace("**",""));
                if(counts.Count!=1)continue;
                b.Mark(AnswerChecks.Pages,RefKey(LinkPath(links[0])),pages==Int32.Parse(counts[0].Groups["v"].Value));
            }
        }
        int PdfHits(string answer){
            if(parsedPdfs.Count==0)return 0;
            answer=WithoutExamples.Replace(answer,"\n");
            if(answer.Contains("\x60\x60\x60")||answer.Contains("~~~"))return 0;
            var found=new HashSet<string>();
            foreach(var rx in new[]{ReplyFile,AbsolutePdf}){
                foreach(Match link in rx.Matches(answer)){
                    string path=LinkPath(link);if(path=="")continue;
                    string key=RefKey(path);
                    if(parsedPdfs.Contains(key))found.Add(key);
                    if(found.Count>=6)return found.Count;
                }
            }
            return found.Count;
        }
    }
}
