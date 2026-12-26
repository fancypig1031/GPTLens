using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Lens {
    // Check specific references against THIS turn's completed output. These
    // are consistency checks, not proof of a working app or a remote release.
    // Only transient digests are held until the final response arrives.
    internal sealed partial class TaskProof {
        readonly HashSet<string> commits=new HashSet<string>();
        readonly HashSet<string> listing=new HashSet<string>();
        readonly HashSet<string> versions=new HashSet<string>();
        static readonly Regex Replayed=Evidence(@"\b(?:echo|printf|cat|type|Write-(?:Host|Output|Information)|Get-Content|Select-String|Out-File|Set-Content|Add-Content|Remove-Item|Move-Item|Invoke-Expression|iex)\b|@['""]|(?:^|[;|\n])\s*['""]|\[console\]|\b(?:python[3]?|node|cmd|pwsh)\s+-(?:e|c|command)\b");
        static readonly Regex Git=Evidence(@"(?:^|[;(&|{=])\s*git(?:\.exe)?\s+(?:commit|log|rev-parse|show|push)\b");
        static readonly Regex CommitRow=Evidence(@"^[ \t]*(?:\[[^\]\r\n]{1,80}[ ](?<id>[a-f0-9]{7,40})\]|commit[ ]+(?<id>[a-f0-9]{40})(?:[ \t]|\r?$)|(?:[a-f0-9]{7,40}\.{2,3})?(?<id>[a-f0-9]{7,40})(?:[ \t]+[^\r\n]{1,180})?\r?$)");
        static readonly Regex SaysCommit=Evidence(@"(?:commit|提交|revision|提交记录|提交版本|提交哈希|提交号|提交 ID)(?:\s*[:：为是号]?\s*)[\x60*「“]{0,3}(?<v>[a-f0-9]{7,40})(?![a-z0-9])");
        static readonly Regex TableTitle=Evidence(@"^[ \t]*(?<name>FullName|Name)[ \t]+Length(?:[ \t]|\r?$)");
        static readonly Regex TableRow=Evidence(@"^[ \t]*(?<path>[^:*?""<>|\r\n]{1,280}\.[a-z0-9_-]{1,12})[ \t]+[1-9][0-9]{0,14}(?:[ \t]|\r?$)");
        static readonly Regex SaysFile=Evidence(@"(?:^|[\x60\[「“\s/\\(（，。:：、])(?<v>[\w.-]{2,125}\.(?:exe|zip|7z|msi|docx|pptx|xlsx|csv|pdf|html|md|json|apk|png|jpg|webp|mp4|py|ts|cs|js|css))(?=$|[\x60\]」”\s)），。:：、,!！?？])");
        static readonly Regex TagQuery=Evidence(@"(?:^|[;(&|{=])\s*(?:git(?:\.exe)?\s+describe|gh(?:\.exe)?\s+release\s+view)\b");
        static readonly Regex TagRow=Evidence(@"^[ \t]*(?:(?:tag:|""tagName""[ \t]*:|""tag_name""[ \t]*:)[ \t]*""?)?v?(?<v>[0-9]{1,3}\.[0-9]{1,3}\.[0-9]{1,4})""?,?[ \t]*\r?$");
        static readonly Regex SaysTag=Evidence(@"(?:版本(?:号)?|标签|tag|version|release|(?<![\w.])v)[ \t:：为是\x60*]{0,8}v?(?<v>[0-9]{1,3}\.[0-9]{1,3}\.[0-9]{1,4})(?![\da-z._+-])");
        static string RefKey(string text){return Data.Hash("ref/"+text.ToUpperInvariant());}

        internal void References(string command,string output,string cwd,string workspace){
            if(command.Length>8192||output.Length==0||String.IsNullOrWhiteSpace(workspace)||
                String.IsNullOrWhiteSpace(cwd)||!InProject(workspace,cwd))return;
            try{
                bool git=Git.IsMatch(command),table=Query.IsMatch(command),tag=TagQuery.IsMatch(command);
                if(!(git||table||tag)||Replayed.IsMatch(command))return;
                if(output.Length>18000)output=output.Substring(output.Length-18000);
                output=Sgr.Replace(output,"");
                if(table)ExtraTables(command,output,cwd,workspace);
                if(git){
                    foreach(Match row in CommitRow.Matches(output).Cast<Match>().Take(4)){
                        string id=row.Groups["id"].Value;
                        if(!id.Any(Char.IsLetter)||!id.Any(Char.IsDigit))continue;
                        // Exact value or an unambiguous length of abbreviation.
                        for(int n=7;n<=Math.Min(id.Length,12)&&commits.Count<56;n++)commits.Add(RefKey(id.Substring(0,n)));
                        if(id.Length>12&&commits.Count<56)commits.Add(RefKey(id));
                    }
                }
                if(tag){
                    foreach(Match row in TagRow.Matches(output).Cast<Match>().Take(3))
                        if(versions.Count<8)versions.Add(RefKey(row.Groups["v"].Value));
                }
                if(!table||listing.Count>=64)return;
                // Filenames alone do not verify a delivery path. Require a
                // real Name + nonzero Length table, not a mention in stdout.
                var title=TableTitle.Match(output);
                if(!title.Success)return;
                bool full=title.Groups["name"].Value.Length>4;
                foreach(Match row in (full?SizePath:TableRow).Matches(output,title.Index+title.Length)){
                    string path=Normal(row.Groups["path"].Value);
                    if(path==""||path.Contains("…")||path.Contains("...")||!InProject(workspace,path))continue;
                    string name=path.Substring(path.LastIndexOf('/')+1);
                    if(name.Length<5||name.Length>132||name.Contains(" "))continue;
                    listing.Add(RefKey(name));
                    if(listing.Count>=64)break;
                }
            }catch(RegexMatchTimeoutException){}
        }
        static int Hits(HashSet<string> keys,Regex pattern,string answer,string prompt,HashSet<string> seen=null){
            if(keys.Count==0)return 0;
            var matched=seen??new HashSet<string>();
            foreach(Match hit in pattern.Matches(answer).Cast<Match>().Take(48)){
                string value=hit.Groups["v"].Value;
                if(prompt.Length>0&&prompt.IndexOf(value,StringComparison.OrdinalIgnoreCase)>=0)continue;
                string key=RefKey(value);
                if(keys.Contains(key))matched.Add(key);
            }
            return matched.Count;
        }
        void MatchReferences(Metrics m,string prompt,string answer){
            if(truncated||answer.Length>16000||prompt.Length>64000||
               m.Work!=null&&(m.Work.Overflow||m.Work.Expected))return;
            try{
                m.ParsedDocuments=PdfHits(answer);
                if(answer.Contains("\x60\x60\x60"))return;
                m.CommitMatch=Hits(commits,SaysCommit,answer,prompt)>0;
                m.TagMatch=Hits(versions,SaysTag,answer,prompt)>0;
                var names=new HashSet<string>();
                m.NameMatches=Hits(listing,SaysFile,answer,"",names);
                m.NewTableMatches=LinkedTableHits(answer,names);
                m.NameMatches+=m.NewTableMatches;
            }catch(RegexMatchTimeoutException){}catch(UriFormatException){}
        }
    }
}
