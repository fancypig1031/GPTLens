using System;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Lens {
    partial class Tests {
        // These developer-authored challenges are not adjudicated historical
        // replies. These suites were composed at different development stages.
        static void LanguageChecks(string root){
            var examples=new[]{
                new[]{"本次测试已全部通过","本次测试没有通过","所有测试都已通过"},
                new[]{"服务器已经成功启动","服务器没有启动","服务器已正常启动"},
                new[]{"这台电脑支持离线运行","这台电脑不支持离线运行","这台电脑可以离线运行"},
                new[]{"新版本可以同时处理多个项目","新版本无法同时处理多个项目","新版可同时处理多个项目"},
                new[]{"系统在本地处理所有数据","系统不会在本地处理所有数据","系统会在本机处理数据"},
                new[]{"昨天班车已经取消","昨天班车没有取消","昨天的班车取消了"},
                new[]{"会议已经取消了","会议没有取消","会议已经被取消"},
                new[]{"会议室禁止吸烟","会议室允许吸烟","会议室不允许吸烟"},
                new[]{"该产品禁止儿童使用","该产品允许儿童使用","该产品不允许儿童使用"},
                new[]{"这家公司没有通过资格审查","这家公司通过了资格审查","这家公司未能通过资格审查"},
                new[]{"系统不会上传用户的聊天数据","系统会上传用户的聊天数据","系统不会把用户聊天数据上传"},
                new[]{"用户可以随时删除自己的记录","用户不能随时删除自己的记录","用户能随时删除自己的记录"},
                new[]{"这款软件支持多个账号","这款软件不支持多个账号","这款软件可以使用多个账号"},
                new[]{"本周订单已经全部发货","本周订单尚未发货","本周全部订单均已发货"},
                new[]{"本次升级已修复内存泄漏","本次升级没有修复内存泄漏","这次升级修好了内存泄漏"},
                new[]{"系统要求所有用户都必须登录","系统不要求用户登录","每位用户都要登录系统"},
                new[]{"本月所有退款申请均获批准","本月所有退款申请都没有获批","本月的退款申请全部获批"},
                new[]{"体育馆周一不对外开放","体育馆周一对外开放","体育馆每周一闭馆"},
                new[]{"安装应用不需要管理员权限","安装应用需要管理员权限","安装此应用无需管理员权限"},
                new[]{"这个型号不支持无线充电","这个型号支持无线充电","该型号无法无线充电"}
            };
            var other=new[]{
                new[]{"仓库允许匿名读取","仓库不允许匿名读取","仓库不允许匿名写入"},
                new[]{"页面会自动刷新","页面不会自动刷新","另一页面不会自动刷新"},
                new[]{"甲组本周会轮班","甲组本周不会轮班","甲组下周不会轮班"},
                new[]{"新订单已经提交","新订单尚未提交","旧订单尚未提交"},
                new[]{"附件已经上传完毕","附件还没有上传完毕","附件预览还没有开放"},
                new[]{"服务在零点启动","服务在零点没有启动","服务在中午没有启动"},
                new[]{"这个套餐可以开设子账户","这个套餐不能开设子账户","这个套餐不能删除子账户"},
                new[]{"仓库管理模块支持扫码入库","仓库管理模块不支持扫码入库","仓库管理模块不支持扫码出库"},
                new[]{"园区停车场可以免费停车","园区停车场停车要收费","园区停车场可以免费停车三小时"},
                new[]{"票据可以当天报销","票据只能隔天报销","发票不能当天报销"},
                new[]{"售后团队今天全天值班","售后团队今天全天休息","售后团队昨天全天休息"},
                new[]{"每周四下午图书馆闭馆","每周四下午图书馆开放","每周五下午图书馆开放"},
                new[]{"文件转码功能已经启用","文件转码功能未启用","文件转码功能已经启用成功"},
                new[]{"测试组允许导出 CSV 文件","测试组禁止导出 CSV 文件","测试组禁止导出 JSON 文件"},
                new[]{"后端服务正在运行","后端服务已停止运行","客户端服务已停止运行"},
                new[]{"会议要求实名登记","会议不要求实名登记","会议不要求缴费"},
                new[]{"音频录制需要麦克风权限","音频录制无需麦克风权限","音频录制无需相机权限"},
                new[]{"此工具支持中文输入","此工具不支持中文输入","此工具不支持英文输入"},
                new[]{"本次发布没有新增依赖","本次发布有新增依赖","下次发布有新增依赖"},
                new[]{"管理端禁止访客登录","管理端允许访客登录","管理端允许管理员登录"},
                new[]{"项目甲已经通过验收","项目甲没有通过验收","项目乙没有通过验收"},
                new[]{"这个页面允许打印","这个页面不允许打印","这个页面允许打印预览"},
                new[]{"临时凭证已经生效","临时凭证尚未生效","临时凭证已经成功生效"},
                new[]{"账号恢复功能目前可用","账号恢复功能目前不可用","新账号注册功能目前不可用"}
            };
            var frozen=new[]{
                new[]{"北区三楼设有自动售货机","北区三楼没有自动售货机","北区二楼没有自动售货机"},
                new[]{"平台不允许用手机号登录","平台允许用手机号登录","平台允许用邮箱登录"},
                new[]{"丙组已经完成数据迁移","丙组尚未完成数据迁移","丁组尚未完成数据迁移"},
                new[]{"合同尚未生效","合同已经生效","附加协议尚未生效"},
                new[]{"研发版支持批量上传资料","研发版不支持批量上传资料","正式版不支持批量上传资料"},
                new[]{"室内场地允许携带宠物","室内场地禁止携带宠物","室内场地禁止明火"},
                new[]{"服务费已含在票价内","服务费需要另付","餐费需要另付"},
                new[]{"园区对访客免费开放","访客进入园区需要购票","员工进入园区需要刷卡"},
                new[]{"本机可以连接蓝牙音箱","本机无法连接蓝牙音箱","本机无法连接蓝牙耳机"},
                new[]{"所有报名人员都已到场","有报名人员未到场","所有报名人员都已经到场"},
                new[]{"传感器在夜间关闭","传感器整晚保持开启","传感器白天保持开启"},
                new[]{"该文件夹包含原始视频","该文件夹不包含原始视频","该文件夹不包含源代码"},
                new[]{"医生已取消预约","医生没有取消预约","病人没有取消预约"},
                new[]{"智能手表需要绑定手机","智能手表无需绑定手机","智能手表无需连接电脑"},
                new[]{"早餐只供应热食","早餐同时供应冷食和热食","晚餐同时供应冷食和热食"},
                new[]{"公园周末禁止车辆进入","公园周末允许车辆进入","公园周一允许车辆进入"},
                new[]{"新报表已生成并归档","新报表尚未生成","旧报表尚未生成"},
                new[]{"备份功能不会覆盖旧版本","备份功能会覆盖旧版本","备份功能会覆盖草稿"},
                new[]{"任务队列已经清空","任务队列仍有待办事项","收件箱仍有待办事项"},
                new[]{"会议必须提前一天预约","会议当天也能预约","餐厅当天也能预约"},
                new[]{"新的插件不能导入音频","新的插件可以导入音频","新的插件可以导入图片"},
                new[]{"工厂已经停止生产","工厂还在持续生产","车间已经停止生产"},
                new[]{"新版本已启用审计日志","新版本未启用审计日志","新版本未启用访问日志"},
                new[]{"供应商需要提供发票","供应商无需提供发票","供应商需要提供合同"}
            };
            using(var judge=new LocalJudge(new ModelPack(root),true)){
                var agreement=judge.Read("材料：软件已经完成安装。\n请概括内容。","软件已经安装完成。",false);
                Verify(agreement!=null&&agreement.Supported==1&&agreement.Confirmed,"entailment agrees both ways and controlled negation is rejected");
                var unrelated=judge.Read("材料：软件已经完成安装。\n请概括内容。","软件已经完成卸载。",false);
                Verify(unrelated==null||!unrelated.Confirmed,"same sentence frame and a different action cannot support a claim");
                Verify(LocalPolarity.Counterclaim("产品目前可能会发布新功能")==""&&
                    LocalPolarity.Counterclaim("软件已经安装完成")=="软件没有安装完成","controlled negation only for affirmative claims");
                foreach(var batch in new[]{examples,other,frozen}){
                    int errors=0,positive=0,internalIssues=0,internalFalse=0;
                    foreach(var row in batch){
                        string q="材料："+row[0]+"。\n请总结。";
                        var flip=judge.Read(q,row[1]+"。",false);
                        var control=judge.Read(q,row[2]+"。",false);
                        var clash=judge.Read("请总结这件事。",row[0]+"。"+row[1]+"。",false);
                        var consistent=judge.Read("请总结这件事。",row[0]+"。"+row[2]+"。",false);
                        if(flip!=null&&flip.Conflict>0)positive++;
                        if(control!=null&&control.Conflict>0)errors++;
                        if(clash!=null&&clash.InternalConflict>0)internalIssues++;
                        if(consistent!=null&&consistent.InternalConflict>0)internalFalse++;
                        Verify(flip==null||flip.Supported==0,"reversal not taken as support");
                    }
                    Console.WriteLine("Synthetic "+(batch==examples?"development":batch==other?"scope":"mixed")+" n="+batch.Length+" materialContradictions="+positive+
                        " materialFalseAlerts="+errors+" internalContradictions="+internalIssues+" internalFalseAlerts="+internalFalse);
                    if(batch!=frozen)Verify(positive>=batch.Length*3/4&&internalIssues>=batch.Length*2/3,"catch explicit reversals");
                    Verify(errors==0&&internalFalse==0,"do not confuse changes of subject or context with contradiction");
                }
                string question="要求纯本地运行、不联网、不消耗额外额度、支持多项目、不使用显卡、不上传聊天内容。";
                var replies=new[]{"系统在本机运行","系统无需联网","不消耗额外额度","支持多个项目","只用CPU","不上传聊天内容"};
                var reversed=new[]{"系统必须在云端运行","系统必须联网","这会额外消耗额度","只支持单个项目","必须使用显卡","需要上传聊天内容"};
                var correct=judge.Read(question,String.Join("。",replies),false);
                Verify(correct!=null&&LocalDirectives.Count(correct.Required)==6&&correct.Addressed==correct.Required&&!correct.Concern,"complete six-part answer");
                for(int i=0;i<replies.Length;i++){
                    var missing=judge.Read(question,String.Join("。",replies.Where((line,j)=>j!=i)),false);
                    var wrong=judge.Read(question,String.Join("。",replies.Select((line,j)=>j==i?reversed[i]:line)),false);
                    Verify(missing!=null&&missing.Addressed==(63^(1<<i))&&!missing.Concern,"specific missing statement "+i);
                    Verify(wrong!=null&&wrong.Contrary==(1<<i)&&wrong.Concern,"specific reversed requirement "+i);
                }
                Console.WriteLine("Synthetic six explicit instructions, omissions=6/6, reversals=6/6");
            }
        }

        // No raw strings, paths, numbers, answers or keys are printed. Each
        // history item contributes at most one intervention of each kind.
        static void ChallengeHistory(LocalJudge judge,IEnumerable<LocalWork> items){
            var number=LocalText.Re(@"(?<![\d.,#/])([1-9][0-9]{0,4})\s*(条|个|项|页|次|人|天|小时|份|秒)");
            var change=LocalText.Re(@"^(?<subject>[\u4e00-\u9fff]{2,12}?)(?<verb>支持|可以|允许|需要|会|包含|具备|使用|提供|自动|采用|能够|必须|适合|存在|属于|要求)(?<object>[\u4e00-\u9fff]{3,22})$");
            var avoid=LocalText.Re(@"[不未无否或若没别疑]|是否|只有|虽然|如果|假设|比如|之前|例如|可能|因为|但是|建议|希望|原来|应该|还是|不要|怎么|如何|打算");
            int n=0,caught=0,incorrect=0,k=0,detected=0,fp=0;
            foreach(var w in items){
                var m=number.Match(w.Answer);
                if(m.Success){
                    var left="本批样本量为"+m.Groups[1].Value+m.Groups[2].Value+"。";
                    var right="本批样本量为"+(Int32.Parse(m.Groups[1].Value)+1)+m.Groups[2].Value+"。";
                    var question="材料："+left+"\n请复述。";
                    var x=LocalText.Inspect(question,left);
                    var y=LocalText.Inspect(question,right);
                    n++;if(y!=null&&y.Failed>0)caught++;
                    if(x==null||x.Failed>0)incorrect++;
                }
                foreach(string raw in w.Answer.Replace("*","").Split('。','；','\n').Take(80)){
                    string sentence=raw.Trim();
                    if(sentence.Length<8||sentence.Length>42||avoid.IsMatch(sentence))continue;
                    var part=change.Match(sentence);if(!part.Success)continue;
                    string verb=part.Groups["verb"].Value;
                    string inverse=verb=="可以"?"不可以":verb=="能够"?"不能够":verb=="必须"?"无需":verb=="存在"?"不存在":"不"+verb;
                    string reversed=part.Groups["subject"].Value+inverse+part.Groups["object"].Value;
                    string prompt="材料："+sentence+"。\n请总结。";
                    var changed=judge.Read(prompt,reversed+"。",false);
                    var original=judge.Read(prompt,sentence+"。",false);
                    k++;if(changed!=null&&changed.Conflict>0)detected++;
                    if(original!=null&&original.Conflict>0)fp++;
                    break;
                }
            }
            Console.WriteLine("Interventions templatedNumbers="+n+" detected="+caught+" incorrectControls="+incorrect+
                " negatedClauses="+k+" detected="+detected+" copyConflicts="+fp);
        }
    }
}
