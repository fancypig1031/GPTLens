using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Linq;
using System.Web.Script.Serialization;

namespace Lens {
    // Accept a bounded set of successful, attributable reads. Evaluate
    // historical stdout only. No filesystem or network operations here.
    internal sealed partial class TaskProof {
        readonly HashSet<string> readPaths=new HashSet<string>();
        MeasureFacts.FieldSet observed;
        static readonly Regex ReadLine=Evidence(@"\A(?:Get-Content|cat)\s+(?:(?:-literalpath|-path|-raw)\s+){0,2}(?:'(?<p>[^'\n\r]{1,320})'|""(?<p>[^""\n\r]{1,320})""|(?<p>[\w./:\\-]{1,320}))(?:\s+(?:-Raw|-Encoding\s+(?:utf8|utf-8)|-(?:First|Last|Tail|TotalCount)\s+\d{1,5})){0,2}(?:[ \t]*\|[ \t]*Select-Object(?:[ \t]+-(?:First|Last|Skip)\s+\d{1,5}){1,2})?\s*\z");
        static readonly Regex ExactRead=Evidence(@"\A(?:Get-Item|Get-FileHash|Get-ChildItem)\s+(?:(?:-literalpath|-path)\s+)?(?:'(?<p>[^'\n\r]{1,320})'|""(?<p>[^""\n\r]{1,320})""|(?<p>[\w./:\\-]{1,320}))(?:\s+-(?:File|Recurse|Force)){0,3}(?:[ \t]*\|[ \t]*(?:Select-Object|Format-Table|Format-List|Sort-Object)[a-z0-9 ,\t-]+){0,3}\s*\z");
        static readonly Regex UnsafeRead=Evidence(@"\b(?:remove-item|move-item|copy-item|rename-item|clear-content|set-content|add-content|out-file|start-process|invoke-expression|iex|echo|write-(?:host|output)|function|filter|set-alias|import-module)\b|[{}@$\x60&<>]|\.\.[\\/]|(?:https?|ftp):|[\\/](?:\.git|\.codex|\.ssh|\.env|credentials?|secrets?)(?:[\\/]|[. ]|$)");
        static readonly Regex TextFile=Evidence(@"\.(?:json|md|txt|csv|log|out|yaml|yml)$");
        static readonly Regex ReadTitle=Evidence(@"^\s*(?:FullName|Name)\s+(?:Length\s+(?:LastWriteTime(?:Utc)?|Extension)|(?:Extension|LastWriteTime(?:Utc)?)\s+Length|Length)\s*$");
        static readonly Regex TableEntry=Evidence(@"^[ \t]*(?<p>[^:*?""<>|\r\n]+?\.[a-z0-9_-]{1,12})[ \t]+(?<len>[1-9][0-9]{0,14})(?:[ \t]+[-\w./: ]{1,64})?[ \t]*$");
        static readonly Regex PlainJSON=Evidence(@"\A\s*\{(?:\s*""[\w .\-\u4e00-\u9fff]{2,32}""\s*:\s*(?:""[\d. \w%％]{1,40}""|[0-9]{1,10}(?:\.[0-9]{1,6})?)\s*,?){1,45}\s*\}\s*\z");
        static readonly Regex JsonPair=Evidence(@"""(?<key>[\w .\-\u4e00-\u9fff]{2,32})""\s*:\s*""?(?<v>[0-9]{1,10}(?:\.[0-9]{1,6})?(?:\s*[a-z%\u4e00-\u9fff％]{1,6})?)""?");
        static readonly Regex SimpleRead=Evidence(@"^(?:Get-Content|cat|Get-Item|Get-FileHash|Get-ChildItem)\s");
        internal void DropReads(){readPaths.Clear();observed=null;}
        // A later unknown command can overwrite or replace a report. Only
        // preserve a prior reading across another simple, read-only command.
        internal void BeforeCommand(string raw){
            if(readPaths.Count==0&&observed==null&&pageCounts.Count==0)return;
            try{
                if(raw.Length<=4096&&!UnsafeRead.IsMatch(raw)&&
                   (ReadLine.IsMatch(raw.Trim())||ExactRead.IsMatch(raw.Trim())))return;
            }catch(RegexMatchTimeoutException){}
            DropReads();pageCounts.Clear();
        }
        internal void CopyReads(TaskProof into){
            into.readPaths.UnionWith(readPaths);
            if(observed==null)return;
            into.observed=new MeasureFacts.FieldSet();
            foreach(var field in observed.Values)into.observed.Values[field.Key]=field.Value;
            into.observed.Ambiguous.UnionWith(observed.Ambiguous);
        }
        internal void TrackReads(string cmd,string output,string cwd,string workspace){
            if(String.IsNullOrEmpty(cwd)||String.IsNullOrEmpty(workspace)||!InProject(workspace,cwd)||cmd.Length>4096)return;
            try{
                if(String.IsNullOrWhiteSpace(output)||output.Length>42000||output.Contains("... output truncated")||UnsafeRead.IsMatch(cmd)||
                   !SimpleRead.IsMatch(cmd)||output.Contains("CategoryInfo")||output.Contains("FullyQualifiedErrorId")||
                   output.Contains("Cannot find path")||output.Contains("找不到路径")||output.Contains("Access is denied"))return;
                var read=ReadLine.Match(cmd);var single=read.Success?read:ExactRead.Match(cmd);
                if(!single.Success)return;
                var path=AbsoluteChild(cwd,single.Groups["p"].Value);
                if(path==""||path.Length<4||path[1]!=':'||path[2]!='/'||!InProject(workspace,path)||UnsafeRead.IsMatch(path))return;
                if(root=="")root=Normal(workspace);
                output=Sgr.Replace(output,"").Trim();
                if(read.Success){
                    if(!Regex.IsMatch(path,@"\.[\w-]{1,10}$")||output.Length==0)return;
                    if(readPaths.Count<64)readPaths.Add(Key(path));
                    // Content matches require a whole report. A partial
                    // view is enough only for a path receipt.
                    if(!TextFile.IsMatch(path)||output.Length>16000||cmd.Contains("|")||
                        Regex.IsMatch(cmd,@"(?i)-(?:first|last|tail|totalcount)\b")||output.Contains("truncated"))return;
                    var fields=MeasureFacts.Extract(output);
                    if(output.StartsWith("{")&&PlainJSON.IsMatch(output)){
                        var obj=new JavaScriptSerializer{MaxJsonLength=16384,RecursionLimit=3}.DeserializeObject(output) as Dictionary<string,object>;
                        var pairs=JsonPair.Matches(output);
                        if(obj==null||pairs.Count!=obj.Count)return;
                        foreach(Match kv in pairs){
                            MeasureFacts.Value v;if(MeasureFacts.Parse(kv.Groups["v"].Value,out v))
                                fields.Add(MeasureFacts.Label(kv.Groups["key"].Value),v);
                        }
                    }
                    if(observed==null)observed=new MeasureFacts.FieldSet();
                    foreach(var x in fields.Values)observed.Add(x.Key,x.Value);
                    foreach(var key in fields.Ambiguous){observed.Values.Remove(key);observed.Ambiguous.Add(key);}
                }else if(ReadTitle.IsMatch(output)){
                    string[] lines=output.Replace("\r","").Split('\n');
                    if(lines.Length<3||!ReadTitle.IsMatch(lines[0])||!Underline.IsMatch(lines[1]))return;
                    bool directory=cmd.StartsWith("Get-ChildItem",StringComparison.OrdinalIgnoreCase);
                    if(directory&&cmd.IndexOf("-recurse",StringComparison.OrdinalIgnoreCase)>=0)return;
                    if(!Regex.IsMatch(lines[0],@"(?i)^\s*Name\s+Length\b"))return;
                    foreach(string line in lines.Skip(2).Take(100)){
                        var item=TableEntry.Match(line);if(!item.Success)continue;
                        string leaf=item.Groups["p"].Value;
                        if(leaf.Contains("/")||leaf.Contains("\\")||leaf.Contains("…"))continue;
                        string full=directory?AbsoluteChild(path,leaf):path;
                        if(full==""||!full.EndsWith("/"+leaf,StringComparison.OrdinalIgnoreCase)||!InProject(workspace,full))continue;
                        if(readPaths.Count<64)readPaths.Add(Key(full));
                    }
                }
            }catch(ArgumentException){}catch(InvalidOperationException){}catch(OverflowException){}catch(RegexMatchTimeoutException){}
        }
        internal void CompareObserved(Metrics m,string answer,CheckBag b){
            if(truncated||answer.Length>16000||m.Work!=null&&(m.Work.Overflow||m.Work.Expected||m.Work.Conflicts>0))return;
            if(m.ParsedDocuments>0)PageAssertions(answer,b);
            if(readPaths.Count>0&&answer.Contains("](")&&m.ParsedDocuments==0&&m.NameMatches==0&&
               (m.Goals==null||!m.Goals.Any(g=>!g.Command&&g.Result>0))){
                foreach(Match entry in ReplyFile.Matches(WithoutExamples.Replace(answer,"")).Cast<Match>().Take(32)){
                    string path=LinkPath(entry);
                    if(path==""||!InProject(root,path))continue;
                    string k=Key(path);
                    if(readPaths.Contains(k))b.Mark(AnswerChecks.Document,k,true);
                }
            }
            if(observed!=null&&observed.Values.Count>0&&answer.Any(Char.IsDigit)&&!MeasureFacts.Rewrite.IsMatch(answer))
                MeasureFacts.Align(observed,MeasureFacts.Extract(answer),b,AnswerChecks.Output,b.Fields);
        }
    }
}
