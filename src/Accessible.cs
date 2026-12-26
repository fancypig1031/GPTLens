using System;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Automation;
using System.Text;

namespace Lens {
    internal class Label {
        public string Text;
        public bool Button;
        public Label(string s,bool b=false){Text=s;Button=b;}
    }
    internal static class Transcript {
        static readonly Regex Role=new Regex(@"^(你说|您说|您說|你說|You said|ChatGPT 说|ChatGPT说|ChatGPT 說|ChatGPT說|ChatGPT said)\s*[:：]?$",RegexOptions.IgnoreCase);
        static readonly Regex Copy=new Regex(@"^(Copy|Copy response|Copy message|Copy answer|复制|复制回复|复制回答|复制消息|複製|複製訊息|複製回答|複製回覆)$",RegexOptions.IgnoreCase);
        static readonly Regex Stop=new Regex(@"^(Stop generating|Stop streaming|停止生成|停止回答|停止串流)$",RegexOptions.IgnoreCase);
        public static List<Observation> Extract(IList<Label> labels,string src,string thread){
            var result=new List<Observation>();
            string selected="",prompt="";bool writing=false;
            var content=new StringBuilder();Observation message=null;
            bool user=false,complete=false;
            var duplicates=new Dictionary<string,int>();
            Action finish=()=>{
                if(user){prompt=content.ToString().Trim();}
                if(message!=null){
                    message.Answer=content.ToString().Trim();
                    message.Partial=message.Answer.Length>=64000;
                    string digest=Data.Hash(thread+"\n"+prompt+"\n"+message.Answer);
                    int ordinal;duplicates.TryGetValue(digest,out ordinal);
                    message.Id=src+"-"+digest+"-"+ordinal;
                    duplicates[digest]=ordinal+1;
                    message.Selection=selected;
                    if(message.Answer!="")result.Add(message);
                }
                content.Clear();message=null;complete=false;
            };
            foreach(var label in labels){
                string s=label.Text.Trim();if(s=="")continue;
                if(!label.Button&&s.Length<30&&Role.IsMatch(s)){
                    finish();user=!s.StartsWith("ChatGPT",StringComparison.OrdinalIgnoreCase);
                    if(!user)message=new Observation{Source=src,Thread=thread,Prompt=prompt,FlatText=true,Evidence="界面选择"};
                    continue;
                }
                if(!label.Button&&complete&&message!=null){
                    string hint=Data.Annotation(s);
                    if(hint!=""){message.Model=hint;message.Evidence="回复操作区标记";message.Strength=2;}
                    continue;
                }
                if(label.Button){
                    if(Stop.IsMatch(s))writing=true;
                    if((message==null&&!user)||complete){
                        var match=Regex.Match(s,@"^(?:模型选择器[，,：: ]*(?:当前模型[为：: ]*)?|Model selector[,: ]*(?:current model is )?|ChatGPT )(.{2,65})$",RegexOptions.IgnoreCase);
                        if(match.Success)selected=Data.CleanModel(match.Groups[1].Value);
                    }
                    if(message!=null){
                        var model=Data.Annotation(s);
                        if(model!=""){message.Model=model;message.Evidence="回复旁的使用标记";message.Strength=3;}
                        if(Copy.IsMatch(s))complete=true;
                    }
                    continue;
                }
                if((user||message!=null)&&!complete&&content.Length<64000)content.AppendLine(s);
            }
            if(!writing)finish();
            if(result.Count>0){
                var book=new ContextBook();var trail=new QuestionTrail();
                var directions=new LocalDirectives.Memory();
                foreach(var row in result.Skip(Math.Max(0,result.Count-40)))if(!row.Partial){
                    row.Stats.Context=trail.Read(row.Id,row.At,thread,row.Prompt,false);
                    row.Stats.Terms=book.Read(row.Id,row.At,row.Prompt,row.Answer,false);
                    row.Stats.LocalRules=directions.Read(row.Id,row.At,row.Prompt,false);
                }
                foreach(var item in result.Take(result.Count-1))item.Selection="";
                if(selected!="")result.Last().Selection=selected;
            }
            return result;
        }
    }

    // Passive accessibility reader: no click, focus, edit, navigation, clipboard or screenshot operations.
    internal sealed class ScreenSource {
        [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
        readonly Action<Report> emit;
        readonly Func<bool> extension;
        public volatile bool Enabled=true,Web=true;
        internal LocalMonitor Local;
        public volatile string Status="等待前台聊天",BrowserStatus="等待前台网页";
        readonly Dictionary<string,DateTime> stable=new Dictionary<string,DateTime>();
        readonly Dictionary<string,string> sent=new Dictionary<string,string>();
        readonly Dictionary<string,string> lastSeen=new Dictionary<string,string>();
        public ScreenSource(Action<Report> callback,Func<bool> connected){emit=callback;extension=connected;}
        static bool ChatSite(AutomationElement window){
            var fields=window.FindAll(TreeScope.Descendants,new AndCondition(
                new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Edit),
                new OrCondition(new PropertyCondition(AutomationElement.AutomationIdProperty,"addressEditBox"),
                    new PropertyCondition(AutomationElement.AutomationIdProperty,"view_1022"),
                    new PropertyCondition(AutomationElement.AutomationIdProperty,"urlbar-input"),
                    new PropertyCondition(AutomationElement.NameProperty,"Address and search bar"),
                    new PropertyCondition(AutomationElement.NameProperty,"地址栏和搜索栏"),
                    new PropertyCondition(AutomationElement.NameProperty,"地址和搜索栏"))));
            foreach(AutomationElement f in fields){
                object obj;
                if(f.TryGetCurrentPattern(ValuePattern.Pattern,out obj)){
                    string url=((ValuePattern)obj).Current.Value;
                    if(Regex.IsMatch(url,@"^(?:https://)?(?:chatgpt\.com|chat\.openai\.com)(?:/|$)",RegexOptions.IgnoreCase))return true;
                }
            }
            return false;
        }
        static List<Label> Labels(AutomationElement document) {
            var data=new List<Label>();
            var req=new CacheRequest();
            {
                req.AutomationElementMode=AutomationElementMode.None;
                req.Add(AutomationElement.NameProperty);req.Add(AutomationElement.ControlTypeProperty);
                req.Add(AutomationElement.HelpTextProperty);
                using(req.Activate()){
                    var elements=document.FindAll(TreeScope.Descendants,new OrCondition(
                        new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Text),
                        new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Button),
                        new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Header)));
                    foreach(AutomationElement e in elements){
                        if(data.Count>16000)break;
                        var s=e.Cached.Name;
                        bool button=e.Cached.ControlType==ControlType.Button;
                        if(!String.IsNullOrWhiteSpace(s))data.Add(new Label(s,button));
                        if(button){
                            string hint=e.Cached.HelpText;
                            if(!String.IsNullOrWhiteSpace(hint)&&hint!=s&&Data.Annotation(hint)!="")data.Add(new Label(hint,true));
                        }
                    }
                }
            }
            return data;
        }
        public void Tick(){
            IntPtr handle=GetForegroundWindow();
            if(handle==IntPtr.Zero)return;
            uint pid;GetWindowThreadProcessId(handle,out pid);
            string name;
            using(var proc=Process.GetProcessById((int)pid))name=proc.ProcessName.ToLowerInvariant();
            bool web=name=="msedge"||name=="chrome"||name=="firefox"||name=="brave";
            bool linked=web&&extension();
            if(web?(!Web||linked&&(Local==null||!Local.NeedScreen())):(!Enabled||name!="chatgpt"))return;
            var win=AutomationElement.FromHandle(handle);
            if(web&&!ChatSite(win)){ BrowserStatus="未识别到网站地址";return;}
            string src=web?"网页":"桌面";
            var docs=win.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Document));
            var msgs=new List<Observation>();
            string thread=src+Data.Hash(handle.ToString()+win.Current.Name);
            foreach(AutomationElement doc in docs){
                if(doc.Current.IsOffscreen)continue;
                msgs=Transcript.Extract(Labels(doc),src,thread);
                if(msgs.Count>0)break;
            }
            if(GetForegroundWindow()!=handle)return;
            if(linked){
                // Never merge by time or by position. Only an exact pair
                // digest from the same displayed question and answer joins.
                foreach(var match in msgs.Skip(Math.Max(0,msgs.Count-16)))Local.MatchVisible(match);
                return;
            }
            if(!web&&WorkIndex.Matched(msgs)){Status="工作对话 · 已由 Codex 处理";return;}
            string status=msgs.Count==0?"未读到对话标记":"已识别 · "+msgs.Count+" 条";
            if(web)BrowserStatus=status;else Status=status;
            if(stable.Count>2000)stable.Clear();
            if(sent.Count>2500)sent.Clear();
            if(lastSeen.Count>400)lastSeen.Clear();
            string previous;
            bool known=lastSeen.TryGetValue(thread,out previous);
            if(!known&&msgs.Count>0)lastSeen[thread]=msgs.Last().Id;
            foreach(var o in msgs.Skip(Math.Max(0,msgs.Count-16))){
                var key=o.Id;string version=o.Model+"|"+o.Selection;
                string prev;if(sent.TryGetValue(key,out prev)&&(prev==version||o.Model==""))continue;
                DateTime first;
                if(!stable.TryGetValue(key,out first)){stable[key]=DateTime.Now;continue;}
                if((DateTime.Now-first).TotalSeconds<(o.Strength>=2?1.6:2.7))continue;
                o.FreshMessage=known&&o==msgs.Last()&&previous!=key&&msgs.Count>1&&msgs[msgs.Count-2].Id==previous;
                if(o==msgs.Last())lastSeen[thread]=key;
                sent[key]=version;
                o.Note="界面读取 · 时间为发现时间";
                var record=Analysis.Evaluate(o);
                if(Local!=null)Local.Capture(record,o);
                emit(record);
            }
        }
        public void Run(){
            while(true){
                try{if(Enabled||Web)Tick();}
                catch{Status="界面暂不可读";}Thread.Sleep(2000);
            }
        }
    }
}
