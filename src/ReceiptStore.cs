using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace Lens {
    // Only complete, matched receipts survive the local event log's retention.
    // The identifier is a digest. Never persist prompts, answers or raw log rows.
    internal sealed class Receipt {
        public string Key,EventModel,From,To;
        public bool Fallback;
        public long Time;
        public Receipt(){}
    }
    internal sealed class ReceiptStore {
        readonly string path;
        readonly Dictionary<string,Receipt> data=new Dictionary<string,Receipt>();
        bool dirty,blocked;
        public string Status="";
        public int Count{get{return data.Count;}}
        public ReceiptStore(string path){
            this.path=path;
            if(path==null||!File.Exists(path))return;
            try{
                if(new FileInfo(path).Length>4194304)throw new InvalidDataException();
                var bytes=ProtectedData.Unprotect(File.ReadAllBytes(path),null,DataProtectionScope.CurrentUser);
                Import(bytes);
            }catch{blocked=true;Status="保留原缓存，当前使用内存";}
        }
        static bool Valid(string k){return k!=null&&Regex.IsMatch(k,@"\A[A-F0-9]{24}\z");}
        public Receipt Read(string key){
            Receipt r;
            return key!=""&&data.TryGetValue(key,out r)&&r.Time>DateTime.UtcNow.AddDays(-90).Ticks?r:null;
        }
        public void Put(string key,string model,string from,string to,bool fallback,DateTime time){
            if(!Valid(key)||time<DateTime.Now.AddDays(-90))return;
            model=Identity.Model(model);from=Identity.Model(from);to=Identity.Model(to);
            if(model==""&&to==""&&!fallback)return;
            var old=Read(key);
            if(old!=null&&old.EventModel==model&&old.From==from&&old.To==to&&old.Fallback==fallback)return;
            data[key]=new Receipt{Key=key,EventModel=model,From=from,To=to,Fallback=fallback,Time=time.ToUniversalTime().Ticks};
            dirty=true;
        }
        public void Forget(string key){if(data.Remove(key))dirty=true;}
        public void Clear(){data.Clear();dirty=true;blocked=false;Flush();}
        internal byte[] Export(){
            long expiry=DateTime.UtcNow.AddDays(-90).Ticks;
            foreach(var key in data.Values.Where(x=>x.Time<expiry).Select(x=>x.Key).ToArray())data.Remove(key);
            foreach(var key in data.Values.OrderByDescending(x=>x.Time).Skip(4096).Select(x=>x.Key).ToArray())data.Remove(key);
            return Encoding.UTF8.GetBytes(new JavaScriptSerializer{MaxJsonLength=4194304}.Serialize(data.Values.ToArray()));
        }
        internal void Import(byte[] bytes){
            var restored=new JavaScriptSerializer{MaxJsonLength=4194304}.Deserialize<Receipt[]>(Encoding.UTF8.GetString(bytes));
            foreach(var r in restored.Take(4096)){
                if(r.Time>DateTime.UtcNow.AddMinutes(2).Ticks||r.Time<0)continue;
                Put(r.Key,r.EventModel,r.From,r.To,r.Fallback,new DateTime(r.Time,DateTimeKind.Utc).ToLocalTime());
            }
            dirty=false;
        }
        public void Flush(){
            if(!dirty||blocked||path==null)return;
            try{
                var bytes=ProtectedData.Protect(Export(),null,DataProtectionScope.CurrentUser);
                Directory.CreateDirectory(Path.GetDirectoryName(path));File.WriteAllBytes(path+".tmp",bytes);
                if(File.Exists(path))File.Replace(path+".tmp",path,null,true);else File.Move(path+".tmp",path);
                dirty=false;Status="";
            }catch{Status="无法写入事件缓存，暂用内存";blocked=true;}
        }
    }
}
