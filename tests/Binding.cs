using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Lens {
    partial class Tests {
        static Button FindBindingButton(Panel panel,string label){
            foreach(var element in panel.Children){
                var button=element as Button;
                if(button!=null&&String.Equals(button.Content,label))return button;
                var child=element as Panel;
                if(child!=null){var match=FindBindingButton(child,label);if(match!=null)return match;}
            }
            return null;
        }
        static void BindingTests(){
            string bin=AppDomain.CurrentDomain.BaseDirectory,dir=Path.Combine(bin,"fixture-"+Guid.NewGuid().ToString("N"));
            string home=Path.Combine(dir,"codex"),local=Path.Combine(dir,"本机 目录 (1)"),json=Path.Combine(home,"hooks.json");
            Func<CodexBinding> read=()=>new CodexBinding(home,local);
            var binding=read();
            Verify(binding.State==BindingState.Unavailable&&!Directory.Exists(dir),"no Codex must not create home");
            Directory.CreateDirectory(Path.Combine(home,"sessions"));
            binding.Inspect();
            var view=new LensApp(true,null,binding);
            var card=view.UI<Border>("HookWelcome");
            Verify(card.Visibility==Visibility.Visible&&binding.State==BindingState.Offer,"offer on first detection");
            Render(view,"bind-offer");
            Verify(!Directory.Exists(local)&&!File.Exists(json),"no write before opting in");
            ClickProjectButton(view.UI<Button>("BindCodex"));
            Verify(binding.State==BindingState.Waiting&&binding.Setup.Installed()&&File.Exists(json),"one click configures new home");
            Verify(File.ReadAllBytes(binding.Setup.ProgramPath).SequenceEqual(File.ReadAllBytes(Path.Combine(bin,"GPTLens.Capture.exe"))),"embedded helper byte match");
            Verify(binding.Setup.TargetPath()==binding.Setup.ProgramPath&&binding.Setup.ProgramPath.Contains("/capture/"),"fixed local command path with spaces");
            var start=read();
            Verify(start.State==BindingState.Waiting&&start.PendingSince==binding.PendingSince,"pending persisted");
            string first=File.ReadAllText(json);start.Enable();
            Verify(File.ReadAllText(json)==first&&Directory.GetFiles(home,"*.bak").Length==0,"no duplicate hook on retry");
            Render(view,"bind-wait");
            var stale=ProjectReport("项目","A","old",16,2,true);
            view.Accept(stale);
            Verify(binding.State==BindingState.Waiting,"historical callback cannot validate new command");
            ClickProjectButton(view.UI<Button>("SkipBinding"));
            Verify(card.Visibility==Visibility.Collapsed&&read().State==BindingState.Pending,"dismiss waiting keeps pending timestamp");
            view.Open("settings");
            Verify(view.UI<StackPanel>("Panel").Children.OfType<TextBlock>().Any(t=>t.Text.Contains("等待首次回调")),"old events do not hide pending approval");
            view.Open("");
            var live=ProjectReport("项目","A","new",0,1,true);
            live.Requests.Time=DateTime.UtcNow.Ticks;
            view.Accept(live);
            Verify(read().State==BindingState.Configured&&view.UI<TextBlock>("HookTitle").Text.Contains("已接通"),"fresh callback confirms setup");
            Render(view,"bind-done");
            view.Open("settings");
            Action<string> click=label=>ClickProjectButton(FindBindingButton(view.UI<StackPanel>("Panel"),label));
            click("管理 Codex 请求记录");click("移除本工具的钩子");
            Verify(!binding.Setup.Installed()&&read().State==BindingState.Skipped,"remove in settings without repeat prompt");
            string other="{\n \"hooks\" : { \"Stop\": [{\"hooks\":[{\"type\":\"command\",\"command\":\"sample\"}]}]}\n}";
            File.WriteAllText(json,other);
            click("启用 Codex 请求记录…");click("启用并自动绑定");
            Verify(binding.Setup.Installed()&&Directory.GetFiles(home,"*.bak").Any(f=>File.ReadAllText(f)==other),"settings opt-in backs up existing hooks");
            binding.Disable();Verify(File.ReadAllText(json)==other,"restore unrelated handlers");
            string archive=Path.Combine(dir,"original");
            var old=new HookSetup(home,bin);
            old.Set(true);string legacy=File.ReadAllText(json);
            var keep=new CodexBinding(home,archive);
            keep.Enable();
            Verify(keep.State==BindingState.Configured&&legacy==File.ReadAllText(json)&&!Directory.Exists(archive),"existing valid helper untouched");
            var moved=new HookSetup(home,Path.Combine(dir,"已移除的文件夹"));
            File.WriteAllText(json,moved.Change(other,true));
            var repair=new CodexBinding(home,archive);
            Verify(repair.State==BindingState.Missing,"detect stale helper");
            var fix=new LensApp(true,null,repair);
            ClickProjectButton(fix.UI<Button>("BindCodex"));
            Verify(repair.State==BindingState.Waiting&&repair.Setup.TargetPath()==repair.Setup.ProgramPath&&File.Exists(repair.Setup.ProgramPath),"repair in place");
            repair.Disable();Verify(File.ReadAllText(json)==other,"repair preserved original configuration");
            File.WriteAllText(json,"{bad");
            Verify(read().State==BindingState.Conflict&&File.ReadAllText(json)=="{bad","no edits to malformed config");
            File.WriteAllText(json,legacy.Replace("--post-model-request","--different"));
            Verify(read().State==BindingState.Conflict,"unknown GPT Lens command not overwritten");
            string toml=Path.Combine(home,"config.toml");
            File.WriteAllText(json,"{}");File.WriteAllText(toml,"[hooks]\ncommand = 'C:/Tools/GPTLens.Capture.exe --post-model-request'");
            Verify(read().State==BindingState.Conflict,"no extra binding for inline command");
            File.WriteAllText(toml,"# command = 'C:/Tools/GPTLens.Capture.exe --post-model-request'\n");
            var optional=new CodexBinding(home,Path.Combine(dir,"optional"));
            Verify(optional.State==BindingState.Offer,"empty object and commented example accepted");
            var skip=new LensApp(true,null,optional);
            ClickProjectButton(skip.UI<Button>("SkipBinding"));optional.Inspect();
            Verify(optional.State==BindingState.Skipped&&!File.Exists(optional.Setup.ProgramPath)&&File.ReadAllText(json)=="{}","declining leaves config alone");
            optional.Enable();Verify(optional.Setup.Installed(),"explicit enable after skipping");
            optional.Disable();
            File.WriteAllText(optional.Setup.ProgramPath,"mismatch");
            string prior=File.ReadAllText(json);
            bool blocked=false;try{optional.Enable();}catch(InvalidDataException){blocked=true;}
            Verify(blocked&&File.ReadAllText(json)==prior&&File.ReadAllText(optional.Setup.ProgramPath)=="mismatch","helper mismatch aborts safely");
            var late=read();
            File.WriteAllText(json,moved.Change(other,true));
            blocked=false;try{late.Enable();}catch(InvalidDataException){blocked=true;}
            Verify(blocked&&late.NeedsRepair,"no unreviewed path replacement on concurrent edit");
            string spaced="{ \"hooks\" : { \"PostModelRequest\" : [\n  {\"hooks\": [ { \"type\": \"command\", \"command\": \"other,[1,2]\" } ]}\n ] }}";
            Verify(old.Change(old.Change(spaced,true),false)==spaced,"remove without reformatting unrelated requests");
            File.WriteAllText(json,"{\"hooks\":{},\"hooks\":{}}");
            Verify(read().State==BindingState.Conflict,"duplicate hook objects rejected");
            File.WriteAllText(json,optional.Setup.Change(other,true));
            optional.Inspect();
            Verify(optional.State==BindingState.Conflict,"configured but mismatched binary is never shown as healthy");
            string second=Path.Combine(dir,"codex-2");
            Directory.CreateDirectory(Path.Combine(second,"sessions"));
            Verify(new CodexBinding(second,local).State==BindingState.Offer,"first-run choice scoped to Codex home");
        }
    }
}
