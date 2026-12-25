using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace Lens {
    internal enum BindingState { Unavailable, Offer, Skipped, Missing, Waiting, Pending, Configured, Conflict }

    // This is a local first-run choice, not a Codex trust decision. No files are
    // created during detection. The helper is a build resource and never fetched.
    internal sealed class CodexBinding {
        readonly string home,root,folder,choice;
        readonly byte[] image;
        public readonly HookSetup Setup;
        public BindingState State {get;private set;}
        public string Problem {get;private set;}
        public long PendingSince {get;private set;}
        string previous="";
        public CodexBinding(string codexHome,string localRoot){
            home=Path.GetFullPath(codexHome);
            root=Path.GetFullPath(localRoot);
            choice=Path.Combine(root,"codex-binding-"+Data.Hash(home.TrimEnd('\\','/').ToUpperInvariant())+".state");
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("GPTLens.Capture.exe")){
                if(stream==null||stream.Length<1024||stream.Length>1048576)throw new InvalidDataException("未找到采集组件。");
                using(var buffer=new MemoryStream()){stream.CopyTo(buffer);image=buffer.ToArray();}
            }
            string id;
            using(var hash=SHA256.Create())id=BitConverter.ToString(hash.ComputeHash(image),0,12).Replace("-","");
            folder=Path.Combine(root,"capture",id);
            Setup=new HookSetup(home,folder);
            Inspect();
        }
        static bool Link(string file){return (File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0;}
        string Choice(){
            if(!File.Exists(choice))return "";
            if(Link(choice)||new FileInfo(choice).Length>100)return "skip";
            return File.ReadAllText(choice).Trim();
        }
        void SaveChoice(string value){
            try{
                Directory.CreateDirectory(root);
                if(Link(root)||File.Exists(choice)&&Link(choice))throw new IOException();
                File.WriteAllText(choice,value);
            }catch{Problem="无法保存本次选择，重新启动时会再次检查。";}
        }
        bool InlineCommand(){
            string config=Path.Combine(home,"config.toml");
            if(!File.Exists(config))return false;
            if(Link(config)||new FileInfo(config).Length>2097152)throw new InvalidDataException("请先检查 Codex 配置文件。");
            // An inline handler can coexist with hooks.json. Do not add a
            // duplicate. Never read or alter unrelated credentials or trust.
            return File.ReadLines(config).Any(s=>Regex.IsMatch(s,@"^\s*(?:command\s*=|[^#]*\bcommand\s*=).*?GPTLens\.Capture\.exe",
                RegexOptions.CultureInvariant|RegexOptions.IgnoreCase,TimeSpan.FromMilliseconds(60)));
        }
        public void Inspect(){
            PendingSince=0;Problem="";previous="";
            try{
                if(!Directory.Exists(home)||(!Directory.Exists(Path.Combine(home,"sessions"))&&
                    !File.Exists(Path.Combine(home,"config.toml"))&&!File.Exists(Path.Combine(home,"hooks.json")))){
                    State=BindingState.Unavailable;return;
                }
                previous=Setup.TargetPath();
                if(InlineCommand())throw new InvalidDataException("检测到 config.toml 已有 GPT Lens 命令，未重复绑定。");
                string decision=Choice();
                if(previous!=""){
                    if(!File.Exists(previous)){
                        State=decision=="skip-missing"?BindingState.Skipped:BindingState.Missing;
                        return;
                    }
                    if(String.Equals(previous,Setup.ProgramPath,StringComparison.OrdinalIgnoreCase))VerifyHelper();
                    long at;
                    if((decision.StartsWith("wait ",StringComparison.Ordinal)||decision.StartsWith("hide ",StringComparison.Ordinal))&&Int64.TryParse(decision.Substring(5),
                        NumberStyles.None,CultureInfo.InvariantCulture,out at)&&at>0&&at<=DateTime.UtcNow.AddMinutes(2).Ticks){
                        PendingSince=at;State=decision.StartsWith("wait ",StringComparison.Ordinal)?BindingState.Waiting:BindingState.Pending;
                    }else State=BindingState.Configured;
                    return;
                }
                State=decision==""?BindingState.Offer:BindingState.Skipped;
            }catch(InvalidDataException ex){State=BindingState.Conflict;Problem=ex.Message;}
            catch{State=BindingState.Conflict;Problem="无法安全检查原配置，未更改。";}
        }
        public bool NeedsRepair {get{return previous!=""&&!File.Exists(previous);}}
        void PlaceHelper(){
            if(!Regex.IsMatch(Setup.ProgramPath,@"\A[A-Za-z]:/[\p{L}\p{N}\p{M}._()/ +\-]+\z"))
                throw new InvalidDataException("本机组件路径不适合自动配置。");
            foreach(var dir in new[]{root,Path.Combine(root,"capture"),folder}){
                Directory.CreateDirectory(dir);
                if(Link(dir))throw new InvalidDataException("组件目录含重定向，未安装。");
            }
            string exe=Setup.ProgramPath;
            if(!File.Exists(exe)){
                string temp=Path.Combine(folder,Guid.NewGuid().ToString("N")+".tmp");
                try{
                    using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))output.Write(image,0,image.Length);
                    File.Move(temp,exe);
                }finally{if(File.Exists(temp))File.Delete(temp);}
            }
            VerifyHelper();
        }
        void VerifyHelper(){
            string exe=Setup.ProgramPath;
            if(Link(root)||Link(Path.Combine(root,"capture"))||Link(folder)||Link(exe)||
               new FileInfo(exe).Length!=image.Length||!File.ReadAllBytes(exe).SequenceEqual(image))
                throw new InvalidDataException("现有组件与发行包不符，未覆盖文件。");
        }
        // Revalidate what the user saw. A concurrent configuration change
        // cannot silently turn initial setup into a path replacement.
        public void Enable(){
            var expected=previous;
            Inspect();
            if(State==BindingState.Configured||State==BindingState.Waiting||State==BindingState.Pending)return;
            if(State==BindingState.Unavailable)throw new InvalidDataException("请先在本机启动一次 Codex。");
            if(State==BindingState.Conflict)throw new InvalidDataException(Problem);
            if(expected!=previous)throw new InvalidDataException("配置已经变化，请重新检查。");
            long now=DateTime.UtcNow.Ticks;
            PlaceHelper();
            Setup.Set(true,previous==""?null:previous);
            if(!String.Equals(Setup.TargetPath(),Setup.ProgramPath,StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("已检测到另一份绑定，未重复添加。");
            previous=Setup.ProgramPath;
            State=BindingState.Waiting;PendingSince=now;
            SaveChoice("wait "+now.ToString(CultureInfo.InvariantCulture));
        }
        public void Disable(){
            string expected=previous;
            Inspect();
            if(State==BindingState.Conflict||previous==""||previous!=expected)
                throw new InvalidDataException("绑定已变化，请重新检查。");
            Setup.Set(false);
            PendingSince=0;previous="";State=BindingState.Skipped;
            SaveChoice("skip");
        }
        public void Dismiss(){
            if(State==BindingState.Waiting){SaveChoice("hide "+PendingSince.ToString(CultureInfo.InvariantCulture));State=BindingState.Pending;}
            else if(State==BindingState.Offer||State==BindingState.Missing){
                SaveChoice(State==BindingState.Missing?"skip-missing":"skip");State=BindingState.Skipped;
            }
        }
        public bool Received(Report row){
            if((State!=BindingState.Waiting&&State!=BindingState.Pending)||row==null||row.Source!="Codex"||row.Requests==null||
                row.Requests.Time<PendingSince||row.Requests.Time>DateTime.UtcNow.AddMinutes(2).Ticks||
                row.Requests.Completed+row.Requests.Cancelled+row.Requests.Failed<1)return false;
            State=BindingState.Configured;SaveChoice("configured");PendingSince=0;return true;
        }
    }
}
