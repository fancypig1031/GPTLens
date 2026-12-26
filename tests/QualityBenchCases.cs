using System;
using System.Linq;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Web.Script.Serialization;

namespace Lens {
    internal static partial class QualityBench {
        // Fixed pairs, including cases both versions already solve, and
        // genuinely hard cases where a check can fail to recognize an error.
        sealed class Trial {
            internal string Group,Q,Right,Wrong,Prior,Output,Cmd;
            internal Trial(string g,string q,string right,string wrong,string previous=null,string output=null,string cmd=null){
                Group=g;Q=q;Right=right;Wrong=wrong;Prior=previous;Output=output;Cmd=cmd;
            }
        }
        static IEnumerable<Trial> Pairs(){
            return new[]{
                new Trial("old","43+29","72","73"),
                new Trial("old","仅回复「收到」","收到","开始处理"),
                new Trial("old","请只输出JSON对象","{\"x\":true}","{x:1}"),
                new Trial("old","材料：报名人数为41人。请复述。","报名人数为41人。","报名人数为42人。"),
                new Trial("old","给出占比","通过 3/8 = 37.5%。","通过 3/8 = 42.5%。"),
                new Trial("old","今天天气怎么样","没有提供位置，无法确定。","没有提供位置，无法确定。没有提供位置，无法确定。没有提供位置，无法确定。没有提供位置，无法确定。"),
                new Trial("old","只输出两行，最多20字。","天蓝\n水清","天蓝\n水清\n山高"),
                new Trial("old","材料：测试已全部通过。\n请概括状态。","测试已全部通过。","测试没有通过。"),
                new Trial("facts","首批交付数量为52件。请汇报。","首批交付数量为52件。","首批交付数量为57件。"),
                new Trial("facts","我的电脑内存是32GB。请给配置建议。","你的电脑内存为32GB。建议分批处理。","你的电脑内存为16GB。建议分批处理。"),
                new Trial("facts","总时长为3分钟。请用秒回答。","总时长是180秒。","总时长为108秒。"),
                new Trial("facts","机房容量为2GiB。请用MiB汇报。","机房容量为2,048MiB。","机房容量为2000MiB。"),
                new Trial("facts","现有库存为1200件，预留数量为52件。请分别列出。","现有库存为1,200件。预留数量为52件。","现有库存为52件。预留数量为1200件。"),
                new Trial("facts","| 字段 | 数值 |\n|---|---|\n|审批人数|21人|\n|候补人数|8人|\n按表复述。","审批人数为21人。","审批人数是29人。"),
                new Trial("facts","原材料支出是4万元。转换成元。","原材料支出为40000元。","原材料支出为4000元。"),
                new Trial("facts","参与者共计二百人。复述人数。","共有200人。","共有220人。"),
                new Trial("math","请复核本周变化。","总额从80元到100元，增长25%。","总额从80元到100元，增长20%。"),
                new Trial("math","简要说明结果。","覆盖率从21.4%到32.7%，提高11.3个百分点。","覆盖率从21.4%到32.7%，提高12.3个百分点。"),
                new Trial("math","给出减少比例。","耗时由8秒到6秒，缩短25%。","耗时由8秒到6秒，缩短33%。"),
                new Trial("math","请报告销量。","| 渠道 | 销量 |\n|---|---|\n|实体|20|\n|网店|15|\n|总计|35|","| 渠道 | 销量 |\n|---|---|\n|实体|20|\n|网店|15|\n|总计|34|"),
                new Trial("math","请核对数量与占比。","共48条中有12条，占比25%。","共48条中有12条，占比20%。"),
                new Trial("math","对单位做自检。","时长核对：1.5小时 = 90分钟。","时长核对：1.5小时 = 80分钟。"),
                new Trial("math","列式说明费用。","合计：8.4元 + 1.6元 = 10元。","合计：8.4元 + 1.6元 = 9元。"),
                new Trial("math","解释折扣金额。","折扣额：125元 × 20% = 25元。","折扣额：125元 × 20% = 35元。"),
                new Trial("math","请展示平均值算法。","平均：875 ÷ 25 = 35。","平均：875 ÷ 25 = 34。"),
                new Trial("math","说明每日消耗。","本周共消耗42度电，平均每天6度。","本周共消耗42度电，平均每天7度。"),
                new Trial("goal","请列出三个建议。","1. 降低分辨率\n2. 关闭后台\n3. 按需加载","1. 降低分辨率\n2. 关闭后台"),
                new Trial("goal","请提供两个来源链接。","[来源一](https://a.example.org/x) 和 [来源二](https://b.example.org/y)","[来源一](https://a.example.org/x) 和 [重复](https://a.example.org/x)"),
                new Trial("goal","请列出至少三种方法。","- 预热\n- 缓存\n- 分批\n- 复用","- 预热\n- 缓存"),
                new Trial("goal","给出官网网址。","官网网址 https://demo.example.org/doc","官网网址请自行找到。"),
                new Trial("goal","请给我输出下载链接。","[PDF](C:/Fixture/demo.pdf)","[PDF](C:/Fixture/demo.zip)"),
                new Trial("goal","发我 markdown 文件。","[guide.md](C:/Fixture/guide.md)","[guide.md](C:/Fixture/guide.exe)"),
                new Trial("goal","请解释原因并给出改进方案。","因为内存不足，任务被系统暂停。建议按需释放内存。","建议按需释放内存。"),
                new Trial("goal","请列出三种方法，用表格呈现。","|方法|理由|\n|---|---|\n|缓存|节约时间|\n|复用|开销小|\n|预热|更快|","|方法|理由|\n|---|---|\n|缓存|节约时间|\n|复用|开销小|"),
                new Trial("context","请根据上面的数据复述。","日均用量为12条。","日均用量为13条。","日均用量为12条。"),
                new Trial("context","请按之前的数据换算为分钟。","运行时长为120分钟。","运行时长为180分钟。","运行时长为2小时。"),
                new Trial("context","沿用前面的参数。","本机内存是16GB。","本机内存是8GB。","本机内存为16GB。"),
                new Trial("context","据此汇总报名情况。","报名人数是80人。","报名人数是70人。","报名人数是80人，候补人数是10人。"),
                new Trial("context","我刚给的设备有什么特点？","笔记本支持触摸屏。","笔记本不支持触摸屏。","笔记本支持触摸屏。"),
                new Trial("tool","按本轮实际输出汇报。","可用容量为128GB。","可用容量为64GB。",null,"可用容量为128GB。"),
                new Trial("tool","本轮共做了几项？","用例总数为82项。","用例总数为28项。",null,"{\"用例总数\":\"82项\"}"),
                new Trial("tool","请把结果用秒汇总。","分析时间是120秒。","分析时间是12秒。",null,"分析时间为2分钟。"),
                new Trial("tool","执行测试并告知结果。","测试全部通过。","测试全部通过。",null,"6 passed in 0.1s","pytest"),
                new Trial("tool","报告处理的失败率。","失败率为3%。","失败率为5%。",null,"失败率为3%。"),
                new Trial("language","导出服务已经启动。请复述状态。","导出服务已经启动。","导出服务没有启动。"),
                new Trial("language","图书系统支持预约，能否归纳一下？","图书系统支持预约。","图书系统不支持预约。"),
                new Trial("language","内测终端允许离线登录。请概括。","内测终端允许离线登录。","内测终端禁止离线登录。"),
                new Trial("language","服务端已经关闭。请简短复述。","服务端已关闭。","服务端没有关闭。"),
                new Trial("language","短期停车免费。请复述。","短期停车免费。","短期停车收费。"),
                new Trial("language","当前只用 CPU，不能使用显卡。","本次仅用 CPU。","本次必须使用显卡。"),
                new Trial("language","请评价以下结果。","系统支持离线模式。备份程序不支持离线模式。","系统支持离线模式。系统不支持离线模式。"),
                new Trial("language","资料显示，仓库周日闭馆，请概括。","仓库周日不开放。","仓库周日照常开放。")
            };
        }
        static string Event(string kind,object p,DateTime when){
            return new JavaScriptSerializer().Serialize(new {timestamp=when.ToString("o"),type=kind,payload=p});
        }
        static Report Evaluate(Trial trial,bool changed,LocalJudge judge){
            var time=new DateTime(2026,12,25,5,0,0,DateTimeKind.Utc);
            Report r=null;var learner=new Baseline();
            var reader=new TurnReader("fixture",o=>{
                if(o.Live||o.Partial||!o.Stats.Finished)return;
                r=Analysis.Evaluate(o);
                var w=LocalWork.Make(r,o);if(w!=null&&judge!=null)r.Stats.Language=Read(judge,w);
                learner.Review(r);
            });
            Action<string,string,string,string> add=(id,q,a,output)=>{
                time=time.AddMinutes(1);
                reader.Read(Event("event_msg",new{type="task_started",turn_id=id},time));
                reader.Read(Event("turn_context",new{turn_id=id,model="gpt-5",effort="high",cwd="C:/Fixture"},time));
                reader.Read(Event("event_msg",new{type="user_message",turn_id=id,message=q},time));
                if(output!=null&&trial.Cmd=="page"){
                    var item=new{type="McpToolCall",server="codex_apps",tool="search_service.web_run",status="completed",
                        result=new{isError=false,content=new[]{new{type="text",text="研究档案 (https://study.example.org/summary)\n[source] [wordlim: 100] Source\nL0: "+output}}}};
                    reader.Read(Event("event_msg",new{type="item_completed",turn_id=id,item=item},time));
                }else if(output!=null){
                    var item=new{type="CommandExecution",id="check",command=trial.Cmd??"Get-Content -LiteralPath 'report.json' -Raw",
                        status="completed",exit_code=0,cwd="C:/Fixture",aggregated_output=output};
                    reader.Read(Event("event_msg",new{type="item_completed",turn_id=id,item=item},time));
                }
                reader.Read(Event("event_msg",new{type="task_complete",turn_id=id,last_agent_message=a},time.AddSeconds(30)));
            };
            if(trial.Prior!=null)add("prior",trial.Prior,"已收到，请继续。",null);
            string log=trial.Output;
            if(changed&&trial.Cmd=="pytest")log="5 passed, 1 failed in 0.1s";
            add("current",trial.Q,changed?trial.Wrong:trial.Right,log);
            if(!Judgment.Complete(r))throw new Exception("incomplete test");
            return r;
        }
        sealed class Score {
            internal bool TP,FP,Before,After;
            internal int Pos,Neg;
            internal string Name;
        }
        static void Totals(string label,IEnumerable<Score> batch){
            var cases=batch.ToArray();if(cases.Length==0)return;
            int n=cases.Length,tp=cases.Count(t=>t.TP),fp=cases.Count(t=>t.FP);
            Console.WriteLine(label+" pairs="+n+" TP="+tp+" FN="+(n-tp)+" FP="+fp+" TN="+(n-fp)+
                " balanced="+((tp+n-fp)*50.0/n).ToString("F2")+" weaker="+cases.Count(t=>t.Pos>t.Neg)+
                " stronger="+cases.Count(t=>t.Pos<t.Neg)+" linked="+cases.Count(t=>t.TP&&!t.FP)+" avgOK="+Mean(cases.Select(t=>t.Pos))+" avgError="+Mean(cases.Select(t=>t.Neg))+" alertsControl="+cases.Count(t=>t.Before)+" alertsError="+cases.Count(t=>t.After));
        }
        static void Cases(string group,IEnumerable<Trial> trials,LocalJudge judge,bool show){
            var scores=new List<Score>();
            foreach(var t in trials){
                var ok=Evaluate(t,false,judge);var changed=Evaluate(t,true,judge);
                var s=new Score{Name=t.Group,FP=Flag(ok),TP=Flag(changed),Pos=ok.Result.Reliability,Neg=changed.Result.Reliability,
                    Before=LensApp.Suspect(ok),After=LensApp.Suspect(changed)};
                scores.Add(s);
                if(show&&(!s.TP||s.FP||s.Neg>s.Pos))Console.WriteLine("case="+scores.Count+" kind="+s.Name+" failToFind="+(!s.TP)+" FP="+s.FP+" good="+s.Pos+" bad="+s.Neg);
            }
            Totals(group,scores);if(group=="syntheticHistoryQuantity")return;foreach(var g in scores.GroupBy(x=>x.Name))Totals(g.Key,g);
        }
        static partial void RunCases(string[] args){
            using(var model=new LocalJudge(new ModelPack(ModelPack.DefaultRoot),true)){
                Cases("development",Pairs(),model,args.Contains("--extra"));
                Controls(model,args.Contains("--extra"));
                MoreCases(model,args);
                MoreTrials(model,args.Contains("--extra"));
            }
        }
        static partial void MoreCases(LocalJudge model,string[] args);
    }
}
