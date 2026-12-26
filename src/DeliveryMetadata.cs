using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace Lens {
    // No open, enumeration, download or execution of the target. Inspect
    // attributes of an explicit absolute project deliverable only. Fail
    // closed on non-local drives, reparse points and placeholder paths.
    internal static class DeliveryMetadata {
        [StructLayout(LayoutKind.Sequential)]
        struct Attributes {
            public uint Attr,CreatedLo,CreatedHi,AccessLo,AccessHi,WriteLo,WriteHi,SizeHi,SizeLo;
        }
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern bool GetFileAttributesExW(string path,int level,out Attributes attrs);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern uint GetDriveTypeW(string root);
        static readonly Regex Link=LocalText.Re(@"\]\((?:<(?<p>[a-z]:[/\\][^\r\n<>#?]{1,242})>|(?<p>[a-z]:[/\\][^\r\n()<>#?]{1,242}))\)");
        static readonly Regex Artifact=LocalText.Re(@"\.(?:pdf|docx?|xlsx?|pptx?|html?|zip|7z|msi|exe|apk|txt|md|csv|eps|svg|png|webp|jpe?g|mp[34]|gif|wav|json|tsx?|jsx?|py|cs|css|sql|rs|vue|tex|ipynb|ps1)$");
        static readonly Regex Disallowed=LocalText.Re(@"(?:^|/)(?:\.|AppData(?:/|$)|Windows(?:/|$)|Program Files|ProgramData(?:/|$)|OneDrive(?:[ /-]|$)|Dropbox(?:/|$)|iCloud(?:/|$)|Google Drive(?:/|$)|credentials?(?:/|$)|secrets?(?:/|$)|(?:con|prn|aux|nul|com[0-9]|lpt[0-9])(?:\.|/|$))|[\x00-\x1f*?""<>|%~:]|[. ](?:/|$)|//");
        static readonly Regex Fence=LocalText.Re(@"(?s)\x60{3}.*?(?:\x60{3}|$)|~{3}.*?(?:~{3}|$)|(?m:^[ \t]*>[^\n]*)");
        static readonly Regex Quoted=LocalText.Re(@"假设|示例|例如|假如|比如|举例|不存在|尚未生成|计划生成|尚未创建|未能生成|可能生成|没有生成|路径示意|伪代码");
        internal static bool LocalPath(string project,string path){
            if(String.IsNullOrEmpty(project)||String.IsNullOrEmpty(path)||project.Length<5||path.Length>248||
               path.Length<=project.Length+1||path[1]!=':'||path[2]!='/'||path[0]<'A'||path[0]>'Z')return false;
            if(!path.StartsWith(project+"/",StringComparison.OrdinalIgnoreCase)||Disallowed.IsMatch(path.Substring(2))||
               !Artifact.IsMatch(path)||path.Count(c=>c=='/')>16)return false;
            return true;
        }
        static bool Plain(Attributes data){
            const uint avoid=0x400|0x1000|0x40000|0x400000|0x40|0x4|0x2;
            return (data.Attr&avoid)==0;
        }
        static long FileTicks(uint lo,uint hi){return ((long)hi<<32)|(long)lo;}
        internal static bool During(long created,long changed,DateTime start,DateTime end){
            if(start==default(DateTime)||end<start||end-start>TimeSpan.FromDays(1)||end> DateTime.UtcNow.AddMinutes(2))return false;
            long begin=start.ToFileTimeUtc(),finish=end.ToFileTimeUtc();
            // A later rebuild or replacement cannot be evidence about
            // this historical turn. No timestamp tolerance for new work.
            return created>0&&created<=finish&&changed>=begin&&changed<=finish;
        }
        static bool Verify(string path,DateTime start,DateTime end){
            Attributes a;
            for(int i=path.IndexOf('/',3);i>0;i=path.IndexOf('/',i+1)){
                if(!GetFileAttributesExW(path.Substring(0,i).Replace('/','\\'),0,out a)||!Plain(a)||(a.Attr&16)==0)return false;
            }
            if(!GetFileAttributesExW(path.Replace('/','\\'),0,out a)||!Plain(a)||(a.Attr&16)!=0||
               (a.SizeHi==0&&a.SizeLo==0))return false;
            return During(FileTicks(a.CreatedLo,a.CreatedHi),FileTicks(a.WriteLo,a.WriteHi),start,end);
        }
        internal static int Inspect(Observation turn,string answer){
            if(turn==null||turn.Source!="Codex"||!turn.Stats.Finished||turn.Live||turn.Partial||!turn.ProjectTimes||
               turn.Started==default(DateTime)||answer.Length>16000||!answer.Contains("](")||
               turn.At<turn.Started||turn.At-turn.Started>TimeSpan.FromDays(1))return 0;
            try{
                string project=TaskProof.Normal(turn.ProjectRoot).ToUpperInvariant();
                string home=TaskProof.Normal(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)).ToUpperInvariant();
                if(home.Length<4||home[1]!=':'||!project.StartsWith(home+"/",StringComparison.Ordinal)||project==home||
                   project.Length<home.Length+3||GetDriveTypeW(project.Substring(0,2)+"\\")!=3)return 0;
                int count=0;
                var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var clean=Fence.Replace(answer,"");
                foreach(Match link in Link.Matches(clean).Cast<Match>().Take(18)){
                    var path=Uri.UnescapeDataString(link.Groups["p"].Value).Replace('\\','/');
                    string prefix=clean.Substring(Math.Max(0,link.Index-62),Math.Min(62,link.Index));
                    if(Quoted.IsMatch(prefix)||path.Length<4)continue;
                    path=Char.ToUpperInvariant(path[0])+path.Substring(1);
                    if(!LocalPath(project,path)||!seen.Add(path))continue;
                    if(Verify(path,turn.Started.ToUniversalTime(),turn.At.ToUniversalTime()))count++;
                    if(seen.Count>=8)break;
                }
                return count;
            }catch(ArgumentException){}catch(RegexMatchTimeoutException){}catch(EntryPointNotFoundException){}
            catch(DllNotFoundException){}catch(UriFormatException){}catch(IOException){}
            return 0;
        }
    }
}
