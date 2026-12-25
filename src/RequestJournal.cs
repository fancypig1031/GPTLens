using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace Lens {
    // Kept independent of the WPF app. The helper never opens a transcript,
    // user config, a network connection or a console window.
    internal sealed class RequestRecord {
        public string Key;
        public long Time;
        public int Completed,Failed,Cancelled;
        public string[] Models=new string[0];
        public RequestRecord(){}
        [ScriptIgnore]public string Single {get{return Models.Length==1?Models[0]:"";}}
        [ScriptIgnore]public string Stamp {get{return Completed+"/"+Failed+"/"+Cancelled+"/"+String.Join(",",Models);}}
    }
    internal sealed class RequestJournal {
        public static string DefaultPath {get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"GPTLens","requests-v32");}}
        public readonly string DirectoryName;
        readonly Func<byte[],byte[]> protect,unprotect;
        public volatile string Status="";
        static readonly Regex Allowed=new Regex(@"\A(?:gpt[-]?\d|chatgpt[-]?\d|o\d|codex[-])[a-z0-9._-]{0,62}\z",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        static readonly Regex ValidKey=new Regex(@"\A[A-F0-9]{24}\z");
        public RequestJournal(string dir):this(dir,
            b=>ProtectedData.Protect(b,null,DataProtectionScope.CurrentUser),
            b=>ProtectedData.Unprotect(b,null,DataProtectionScope.CurrentUser)){}
        internal RequestJournal(string dir,Func<byte[],byte[]> pack,Func<byte[],byte[]> unpack){
            DirectoryName=dir;protect=pack;unprotect=unpack;
        }
        static JavaScriptSerializer Json(){return new JavaScriptSerializer{MaxJsonLength=65536,RecursionLimit=16};}
        static string Text(Dictionary<string,object> d,string k){
            object v;return d!=null&&d.TryGetValue(k,out v)?v as string??"":"";
        }
        public static string Key(string session,string turn){
            Guid s,t;
            if(!Guid.TryParseExact(session,"D",out s)||!Guid.TryParseExact(turn,"D",out t)||s==Guid.Empty||t==Guid.Empty)return "";
            using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(s.ToString("D")+"/"+t.ToString("D"))),0,12).Replace("-","");
        }
        static RequestRecord Parse(string input){
            if(String.IsNullOrWhiteSpace(input)||input.Length>65536)return null;
            var d=Json().DeserializeObject(input) as Dictionary<string,object>;
            if(Text(d,"hook_event_name")!="PostModelRequest")return null;
            string session=Text(d,"session_id"),key=Key(session,Text(d,"turn_id"));
            if(key=="")return null;
            // A subagent may inherit its parent's session ID. Never join it.
            string agent=Text(d,"agent_id");
            if(agent!=""&&!String.Equals(agent,session,StringComparison.OrdinalIgnoreCase))return null;
            if(Text(d,"agent_type")!=""&&agent=="")return null;
            var r=new RequestRecord{Key=key,Time=DateTime.UtcNow.Ticks};
            string status=Text(d,"status"),model=Text(d,"model");
            if(status=="completed"){
                if(!Allowed.IsMatch(model))return null;
                r.Models=new[]{model};r.Completed=1;
            }else if(status=="cancelled")r.Cancelled=1;
            else if(status=="failed")r.Failed=1;
            else return null;
            return r;
        }
        string FileFor(string key){return Path.Combine(DirectoryName,key+".rec");}
        public RequestRecord Read(string key){
            if(!ValidKey.IsMatch(key??"")||!File.Exists(FileFor(key)))return null;
            try{
                var path=FileFor(key);
                // Readers must permit the independent helper's atomic File.Replace.
                // One open handle is also a stable snapshot across a replacement.
                byte[] data;
                using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete)){
                    if(file.Length<=0||file.Length>65536)throw new InvalidDataException();
                    using(var reader=new BinaryReader(file))data=reader.ReadBytes((int)file.Length);
                }
                var r=Json().Deserialize<RequestRecord>(Encoding.UTF8.GetString(unprotect(data)));
                if(r==null||r.Key!=key||r.Models==null||r.Models.Length>16||r.Models.Any(m=>m==null||!Allowed.IsMatch(m))||
                    r.Failed<0||r.Cancelled<0||r.Completed<0||(r.Completed>0)!=(r.Models.Length>0)||
                    r.Time>DateTime.UtcNow.AddMinutes(2).Ticks)throw new InvalidDataException();
                return r.Time<DateTime.UtcNow.AddDays(-90).Ticks?null:r;
            }catch(FileNotFoundException){return null;}
            catch{Status="部分请求记录无法解密或读取";return null;}
        }
        public bool Write(string input){
            RequestRecord next;
            try{next=Parse(input);}catch{return false;}
            if(next==null)return false;
            Directory.CreateDirectory(DirectoryName);
            if(File.Exists(Path.Combine(DirectoryName,"paused")))return false;
            using(var sync=new Mutex(false,@"Local\GPTLens_Request_"+next.Key)){
                try{if(!sync.WaitOne(1600))throw new IOException("Request journal busy");}catch(AbandonedMutexException){}
                try{
                    var prior=Read(next.Key);
                    if(prior==null&&Status!="")throw new IOException("Unreadable prior receipt");
                    if(prior!=null){
                        next.Completed+=prior.Completed;next.Failed+=prior.Failed;next.Cancelled+=prior.Cancelled;
                        // Background callbacks may finish out of order. A mixed-model
                        // turn is never resolved by the last callback to arrive.
                        next.Models=prior.Models.Concat(next.Models).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x=>x).Take(16).ToArray();
                    }
                    string file=FileFor(next.Key),temp=file+".tmp";
                    File.WriteAllBytes(temp,protect(Encoding.UTF8.GetBytes(Json().Serialize(next))));
                    if(File.Exists(file))File.Replace(temp,file,null,true);else File.Move(temp,file);
                    if(prior==null)Prune(false);
                    return true;
                }finally{sync.ReleaseMutex();}
            }
        }
        public int Prune(bool clear){
            if(!Directory.Exists(DirectoryName))return 0;
            int removed=0;
            var files=new DirectoryInfo(DirectoryName).EnumerateFiles("*.rec")
                .Where(f=>ValidKey.IsMatch(Path.GetFileNameWithoutExtension(f.Name))&&(f.Attributes&FileAttributes.ReparsePoint)==0)
                .OrderByDescending(f=>f.LastWriteTimeUtc).ToArray();
            for(int i=0;i<files.Length;i++)if(clear||i>=4096||files[i].LastWriteTimeUtc<DateTime.UtcNow.AddDays(-90)){
                try{files[i].Delete();removed++;}catch(IOException){}catch(UnauthorizedAccessException){}
            }
            return removed;
        }
        public void Pause(bool pause){
            string file=Path.Combine(DirectoryName,"paused");
            if(pause){Directory.CreateDirectory(DirectoryName);File.WriteAllText(file,"paused");}
            else if(File.Exists(file))File.Delete(file);
        }
    }
}
