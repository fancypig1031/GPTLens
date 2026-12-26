using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Threading;

namespace Lens {
    // No input from a message, browser, environment variable or preferences
    // can supply a URL, file name, revision, byte limit or expected hash.
    internal sealed class ModelPack {
        internal sealed class Part {
            internal readonly string Name,Url,Hash;
            internal readonly int Size;
            internal Part(string name,string url,int bytes,string hash){
                Name=name;Url=url;Size=bytes;Hash=hash;
            }
        }
        const string Zh="https://huggingface.co/Xenova/bge-small-zh-v1.5/resolve/75c43b069aac4d136ba6bc1122f995fedcfd2781/";
        const string Nli="https://huggingface.co/onnx-community/multilingual-MiniLMv2-L6-mnli-xnli-ONNX/resolve/ca5daf3d11b6c4b3143b1f4602a2edfb64c3ad7e/";
        // Microsoft's Windows CPU wheel is a zip archive. Extract the two
        // native libraries and notices only. Neither Python nor pip runs.
        internal static readonly Part Runtime=new Part("runtime.zip",
            "https://files.pythonhosted.org/packages/05/7e/3b549e1f4538514118bff98a1bcd6481dd9a17067f8c9af77151621c9a5c/onnxruntime-1.24.3-cp313-cp313-win_amd64.whl",
            12597939,"2D3706719BE6AD41D38A2250998B1D87758A20F6EA4546962E21DC79F1F1FD2B");
        internal static readonly Part[] Files={
            new Part("onnxruntime.dll","onnxruntime/capi/onnxruntime.dll",16120392,"8CADA464A0C1D22F5D8FC5767424B545FBFA208285940D0DA3441DE9647EE207"),
            new Part("onnxruntime_providers_shared.dll","onnxruntime/capi/onnxruntime_providers_shared.dll",22088,"2CBD034DD1A4850A16916F063BB6CF892AE046477FCCC6B460ADCB12E08C2FBF"),
            new Part("LICENSE","onnxruntime/LICENSE",1094,"C250D6278F0B47A6439FB7592B08B58A55EB9F535AA49A1DB63211C3F982B674"),
            new Part("ThirdPartyNotices.txt","onnxruntime/ThirdPartyNotices.txt",331175,"FB0AF774B4D7CFFC5B9D046F2AAEADE2F37DF2F80ABF8033C95DFFFCC77A8866"),
            new Part("zh-vocab.txt",Zh+"vocab.txt",109540,"45BBAC6B341C319ADC98A532532882E91A9CEFC0329AA57BAC9AE761C27B291C"),
            new Part("zh-int8.onnx",Zh+"onnx/model_int8.onnx",23903394,"B9837C19CE154FF0726D398EE77ABBC03A7FAF0476C6F93016C84E531BE7EBB5"),
            new Part("nli-tokenizer.json",Nli+"tokenizer.json",17082832,"D0091A328B3441D754E481DB5A390D7F3B8DABC6016869FD13BA350D23DDC4CD"),
            new Part("nli-int8.onnx",Nli+"onnx/model_int8.onnx",107415176,"55614F3C7DA74184742EAA0006B978744437AA91DE9BA4913DB42F94D7844A8F")
        };
        internal const int LightCount=6;
        internal static string DefaultRoot {get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"GPTLens");}}
        internal readonly string Folder;
        internal ModelPack(string root){Folder=Path.Combine(root,"models-v1");}
        static bool Linked(string path){return (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0;}
        void ValidateRoot(bool create){
            string parent=Path.GetDirectoryName(Folder);
            if(Directory.Exists(parent)&&Linked(parent))throw new IOException();
            if(create)Directory.CreateDirectory(Folder);
            if(!Directory.Exists(Folder)||Linked(Folder)||Linked(parent))throw new IOException();
        }
        static bool Match(Stream input,Part p){
            if(!input.CanSeek||input.Length!=p.Size)return false;
            input.Position=0;
            using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(input)).Replace("-","")==p.Hash;
        }
        static bool ValidFile(string path,Part p){
            if(!File.Exists(path)||Linked(path))return false;
            using(var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))return Match(f,p);
        }
        internal int Check(bool full){
            try{
                ValidateRoot(false);
                for(int i=0;i<(full?Files.Length:LightCount);i++)
                    if(!ValidFile(Path.Combine(Folder,Files[i].Name),Files[i]))return i<LightCount?0:1;
                return full?2:1;
            }catch(IOException){return 0;}catch(UnauthorizedAccessException){return 0;}
        }
        sealed class Locked : IDisposable {
            internal readonly List<FileStream> Handles=new List<FileStream>();
            public void Dispose(){foreach(var f in Handles)f.Dispose();}
        }
        internal IDisposable LockModel(bool inference){
            ValidateRoot(false);
            var guard=new Locked();
            try{
                foreach(var p in inference?Files.Skip(LightCount):Files.Take(LightCount)){
                    string path=Path.Combine(Folder,p.Name);
                    if(Linked(path))throw new InvalidDataException();
                    var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
                    guard.Handles.Add(f);
                    if(!Match(f,p))throw new InvalidDataException();
                }
                return guard;
            }catch{guard.Dispose();throw;}
        }
        static bool Allowed(Uri uri){
            if(uri==null||uri.Scheme!=Uri.UriSchemeHttps||!uri.IsDefaultPort||uri.UserInfo!="")return false;
            var h=uri.DnsSafeHost.ToLowerInvariant();
            return h=="huggingface.co"||h=="files.pythonhosted.org"||h.EndsWith(".hf.co",StringComparison.Ordinal)||
                h.EndsWith(".huggingface.co",StringComparison.Ordinal);
        }
        static void Fetch(Part p,Stream dest,Action<long> progress,CancellationToken token){
            if((int)ServicePointManager.SecurityProtocol!=0&&((int)ServicePointManager.SecurityProtocol&0x3c00)==0)
                ServicePointManager.SecurityProtocol=(SecurityProtocolType)3072;
            var uri=new Uri(p.Url);
            for(int n=0;n<7;n++){
                token.ThrowIfCancellationRequested();
                if(!Allowed(uri))throw new InvalidDataException();
                var req=(HttpWebRequest)WebRequest.Create(uri);
                req.UseDefaultCredentials=false;req.AllowAutoRedirect=false;
                req.UserAgent="GPTLens-local-models/4.4";req.Timeout=60000;req.ReadWriteTimeout=45000;
                using(token.Register(req.Abort))
                using(var res=(HttpWebResponse)req.GetResponse()){
                    if((int)res.StatusCode>=300&&(int)res.StatusCode<=399){
                        string loc=res.Headers["Location"];
                        if(String.IsNullOrEmpty(loc))throw new InvalidDataException();
                        uri=new Uri(uri,loc);continue;
                    }
                    if(res.StatusCode!=HttpStatusCode.OK||res.ContentLength>=0&&res.ContentLength!=p.Size)throw new InvalidDataException();
                    using(var input=res.GetResponseStream())Copy(input,dest,p,progress,token);
                    return;
                }
            }
            throw new InvalidDataException();
        }
        internal static void Copy(Stream src,Stream dest,Part p,Action<long> progress,CancellationToken cancel){
            byte[] block=new byte[65536];long done=0;
            for(;;){
                cancel.ThrowIfCancellationRequested();
                int n=src.Read(block,0,block.Length);
                if(n==0)break;
                done+=n;if(done>p.Size)throw new InvalidDataException();
                dest.Write(block,0,n);
                if(progress!=null)progress(done);
            }
            if(done!=p.Size)throw new EndOfStreamException();
        }
        string Temp(){return Path.Combine(Folder,"load-"+Guid.NewGuid().ToString("N")+".part");}
        static void WriteChecked(string file,Part p,Action<Stream> fill){
            using(var f=new FileStream(file,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None)){
                fill(f);f.Flush();
                if(!Match(f,p))throw new InvalidDataException();
            }
        }
        void Install(Part p,Action<Stream> fill,CancellationToken cancel){
            string dest=Path.Combine(Folder,p.Name);
            if(ValidFile(dest,p))return;
            string tmp=Temp();
            try{
                WriteChecked(tmp,p,fill);
                cancel.ThrowIfCancellationRequested();
                ValidateRoot(false);
                if(File.Exists(dest)){
                    if(Linked(dest))throw new IOException();
                    File.Replace(tmp,dest,null,true);
                }else File.Move(tmp,dest);
            }finally{if(File.Exists(tmp))File.Delete(tmp);}
        }
        internal delegate void Transfer(Part p,Stream destination,Action<long> progress,CancellationToken cancel);
        internal void Prepare(bool full,Action<string> note,CancellationToken token,Transfer transfer=null){
            token.ThrowIfCancellationRequested();ValidateRoot(true);
            if(transfer==null)transfer=Fetch;
            var need=Files.Take(full?Files.Length:LightCount).Where(f=>!ValidFile(Path.Combine(Folder,f.Name),f)).ToList();
            bool runtime=need.Any(p=>p.Url.StartsWith("onnxruntime/",StringComparison.Ordinal));
            var downloads=need.Where(p=>p.Url.StartsWith("https:",StringComparison.Ordinal)).ToList();
            long total=(runtime?Runtime.Size:0)+downloads.Sum(p=>(long)p.Size),done=0;
            Action<long> report=b=>{if(note!=null)note("下载组件 "+((done+b)/1000000)+" / "+((total+999999)/1000000)+" MB");};
            if(total>0)report(0);
            if(runtime){
                string tmp=Temp();
                try{
                    WriteChecked(tmp,Runtime,f=>transfer(Runtime,f,report,token));
                    using(var f=File.OpenRead(tmp))
                    using(var zip=new ZipArchive(f,ZipArchiveMode.Read)){
                        foreach(var p in Files.Take(4)){
                            token.ThrowIfCancellationRequested();
                            var entry=zip.GetEntry(p.Url);
                            if(entry==null||entry.Length!=p.Size)throw new InvalidDataException();
                            Install(p,o=>{using(var input=entry.Open())Copy(input,o,p,null,token);},token);
                        }
                    }
                    done+=Runtime.Size;
                }finally{if(File.Exists(tmp))File.Delete(tmp);}
            }
            foreach(var p in downloads){
                token.ThrowIfCancellationRequested();
                Install(p,f=>transfer(p,f,report,token),token);
                done+=p.Size;
            }
        }
    }
}
