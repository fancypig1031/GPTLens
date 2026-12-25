using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Linq;
using System.Collections.Generic;
using System.Web.Script.Serialization;

namespace Lens {
    // Writes require an explicit choice in GPT Lens. Trust remains with Codex.
    // Edit one array in place, preserving unrelated commands and their formatting.
    internal sealed class HookSetup {
        const string Event="PostModelRequest";
        readonly string path,program;
        static readonly UTF8Encoding StrictUtf8=new UTF8Encoding(false,true);
        public HookSetup(string home,string directory){
            path=Path.Combine(home,"hooks.json");
            program=Path.GetFullPath(Path.Combine(directory,"GPTLens.Capture.exe")).Replace('\\','/');
        }
        string Command {get{return (program.IndexOfAny(new[]{' ','(',')'})<0?program:"\""+program+"\"")+" --post-model-request";}}
        static bool Ours(object obj){
            var group=obj as Dictionary<string,object>;
            var hooks=group.Get("hooks") as object[];
            if(group==null||group.Count!=1||hooks==null||hooks.Length!=1)return false;
            var handler=hooks[0] as Dictionary<string,object>;
            return handler.Str("type")=="command"&&Regex.IsMatch(handler.Str("command"),
                @"\A""?[A-Za-z]:/[\p{L}\p{N}\p{M}._()/ +\-]*/GPTLens\.Capture\.exe""? --post-model-request\z",RegexOptions.IgnoreCase)&&
                true.Equals(handler.Get("async"))&&handler.Count==4&&handler.Get("timeout") is int&&
                (int)handler.Get("timeout")==3;
        }
        static Match Locate(string json,string property,string symbol){
            var matches=Regex.Matches(json,@"(?<!\\)"""+property+@"""\s*:\s*"+Regex.Escape(symbol));
            if(matches.Count!=1)throw new InvalidDataException("无法唯一定位 hooks.json 中的配置，文件未更改。");
            return matches[0];
        }
        static int ArrayEnd(string text,int start){
            int depth=0;bool str=false;
            for(int i=start;i<text.Length;i++){
                char c=text[i];
                if(str&&c=='\\'){i++;continue;}
                if(c=='"')str=!str;
                if(str)continue;
                if(c=='[')depth++;
                if(c==']'&&--depth==0)return i;
            }
            throw new InvalidDataException("无法读取钩子列表，文件未更改。");
        }
        // Remove the chosen array element and its adjoining comma without
        // reserializing any other user's command, even with nested JSON.
        static string WithoutGroup(string text,int start,int end,int index,int count){
            var separators=new List<int>();
            bool quoted=false;
            int depth=0;
            for(int i=start;i<end;i++){
                char c=text[i];
                if(quoted&&c=='\\'){i++;continue;}
                if(c=='"')quoted=!quoted;
                if(quoted)continue;
                if(c=='['||c=='{')depth++;
                if(c==']'||c=='}')depth--;
                if(depth==0&&c==',')separators.Add(i);
            }
            if(quoted||depth!=0||index<0||separators.Count!=count-1)
                throw new InvalidDataException("无法安全分离原钩子，文件未更改。");
            int from=index==0?start:separators[index-1]+1;
            if(index==count-1)return text.Remove(from-1,end-from+1);
            return text.Remove(from,separators[index]+1-from);
        }
        static object[] Groups(string json,out Dictionary<string,object> hooks){
            var root=Data.Parse(json);
            if(root!=null&&root.Count==0&&Regex.IsMatch(json,@"\A\s*\{\s*\}\s*\z")){
                hooks=new Dictionary<string,object>();return new object[0];
            }
            hooks=root.Obj("hooks");
            if(hooks==null)throw new InvalidDataException("hooks.json 格式不兼容，未更改。");
            if(!hooks.ContainsKey(Event))return new object[0];
            var groups=hooks.Get(Event) as object[];
            if(groups==null)throw new InvalidDataException("PostModelRequest 格式不兼容，未更改。");
            return groups;
        }
        string Read(){
            if(!File.Exists(path))return "{\"hooks\":{}}";
            var file=new FileInfo(path);
            if(file.Length>1048576||(file.Attributes&FileAttributes.ReparsePoint)!=0)
                throw new InvalidDataException("无法安全编辑此 hooks.json，未更改。");
            return File.ReadAllText(path,StrictUtf8);
        }
        public bool Installed(){
            Dictionary<string,object> hooks;return Groups(Read(),out hooks).Any(Ours);
        }
        static string Target(string input){
            Dictionary<string,object> hooks;
            var groups=Groups(input,out hooks);
            if(!Regex.IsMatch(input,@"\A\s*\{\s*\}\s*\z"))Locate(input,"hooks","{");
            if(hooks.ContainsKey(Event))Locate(input,Event,"[");
            var found=groups.Where(Ours).ToArray();
            if(found.Length>1||Regex.Matches(input,@"GPTLens\.Capture\.exe",RegexOptions.IgnoreCase).Count!=found.Length)
                throw new InvalidDataException("检测到其他 GPT Lens 配置，请检查 Codex 的 Hooks。");
            if(found.Length==0)return "";
            var group=(Dictionary<string,object>)found[0];
            var command=((Dictionary<string,object>)((object[])group["hooks"])[0]).Str("command");
            return command.Substring(0,command.Length-" --post-model-request".Length).Trim('"');
        }
        public string TargetPath(){return Target(Read());}
        internal string ProgramPath {get{return program;}}
        internal string Change(string input,bool enable){
            Dictionary<string,object> hooks;
            var groups=Groups(input,out hooks);
            if(groups.Any(Ours)==enable)return input;
            if(enable&&Regex.IsMatch(input,@"\A\s*\{\s*\}\s*\z"))input="{\"hooks\":{}}";
            var json=new JavaScriptSerializer();
            string pattern=json.Serialize(new {hooks=new[]{new {type="command",command=Command,@async=true,timeout=3}}});
            string updated;
            if(!hooks.ContainsKey(Event)){
                Match match=Locate(input,"hooks","{");
                updated=input.Insert(match.Index+match.Length,"\""+Event+"\":["+pattern+"]"+(hooks.Count>0?",":""));
            }else{
                var match=Locate(input,Event,"[");
                int start=match.Index+match.Length;
                if(enable)updated=input.Insert(start,pattern+(groups.Length>0?",":""));
                else{
                    int end=ArrayEnd(input,start-1);
                    var remaining=groups.Where(o=>!Ours(o)).ToArray();
                    if(remaining.Length>0)updated=WithoutGroup(input,start,end,Array.FindIndex(groups,Ours),groups.Length);
                    else {
                        int first=match.Index,last=end+1;
                        while(last<input.Length&&Char.IsWhiteSpace(input[last]))last++;
                        if(last<input.Length&&input[last]==',')last++;
                        else {
                            last=end+1;
                            int p=first-1;while(p>=0&&Char.IsWhiteSpace(input[p]))p--;
                            if(p>=0&&input[p]==',')first=p;
                        }
                        updated=input.Remove(first,last-first);
                    }
                }
            }
            Dictionary<string,object> after;
            var modified=Groups(updated,out after);
            if(modified.Any(Ours)!=enable||json.Serialize(modified.Where(o=>!Ours(o)).ToArray())!=json.Serialize(groups.Where(o=>!Ours(o)).ToArray())||
               hooks.Keys.Any(k=>k!=Event&&json.Serialize(hooks.Get(k))!=json.Serialize(after.Get(k))))
                throw new InvalidDataException("无法保留其他钩子，文件未更改。");
            return updated;
        }
        public void Set(bool enable,string repairTarget=null){
            if(enable&&(!File.Exists(program)||!Regex.IsMatch(program,@"\A[A-Za-z]:/[\p{L}\p{N}\p{M}._()/ +\-]+\z")))
                throw new InvalidDataException("请将完整程序解压到本机常规目录后再启用。");
            bool exists=File.Exists(path);
            string before=Read();
            string current=Target(before);
            if(repairTarget!=null&&(!enable||current==""||!String.Equals(current,repairTarget,StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("绑定已变化，请重新检查。");
            if(repairTarget!=null&&!String.Equals(current,program,StringComparison.OrdinalIgnoreCase)&&File.Exists(current))
                throw new InvalidDataException("原采集组件仍可用，已保留原绑定。");
            string after=before;
            if(repairTarget!=null&&!String.Equals(current,program,StringComparison.OrdinalIgnoreCase)){
                // Replace only the command string. Other groups keep their
                // formatting and position even when a helper has been moved.
                var json=new JavaScriptSerializer();
                Dictionary<string,object> hooks;
                var group=(Dictionary<string,object>)Groups(before,out hooks).Single(Ours);
                string previous=((Dictionary<string,object>)((object[])group["hooks"])[0]).Str("command");
                string literal=json.Serialize(previous);
                int i=before.IndexOf(literal,StringComparison.Ordinal);
                if(i<0||i!=before.LastIndexOf(literal,StringComparison.Ordinal))
                    throw new InvalidDataException("无法安全替换旧路径，请在设置中检查原绑定。");
                after=before.Remove(i,literal.Length).Insert(i,json.Serialize(Command));
                if(Target(after)!=program)throw new InvalidDataException("未能验证新路径，原配置已保留。");
            }else after=Change(before,enable);
            if(before==after)return;
            string tag=Guid.NewGuid().ToString("N");
            string temp=path+".gptlens-"+tag+".tmp";
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            try{
                File.WriteAllText(temp,after,StrictUtf8);
                if(File.Exists(path)!=exists||Read()!=before)throw new IOException("配置正在被修改，请重试。");
                if(exists)File.Replace(temp,path,path+".gptlens-"+tag+".bak",true);
                else File.Move(temp,path);
            }finally{if(File.Exists(temp))File.Delete(temp);}
        }
    }
}
