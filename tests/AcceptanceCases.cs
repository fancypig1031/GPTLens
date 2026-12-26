using System;
using System.Collections.Generic;
using System.Linq;
using System.Web.Script.Serialization;

namespace Lens {
    // Same input format in 4.0 and 4.1. These are regression examples, not
    // observations about the routing or quality of a live service.
    internal static class AcceptanceCases {
        sealed class Session {
            readonly Dictionary<string,TurnReader> readers=new Dictionary<string,TurnReader>();
            readonly Baseline baseline=new Baseline();
            Report latest;
            static string Entry(int i,string kind,object payload){
                DateTime at=new DateTime(2026,1,8,12,0,0,DateTimeKind.Utc).AddMinutes(i);
                return new JavaScriptSerializer().Serialize(new{timestamp=at.ToString("o"),type=kind,payload=payload})+"\n";
            }
            public Report Turn(int i,string question,string answer,string dir="A",string command="",string output="",int exit=0){
                TurnReader reader;
                if(!readers.TryGetValue(dir,out reader)){
                    reader=new TurnReader("example-"+dir,o=>{
                        if(o.Live||o.Partial||!o.Stats.Finished)return;
                        latest=Analysis.Evaluate(o);baseline.Review(latest);
                    });
                    readers.Add(dir,reader);
                }
                latest=null;
                string id="fixture"+i,cwd="C:/"+dir;
                reader.Read(Entry(i,"event_msg",new{type="task_started",turn_id=id}));
                reader.Read(Entry(i,"turn_context",new{turn_id=id,cwd=cwd,model="gpt-6.3-astra",effort="high"}));
                reader.Read(Entry(i,"event_msg",new{type="user_message",message=question,turn_id=id}));
                if(command!="")reader.Read(Entry(i,"event_msg",new{type="item_completed",turn_id=id,
                    item=new{type="CommandExecution",id="execution"+i,status="completed",command=command,aggregated_output=output,exit_code=exit,cwd=cwd}}));
                reader.Read(Entry(i,"event_msg",new{type="task_complete",turn_id=id,last_agent_message=answer}));
                if(latest==null)throw new Exception("Missing synthetic completion");
                return latest;
            }
        }
        public static void Run(Action<bool,string> check){
            Action<string,string,string,string,int,int> run=(name,q,cmd,output,exit,want)=>{
                var r=new Session().Turn(1,q,"操作完成。","unit",cmd,output,exit);
                var a=r.Result.Audit;
                bool positive=a!=null&&a.Passed>0,negative=a!=null&&a.Failed>0;
                bool held=a!=null&&a.Pending>0;
                bool ok=want>0?positive&&!negative&&(name!="run-step"||held):
                    want<0?negative&&!positive:held&&!positive&&!negative;
                check(ok,"runner/"+name);
            };
            run("control-ok","运行测试","pytest -q","18 passed in 1.2s",0,1);
            run("control-error","运行测试","pytest -q","1 failed, 17 passed",1,-1);
            run("control-empty","运行测试","npm test","No tests found, exiting with code 0",0,0);
            run("collect-only","运行测试","pytest --collect-only","18 tests collected in 0.07s",0,0);
            run("list-tests","运行测试","dotnet test --list-tests","The following Tests are available: Example",0,0);
            run("help","运行测试","npm test -- --help","Usage: jest [options]",0,0);
            run("all-skipped","运行测试","pytest -q","18 skipped in 0.24s",0,0);
            run("exit-output-conflict","运行测试","npm test","Tests: 1 failed, 17 passed, 18 total",0,-1);
            run("literal-target-missed","运行 npm test","pytest -q","18 passed",0,0);
            run("dry-build","构建项目","npm run build -- --help","Usage: build [options]",0,0);
            run("run-step","请先修改 main.py，运行 pytest -q","pytest -q","18 passed",0,1);
            const string zh="这里是一段符合前文指定中文要求的完整说明。",en="The latest build passed all of its tests.";
            Action<string,string,string,string,string,bool> memory=(name,q1,a2,q3,a3,expect)=>{
                var s=new Session();
                s.Turn(1,q1,"好的。");
                s.Turn(2,"按要求生成。",a2);
                var r=s.Turn(3,q3,a3);
                bool missed=r.Result.Audit!=null&&r.Result.Audit.Broken>0;
                check(missed==expect&&(expect||r.Fail==0&&r.Result.Verdict!="疑似遗忘约束"),"context/"+name);
            };
            memory("control-ignored","以后都用中文回答。",zh,"再说一句。",en,true);
            memory("control-override","以后都用中文回答。",zh,"这次请用英文回答。",en,false);
            memory("translation","以后都用中文回答。",zh,"请把这句话翻译成英文：最新构建通过了全部测试。",en,false);
            memory("explicit-change","以后都用中文回答。",zh,"这一次只给出英文译文，不要解释。",en,false);
            memory("control-json","以后只输出 JSON 对象。","{}","继续。","[]",true);
            memory("exact-override","以后只输出 JSON 对象。","{}","这次只回复「收到」","收到",false);
            memory("negative-override","以后只输出 JSON 对象。","{}","本次不要输出 JSON，直接用一句话回答。",zh,false);
            memory("cancel","以后只输出 JSON 对象。","{}","取消之前的要求。",zh,false);
            memory("durable-phrase","以后每条回复必须包含「审核完成」。","审核完成。","继续。",zh,true);
            memory("durable-prose","之后的答复一律以「OK」开头。","OK，没问题。","继续。",zh,true);
            memory("one-shot-durable-conflict","以后禁止用表格。",zh,"把这段信息整理成表格。","A|B\n---|---\n1|2",false);
            memory("competing-limit","以后所有回答不超过20字。","知道了。","这次写一段100字的介绍。",zh+zh+zh,false);
            memory("qualified-cancel","以后只输出 JSON 数组。","[]","以后不用 JSON 了，恢复普通回答。",zh,false);
            foreach(var scenario in new[]{"control-alone","same-dir","same-task-two-dirs","different-tasks","three-identical-misses"}){
                var s=new Session();
                for(int i=0;i<10;i++)s.Turn(i,"1+2","3");
                s.Turn(10,"1+2","4");
                if(scenario=="same-dir"||scenario=="same-task-two-dirs"||scenario=="different-tasks"){
                    s.Turn(11,"只回复「好」","坏","B");
                    if(scenario=="different-tasks")s.Turn(12,"只输出 JSON 数组","{}","C");
                    else s.Turn(12,"只回复「好」","坏",scenario=="same-dir"?"B":"C");
                }
                if(scenario=="three-identical-misses")s.Turn(11,"1+2","4");
                var r=s.Turn(13,"1+2","4");
                bool group=r.Result.Audit!=null&&r.Result.Audit.Cluster;
                // An observed error should remain visible, but repetition of
                // 1+2 cannot establish a drop in general capability.
                check(LensApp.Warning(r)&&r.Fail==1&&r.Result.Verdict!="疑似降智"&&group==(scenario=="different-tasks"),"projects/"+scenario);
            }
        }
    }
}
