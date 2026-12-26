using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Lens {
    // Read existing PowerShell file tables in memory. No user path is
    // opened. Require a nonempty file *and* an unambiguous project path.
    internal sealed partial class TaskProof {
        readonly HashSet<string> linkedTable=new HashSet<string>();
        static readonly Regex DirectoryRow=Evidence(@"^[ \t]*(?:Directory|目录)[ \t]*:[ \t]*(?<dir>[a-z]:[\\/][^*?""<>|\r\n]{1,360})[ \t]*$");
        static readonly Regex Columns=Evidence(@"^[ \t]*(?:(?<native>Mode[ \t]+LastWriteTime[ \t]+Length[ \t]+Name)|(?<attr>FullName|Name)[ \t]+Length(?:[ \t]+LastWriteTime(?:Utc)?)?)[ \t]*$");
        static readonly Regex Underline=Evidence(@"^[ \t]*-{3,}(?:[ \t]+-{3,}){1,3}[ \t]*$");
        static readonly Regex NativeRow=Evidence(@"^[ \t]*-[a-z-]{3,7}[ \t]+[0-9./-]{6,12}[ \t]+(?:[ap]m[ \t]+|上午|下午)?[0-9:]{4,8}(?:[ \t]+[ap]m)?[ \t]+[1-9][0-9]{0,14}[ \t]+(?<path>[^/:\\*?""<>|\r\n]{1,240}\.[a-z0-9_-]{1,12})[ \t]*$");
        static readonly Regex SingleQuery=Evidence(@"^[ \t]*Get-(?<verb>Item|ChildItem)[ \t]+(?:(?:-LiteralPath|-Path)[ \t]+)?(?:'(?<arg>[^'\r\n]+)'|""(?<arg>[^""\r\n]+)""|(?<arg>[^'""| \r\n\t]+))(?:[ \t]+-(?:File|Force)){0,2}[ \t]*(?:\|[ \t]*(?:Select-Object|Format-Table)[ \t]+[a-z ,\t-]+)?[ \t]*$");
        static readonly Regex UnsafeQuery=Evidence(@"[{}@\x60&<>]|\b(?:function|filter|class|New-Alias|Set-Alias|Invoke-Command|Import-Module|Start-Process|Invoke-Item|Set-Location|Push-Location|Pop-Location|Get-Content|Remove-Item|Move-Item|Copy-Item|Write-Output)\b");
        static string AbsoluteChild(string parent,string path){
            string text=Normal(path);
            if(text==""||text.Contains("…")||text.Contains("...")||text.Contains("/./")||text.Contains("%2")||
               text.Contains("$")||text.Contains("*")||text.Contains("?")||text.Contains("~")||text.Contains("|"))return "";
            if(text==".")return Normal(parent);
            if(text.Length>2&&text[1]==':'&&text[2]=='/')return text;
            if(text.Contains(":")||text.StartsWith("/"))return "";
            return Normal(parent+"/"+text);
        }
        void ExtraTables(string cmd,string output,string cwd,string workspace){
            if(linkedTable.Count>=64||UnsafeQuery.IsMatch(cmd))return;
            // If the output does not state the directory, only a single
            // literal query can supply it. Reject wildcards and expressions.
            string target="";bool folder=false;
            var direct=SingleQuery.Match(cmd);
            if(direct.Success&&direct.Length==cmd.Length){
                target=AbsoluteChild(cwd,direct.Groups["arg"].Value);
                folder=direct.Groups["verb"].Value.Length>4;
            }
            string directory="",format="";
            bool header=false;
            foreach(string line in output.Replace("\r","").Split('\n')){
                if(line.Length>512){format=directory="";continue;}
                if(String.IsNullOrWhiteSpace(line)){format="";continue;}
                var dir=DirectoryRow.Match(line);
                if(dir.Success){format="";directory=Normal(dir.Groups["dir"].Value);continue;}
                var title=Columns.Match(line);
                if(title.Success){
                    format=title.Groups["native"].Success?"native":title.Groups["attr"].Value.ToLowerInvariant();
                    header=true;continue;
                }
                if(format=="")continue;
                if(header){
                    header=false;
                    if(!Underline.IsMatch(line))format=directory="";
                    continue;
                }
                var row=(format=="native"?NativeRow:format=="fullname"?SizePath:TableRow).Match(line);
                if(!row.Success)continue;
                string name=row.Groups["path"].Value,path="";
                if(format=="fullname")path=AbsoluteChild("",name);
                else if(format=="native"&&directory!="")path=AbsoluteChild(directory,name);
                else if(target!=""&&!name.Contains("/")&&!name.Contains("\\")){
                    if(folder)path=AbsoluteChild(target,name);
                    else if(target.EndsWith("/"+name,StringComparison.OrdinalIgnoreCase))path=target;
                }
                if(path==""||path.Length<4||path[1]!=':'||!InProject(workspace,path))continue;
                linkedTable.Add(RefKey(path));
                if(linkedTable.Count>=64)break;
            }
        }
        // Keep the old count separately only for the offline regression
        // reader. Never award a second vote for the same observed file.
        int LinkedTableHits(string answer,HashSet<string> found){
            if(linkedTable.Count+listing.Count==0||root==""||!answer.Contains("]("))return 0;
            int count=0,limit=0;
            foreach(Match link in ReplyFile.Matches(answer)){
                if(++limit>64)break;
                string path=LinkPath(link);
                if(path==""||!InProject(root,path))continue;
                string name=RefKey(path.Substring(path.LastIndexOf('/')+1));
                if((linkedTable.Contains(RefKey(path))||listing.Contains(name))&&found.Add(name))count++;
            }
            return count;
        }
    }
}
