using System;
using System.Net;
using System.Net.Sockets;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.IO;

namespace Lens {
    internal class WebSource {
        public const string Origin="chrome-extension://dglgnbbbhnidfgccihcfifjmgbpegiop";
        readonly Action<Report> emit;
        public volatile bool Enabled=true;
        public volatile string Failure="";
        long last;
        public bool Connected {get{return DateTime.UtcNow.Ticks-Interlocked.Read(ref last)<TimeSpan.FromSeconds(40).Ticks;}}
        readonly int port;
        internal volatile int BoundPort;
        public WebSource(Action<Report> callback,int port=38761){emit=callback;this.port=port;BoundPort=port;}
        static readonly Dictionary<string,string> Reasons=new Dictionary<string,string>{
            {"none","未发现可自动核对的要求。开放式回答需人工判断。"},
            {"partial","内容不完整或过长，跳过校验。"},
            {"sum_ok","简单算式校验通过。"},{"sum_fail","数字答案与本地计算结果不一致。"},
            {"json_ok","可解析为 JSON 对象或数组。"},{"json_fail","未读到符合要求的独立 JSON 对象或数组。"},
            {"exact_ok","指定文本匹配。"},{"exact_fail","回复与要求的精确文本不一致。"},
            {"repeat","多段文字重复，建议检查是否为任务要求。"}
        };
        public static Report Decode(Dictionary<string,object> data){
            string id=data.Str("id"),thread=data.Str("thread"),check=data.Str("check");
            if(!Regex.IsMatch(id,@"\A[a-f0-9]{24}\z")||!Regex.IsMatch(thread,@"\A[a-f0-9]{24}\z"))return null;
            string used=Data.CleanModel(data.Str("used")),slug=Data.CleanModel(data.Str("slug"));
            var identity=new Identity();
            identity.Fields(data.Obj("metadata"),"网页响应");
            identity.Add("label","回复旁的使用标记",used,88);
            identity.Add("dom","页面消息字段",slug,64);
            var r=Analysis.Evaluate(new Observation{Id="web/"+id,Thread=thread,Source="网页",Identity=identity,
                Selection=data.Str("selected"),Strength=1,
                Evidence="界面选择",Answer="·",
                Note="网页扩展 · 时间为发现时间"});
            if(check=="metadata"){
                if(identity.Best==null&&identity.RouteKind=="")return null;
                r.MetadataOnly=true;r.Stats.Chars=0;r.Stats.Kind="unknown";
                r.Detail="已收到完成消息的元数据，尚未读取到可校验正文。";
                return r;
            }
            int length=(int)Math.Max(0,Math.Min(64001,Metrics.Num(data,"chars")));
            var criteria=TaskCriteria.FromWeb(data.Get("criteria"),length);
            if(Reasons.ContainsKey(check)||Standards.Messages.ContainsKey(check))check=TaskCriteria.Resolve(check,criteria);
            string detail;
            if(Reasons.TryGetValue(check,out detail)||Standards.Messages.TryGetValue(check,out detail)){
                r.Stats.Rule=check.Split('_')[0];
                r.Fail=check.EndsWith("_fail")?1:0;
                r.Pass=check.EndsWith("_ok")?1:0;
                r.Partial=check=="partial";
                r.Status=r.Fail>0?"校验异常":r.Pass>0?"校验通过":r.Partial?"信息不足":check=="repeat"?"疑似重复":"无法判断";
                if(check=="echo"||check=="equation"||check=="loop"||check=="truncated")r.Status="需复核";
            }else if(check=="bad_format"){
                r.FormatOnly=true;r.TestScore=0;r.Fail=1;r.Status="格式异常";detail="未读到独立 JSON 对象，无法对答案内容评分。";
            }else if(Regex.IsMatch(check,@"\AtestB?:[01]{5}\z")){
                r.Stats.Rule=check.StartsWith("testB:")?"B":"A";
                r.TestScore=r.Pass=check.Count(c=>c=='1');r.Fail=5-r.Pass;
                r.Status="自测 "+r.TestScore+"/5";
                var names=check.StartsWith("testB")?new[]{"格式","余数","取位","去重","条件"}:new[]{"格式","乘减","反转","排序","整除"};
                detail=String.Join("  ",names.Select((v,i)=>v+(check[check.Length-5+i]=='1'?"✓":"×")));
            }else return null;
            r.Detail=r.Detail.Replace(Reasons["none"],detail);
            r.Stats.Question=(int)Math.Max(0,Math.Min(64001,Metrics.Num(data,"ask")));
            r.Stats.Chars=length;
            if(!r.Partial&&length>0&&length<=64000){
                r.Stats.Facts=FactReading.FromWeb(data.Get("facts"),length,r.Stats.Question);
                if(r.TestScore<0)r.Stats.Checks=AnswerChecks.FromWeb(data.Get("review"),length,r.Stats.Question);
                var link=data.Str("pair");
                if(Regex.IsMatch(link,@"\A[a-f0-9]{24}\z")&&r.Stats.Question>0)r.WebLink=link.ToUpperInvariant();
            }
            r.Stats.Terms=r.Partial?null:ContextBook.Decode(data.Get("terms"));
            r.Stats.Criteria=r.Partial?null:criteria;
            r.Stats.FreshMessage=!r.Partial&&true.Equals(data.Get("fresh"));
            r.Stats.Profile=r.Partial?null:ReplyProfile.FromWeb(data.Get("profile"),r.Stats.Chars);
            string digest=data.Str("taskKey");
            r.Stats.TaskKey=!r.Partial&&r.Stats.Question>0&&Regex.IsMatch(digest,@"\A[a-fA-F0-9]{24}\z")?digest.ToUpperInvariant():"";
            int steps=data.Get("steps") is int?(int)data.Get("steps"):0;
            r.Stats.Steps=steps>=0&&steps<=8?steps:0;
            int label=data.Get("feedback") is int?(int)data.Get("feedback"):0;
            r.Stats.Feedback=r.Stats.FreshMessage&&r.Stats.TaskKey!=""&&label>=-1&&label<=2?label:0;
            r.Stats.FollowUp=!r.Partial&&(r.Stats.Feedback<0||!data.ContainsKey("feedback")&&true.Equals(data.Get("correction")));
            // Version 3.2 screened locally but never sent a text profile.
            r.Stats.LegacyScreen=check=="none"&&!data.ContainsKey("profile")&&r.Stats.Chars>=12&&r.Stats.Chars<=64000&&r.Stats.Question>0;
            var task=data.Str("task");
            r.Stats.Kind=r.TestScore>=0?"test":r.Pass+r.Fail>0?"check":
                new[]{"question","code","write","analysis","other"}.Contains(task)?task:"unknown";
            return r;
        }
        static string HeaderLine(Stream s){
            var line=new StringBuilder();
            while(line.Length<2048){
                int b=s.ReadByte();if(b<0)throw new EndOfStreamException();
                if(b==10)return line.ToString();
                if(b!=13)line.Append((char)b);
            }
            throw new InvalidDataException();
        }
        internal int ReadRequest(Stream stream){
            if(HeaderLine(stream)!="POST /v1/report HTTP/1.1")return 404;
            var headers=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            for(int k=0;k<40;k++){
                string line=HeaderLine(stream);if(line=="")break;
                int j=line.IndexOf(':');if(j<1||k==39)return 400;
                headers.Add(line.Substring(0,j),line.Substring(j+1).Trim());
            }
            string origin,host,tag,len,ctype;int length;
            if(!headers.TryGetValue("Content-Length",out len)||!int.TryParse(len,out length)||length<2||length>2048)return 400;
            byte[] buffer=new byte[length];int read=0;
            while(read<length){int count=stream.Read(buffer,read,length-read);if(count<=0)return 400;read+=count;}
            if(!headers.TryGetValue("Origin",out origin)||origin!=Origin||
               !headers.TryGetValue("Host",out host)||host!="127.0.0.1:"+BoundPort||
               !headers.TryGetValue("X-Lens",out tag)||tag!="1"||
               !headers.TryGetValue("Content-Type",out ctype)||ctype!="application/json")return 403;
            var data=Data.Parse(Encoding.UTF8.GetString(buffer));
            var kind=data.Str("kind");if(kind!="ping"&&kind!="reply")return 400;
            Interlocked.Exchange(ref last,DateTime.UtcNow.Ticks);
            if(!Enabled)return 202;
            if(kind=="reply"){var report=Decode(data);if(report==null)return 400;emit(report);}
            return 204;
        }
        public void Run(){
            while(true){
                var listener=new TcpListener(IPAddress.Loopback,port);
                try{
                    listener.ExclusiveAddressUse=true;listener.Start(12);Failure="";
                    BoundPort=((IPEndPoint)listener.LocalEndpoint).Port;
                    while(true){
                        using(var client=listener.AcceptTcpClient()){
                            try{
                                client.ReceiveTimeout=1500;client.SendTimeout=1500;
                                using(var stream=client.GetStream()){
                                    int code=ReadRequest(stream);
                                    var bytes=Encoding.ASCII.GetBytes("HTTP/1.1 "+code+" "+(code<300?"OK":"Rejected")+"\r\nConnection: close\r\nCache-Control: no-store\r\nContent-Length: 0\r\n\r\n");
                                    stream.Write(bytes,0,bytes.Length);
                                }
                            }catch{}
                        }
                    }
                }catch(SocketException){Failure="端口 "+port+" 不可用";}finally{listener.Stop();}
                Thread.Sleep(10000);
            }
        }
    }
}
