using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Lens {
    internal partial class LensApp {
        DateTime confirmedUntil,nextBindingCheck=DateTime.UtcNow.AddSeconds(30);
        string bindingError="";
        const string ReviewNote="在 Codex 的「设置 → Hooks」审核 GPTLens.Capture，再开始新一轮对话。收到回调后会自动确认。";
        const string BindingNote="自动备份并更新 hooks.json，需在 Codex 审核。型号、时间和次数在本机加密保存，最多 90 天。退出悬浮窗后仍记录，可在齿轮中移除。";

        void CheckBinding(){
            if(binding==null)return;
            var now=DateTime.UtcNow;
            if(confirmedUntil!=DateTime.MinValue&&now>=confirmedUntil){
                confirmedUntil=DateTime.MinValue;ShowBinding();
            }
            if(now<nextBindingCheck||paused||small||reviewingHook)return;
            nextBindingCheck=now.AddSeconds(30);
            var before=binding.State;
            if(before!=BindingState.Unavailable&&before!=BindingState.Offer&&before!=BindingState.Missing)return;
            binding.Inspect();
            if(before!=binding.State)Render();
        }
        void ShowBinding(){
            var box=UI<Border>("HookWelcome");
            if(binding==null||pane!=""||paused||small){box.Visibility=Visibility.Collapsed;return;}
            var state=binding.State;
            bool offer=state==BindingState.Offer||state==BindingState.Missing;
            bool wait=state==BindingState.Waiting;
            bool done=state==BindingState.Configured&&DateTime.UtcNow<confirmedUntil;
            bool issue=bindingError!="";
            if(!offer&&!wait&&!done&&!issue){box.Visibility=Visibility.Collapsed;return;}
            var title=Txt("HookTitle");
            title.Text=issue?"请检查 Codex 绑定":done?"Codex 请求记录已接通":wait?"已写入配置，等待首次回调":
                state==BindingState.Missing?"原采集组件已移走":"已检测到 Codex · 记录每次调用型号";
            title.Foreground=issue?danger:done?mint:white;
            Txt("HookMessage").Text=issue?bindingError:done?"已收到本机新回调。可在齿轮中查看连接状态。":wait?ReviewNote:BindingNote;
            var bind=Btn("BindCodex");
            bind.Content=state==BindingState.Missing?"修复绑定":"启用并自动绑定";
            bind.Visibility=offer&&!issue?Visibility.Visible:Visibility.Collapsed;
            var skip=Btn("SkipBinding");
            skip.Content=wait||issue?"知道了":"暂不启用";
            skip.Visibility=done&&!issue?Visibility.Collapsed:Visibility.Visible;
            box.Visibility=Visibility.Visible;
        }
        void ChangeBinding(bool enable){
            if(binding==null)return;
            bindingError=setupNotice="";
            confirmedUntil=DateTime.MinValue;
            try{
                if(enable)binding.Enable();
                else{
                    binding.Disable();
                    setupNotice="已移除 GPT Lens 钩子，请在 Codex 中重新加载配置。";
                }
                reviewingHook=false;
            }catch(InvalidDataException ex){bindingError=ex.Message;}
            catch{bindingError="无法更新绑定，请检查配置权限和本机组件目录。";}
            Render();
        }
        void HookPanel(){
            if(setupNotice!="")Line(setupNotice,muted);
            if(bindingError!="")Line(bindingError,danger);
            if(requests!=null&&requests.Status!="")Line(requests.Status,danger);
            if(binding==null)return;
            if(binding.Problem!=""&&binding.Problem!=bindingError)Line(binding.Problem,danger);
            var state=binding.State;
            if(state==BindingState.Unavailable){Line("未检测到本机 Codex。首次运行 Codex 后会自动检查。");return;}
            if(state==BindingState.Conflict)return;
            bool missing=binding.NeedsRepair;
            bool pending=state==BindingState.Waiting||state==BindingState.Pending;
            bool installed=pending||state==BindingState.Configured;
            if(!reviewingHook){
                if(missing)Line("未找到旧的采集组件，可以修复原绑定。",danger);
                else if(installed){
                    var latest=reports.Where(r=>r.Source=="Codex"&&r.Requests!=null&&r.Requests.Time>=binding.PendingSince)
                        .OrderByDescending(r=>r.Requests.Time).FirstOrDefault();
                    if(paused)Line("Codex 请求记录已暂停。");
                    else if(pending)Line("已配置，等待首次回调。"+ReviewNote);
                    else if(latest!=null)Line(fresh.ReceiptStatus(latest),latest.HasRequest?mint:danger);
                    else if(fresh.CountRequests>0)Line("已收到 Codex 请求记录。",mint);
                    else Line("已配置，暂未收到回调。"+ReviewNote);
                }else Line("可选 · 自动绑定后可逐次查看 Codex 调用型号。");
                ActionButton(missing?"检查旧绑定":installed?"管理 Codex 请求记录":"启用 Codex 请求记录…",
                    ()=>{reviewingHook=true;setupNotice=bindingError="";Render();});
                return;
            }
            Line("仅本机 Codex  ·  PostModelRequest",white);
            if(!installed)Line(BindingNote);
            else Line("移除后停止记录新调用。已有记录可单独清空。");
            var row=new StackPanel{Orientation=Orientation.Horizontal};panel.Children.Add(row);
            if(!installed)ActionButton(missing?"修复绑定":"启用并自动绑定",()=>ChangeBinding(true),row);
            if(installed||missing)ActionButton("移除本工具的钩子",()=>ChangeBinding(false),row);
            ActionButton("返回",()=>{reviewingHook=false;Render();},row);
            ActionButton("清空请求记录",()=>{
                if(requests==null)return;
                try{setupNotice="已清理 "+requests.Prune(true)+" 条请求记录。";}catch{setupNotice="清理请求记录失败。";}
                Render();
            });
        }
    }
}
