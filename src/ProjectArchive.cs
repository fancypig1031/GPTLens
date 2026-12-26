using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Web.Script.Serialization;

namespace Lens {
    // The archive is separate from both the 200-row display and the learning
    // sample. Restoring a result must never train or count it a second time.
    internal sealed class ProjectArchive {
        internal const int Days=7,Limit=5;
        internal sealed class Bucket {
            public string Key,Alias="";
            public List<Report> Recent=new List<Report>();
            public Dictionary<string,Report> Warnings=new Dictionary<string,Report>();
            public HashSet<string> Removed=new HashSet<string>();
            public bool Dirty,Blocked;
            public long Revision;
            public string Signature="";
            public Report Latest {get{return Recent.FirstOrDefault()??Warnings.Values.OrderByDescending(x=>x.At).FirstOrDefault();}}
        }
        // Explicit allowlist. Omit raw IDs, the prompt, reply, transcript, paths,
        // free-form notes and baseline samples. Dates use UTC ticks.
        internal sealed class Item {
            public string Key,Source,Project,Selection,From,To,Requested,Title,Reason,Tone,Trend,TrendNote,Support,RiskText;
            public bool Decline,Suspect;
            public string Basis;
            public bool Routed,Fallback,MetadataOnly,FormatOnly;
            public int Risk,Reliability,Count,Test;
            public long Time;
            public Metrics Stats;
            public BehaviorReading Behavior;
            public Verification Audit;
            public SignalReading Signals;
            public RequestRecord Requests;
            public Identity.Hint[] Hints;
            public Item(){}
            public Item(Report r){
                Key=r.RecordKey;Source=r.Source;Project=r.Project??"";Selection=r.Selection;
                Time=r.At.ToUniversalTime().Ticks;
                Stats=r.Stats.Copy();
                Behavior=r.Result.Behavior;Audit=r.Result.Audit;Signals=r.Result.Signals;
                Suspect=r.Result.Suspect;Basis=r.Result.Basis;
                Title=r.Result.Verdict;Tone=r.Result.Tone;Reason=LensApp.BriefReason(r);
                Trend=r.Result.Trend;TrendNote=r.Result.TrendNote;Decline=r.Result.Decline;
                Support=r.Result.SupportText;RiskText=r.Result.RiskText;
                Risk=r.Result.Risk;Reliability=r.Result.Reliability;Count=r.Result.Count;
                Test=r.TestScore;FormatOnly=r.FormatOnly;MetadataOnly=r.MetadataOnly;
                From=r.Identity.From;To=r.Identity.To;Requested=r.Identity.Requested;
                Fallback=r.Fallback;Routed=r.Identity.RouteKind!="";Hints=r.Identity.SavedHints();
                var a=r.Requests;
                if(a!=null)Requests=new RequestRecord{Completed=a.Completed,Cancelled=a.Cancelled,Failed=a.Failed,
                    Time=a.Time,Models=a.Models.ToArray()};
            }
            public Report Restore(string session){
                if(!Valid(Key)||Stats==null||Stats.Checks!=null&&!Stats.Checks.Valid()||Stats.Written<0||Stats.Written>8||Stats.PreviewRead<0||Stats.PreviewRead>96||Stats.PreviewFiles<0||Stats.PreviewFiles>8||
                    Stats.PreviewFiles>Stats.PreviewRead||Stats.Citations<0||Stats.Citations>64||Stats.CitedPages<0||Stats.CitedPages>Stats.Citations||
                    Stats.Publishers<0||Stats.Publishers>Stats.Citations||!new[]{"网页","桌面","Codex","手动"}.Contains(Source)||
                    Time<=0||Time>DateTime.MaxValue.Ticks||Hints==null||Hints.Length>18||Title==null||Reason==null||
                    Project==null||Selection==null||Project.Length>100||Project.IndexOfAny(new[]{'/','\\'})>=0||
                    Requests!=null&&(Requests.Models==null||Requests.Time<0||Requests.Time>DateTime.MaxValue.Ticks))
                    throw new InvalidDataException("invalid record");
                var identity=new Identity{From=From??"",To=To??"",Requested=Requested??"",Fallback=Fallback,
                    RouteKind=Routed?(Fallback?"明确回退":"路由变化"):""};
                foreach(var hint in Hints)identity.Add(hint.Channel,hint.Field,hint.Value,hint.Rank);
                var r=new Report{SavedRecord=Key,SavedSession=session,SavedReason=Reason,
                    Id="archive-"+Key,Thread=session,Source=Source,Project=Project,Selection=Selection,
                    At=new DateTime(Time,DateTimeKind.Utc).ToLocalTime(),Identity=identity,Stats=Stats,
                    TestScore=Test,FormatOnly=FormatOnly,MetadataOnly=MetadataOnly,Fallback=Fallback,
                    Requests=Requests,Detail=Reason,Status=Title,Note="",Model="",Evidence="",
                    Result=new Decision{Verdict=Title,Suspect=Suspect||Title=="疑似降智"||Title=="确认降智",Basis=Basis??"",Tone=Tone,Reason=Reason,Behavior=Behavior,Audit=Audit,Signals=Signals??new SignalReading(),Risk=Risk,Reliability=Reliability,Count=Count,
                        Trend=Trend??"",TrendNote=TrendNote??"",Decline=Decline,SupportText=Support??"",RiskText=RiskText??""}};
                identity.Resolve(r);
                return r;
            }
        }
        internal sealed class RecordFile {
            public int Version=1;
            public string Session,Alias;
            public Item[] Recent,Warnings;
            public string[] Removed;
            public RecordFile(){}
        }
        readonly Dictionary<string,Bucket> data=new Dictionary<string,Bucket>();
        readonly string folder;
        readonly JavaScriptSerializer json=new JavaScriptSerializer{MaxJsonLength=Int32.MaxValue,RecursionLimit=24};
        bool loadError;
        public long Revision {get;private set;}
        public string Status="";
        internal IEnumerable<Bucket> Groups {get{return data.Values;}}
        internal IEnumerable<Report> Flags {get{return data.Values.SelectMany(g=>g.Warnings.Values);}}
        internal Bucket Get(string session){Bucket value;return data.TryGetValue(session,out value)?value:null;}
        internal bool Deleted(Report r){
            var b=Get(r.SessionKey);
            return b!=null&&b.Removed.Contains(r.RecordKey);
        }
        static bool Valid(string text){return text!=null&&Regex.IsMatch(text,@"\A[A-F0-9]{24}\z");}
        static bool Link(string path){return (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0;}
        static string Signature(byte[] bytes){
            using(var sha=SHA256.Create())return Convert.ToBase64String(sha.ComputeHash(bytes));
        }
        public ProjectArchive(string directory=null){
            folder=directory;
            if(folder==null||!Directory.Exists(folder))return;
            try{
                if(Link(folder))throw new InvalidDataException();
                foreach(var path in Directory.EnumerateFiles(folder,"*.lens")){
                    string id=Path.GetFileNameWithoutExtension(path);
                    if(!Valid(id))continue;
                    try{
                        if(Link(path))throw new InvalidDataException();
                        var bytes=ProtectedData.Unprotect(File.ReadAllBytes(path),null,DataProtectionScope.CurrentUser);
                        var file=json.Deserialize<RecordFile>(Encoding.UTF8.GetString(bytes));
                        if(file.Version!=1||file.Session!=id||file.Recent.Length>Limit||!file.Removed.All(Valid))throw new InvalidDataException();
                        var b=new Bucket{Key=id,Alias=file.Alias??"",Signature=Signature(bytes),Removed=new HashSet<string>(file.Removed)};
                        foreach(var x in file.Warnings){
                            var flag=x.Restore(id);
                            if(!LensApp.Warning(flag))throw new InvalidDataException();
                            if(!b.Removed.Contains(x.Key))b.Warnings.Add(x.Key,flag);
                        }
                        b.Recent=file.Recent.Where(x=>!b.Removed.Contains(x.Key)).Select(x=>x.Restore(id)).OrderByDescending(x=>x.At).ToList();
                        data.Add(id,b);
                    }catch{
                        // Never overwrite the unreadable file with a partial replay.
                        data[id]=new Bucket{Key=id,Blocked=true};loadError=true;
                    }
                }
            }catch{loadError=true;}
            Flush(DateTime.Now);
        }
        internal static bool Completed(Report r){
            return !r.Live&&!r.Partial&&(r.Source!="Codex"||r.Stats.Finished);
        }
        public void Observe(Report r){
            if(String.IsNullOrEmpty(r.Id)||!Completed(r))return;
            bool warning=LensApp.Warning(r);
            if(!warning&&r.Source=="手动")return;
            var key=r.RecordKey;var b=Get(r.SessionKey);
            if(b==null){b=new Bucket{Key=r.SessionKey};data.Add(b.Key,b);}
            if(b.Removed.Contains(key))return;
            int index=b.Recent.FindIndex(x=>x.RecordKey==key);
            bool recent=r.Source!="手动"&&(index>=0||b.Recent.Count<Limit||b.Recent.Last().At<=r.At);
            if(!warning&&!recent)return;
            var copy=new Item(r).Restore(b.Key);
            if(recent){
                if(index>=0)b.Recent.RemoveAt(index);
                b.Recent.Insert(0,copy);
                b.Recent=b.Recent.OrderByDescending(x=>x.At).Take(Limit).ToList();
            }
            if(warning){
                Report old;
                // Replays with weaker evidence cannot wash out a saved alert.
                if(!b.Warnings.TryGetValue(key,out old)||Stronger(r,old))b.Warnings[key]=copy;
            }
            b.Dirty=true;b.Revision=++Revision;
        }
        static bool Stronger(Report r,Report old){
            if(LensApp.Suspect(r)!=LensApp.Suspect(old))return LensApp.Suspect(r);
            if(old.Result.Tone!=r.Result.Tone)return r.Result.Tone=="alert";
            if(r.Result.Risk!=old.Result.Risk)return r.Result.Risk>old.Result.Risk;
            return LensApp.DisplayModelScore(r)>=LensApp.DisplayModelScore(old);
        }
        public void Rename(string session,string name){
            var b=Get(session);
            if(b==null){b=new Bucket{Key=session};data.Add(session,b);}
            b.Alias=name;b.Dirty=true;b.Revision=++Revision;
        }
        // Change only one encrypted conversation file at a time. Removal and
        // its replay suppression marker are committed by the same replacement.
        bool Save(Bucket b,string remove=null){
            if(folder==null){b.Dirty=false;return true;}
            if(b.Blocked)return false;
            try{
                if(b.Signature==""&&b.Recent.Count==0&&b.Warnings.Count==0&&b.Removed.Count==0&&b.Alias==""){
                    b.Dirty=false;return true;
                }
                var file=new RecordFile{Session=b.Key,Alias=b.Alias,
                    Recent=b.Recent.Where(x=>x.RecordKey!=remove).Select(x=>new Item(x)).ToArray(),
                    Warnings=b.Warnings.Where(p=>p.Key!=remove).OrderBy(p=>p.Key).Select(p=>new Item(p.Value)).ToArray(),
                    Removed=b.Removed.Concat(remove==null?new string[0]:new[]{remove}).OrderBy(x=>x).ToArray()};
                var bytes=Encoding.UTF8.GetBytes(json.Serialize(file));
                string signature=Signature(bytes);
                if(signature!=b.Signature){
                    Directory.CreateDirectory(folder);
                    var path=Path.Combine(folder,b.Key+".lens");
                    if(Link(folder)||File.Exists(path)&&(Link(path)||b.Signature==""))throw new IOException();
                    var temp=Path.Combine(folder,Guid.NewGuid().ToString("N")+".tmp");
                    try{
                        var encrypted=ProtectedData.Protect(bytes,null,DataProtectionScope.CurrentUser);
                        using(var f=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                            f.Write(encrypted,0,encrypted.Length);f.Flush(true);
                        }
                        if(File.Exists(path))File.Replace(temp,path,null,true);else File.Move(temp,path);
                    }finally{if(File.Exists(temp))File.Delete(temp);}
                    b.Signature=signature;
                }
                b.Dirty=false;return true;
            }catch{return false;}
        }
        public bool RemoveConfirmed(string session,string key){
            var b=Get(session);
            if(b==null||!b.Warnings.ContainsKey(key)||!Valid(key)||!Save(b,key))return false;
            b.Removed.Add(key);b.Recent.RemoveAll(r=>r.RecordKey==key);b.Warnings.Remove(key);
            b.Revision=++Revision;
            return true;
        }
        public void Refill(string session,IEnumerable<Report> reports,DateTime now){
            var b=Get(session);
            if(b==null||b.Recent.Count==Limit)return;
            var visible=new HashSet<string>(b.Recent.Select(x=>x.RecordKey));
            foreach(var r in reports.Where(x=>x.SessionKey==session&&x.Source!="手动"&&Completed(x)&&
                !b.Removed.Contains(x.RecordKey)&&!visible.Contains(x.RecordKey)).OrderByDescending(x=>x.At).Take(Limit-b.Recent.Count))
                Observe(r);
            Flush(now);
        }
        public void Flush(DateTime now){
            bool failed=false;
            foreach(var b in data.Values){
                if(b.Recent.Count!=0&&b.Recent[0].At<=now.AddDays(-Days)){
                    b.Recent.Clear();b.Dirty=true;b.Revision=++Revision;
                    if(b.Warnings.Count==0)b.Alias="";
                }
                if(b.Dirty&&!Save(b))failed=true;
            }
            Status=loadError?"部分项目存档无法读取，已保护原文件":failed?"项目记录暂未保存，请检查磁盘和权限":"";
        }
    }
}
