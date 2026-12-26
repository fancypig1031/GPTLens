using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Controls;

namespace Lens {
    partial class Tests {
        static Report Passive(int n,bool pass,string actual="gpt-6.3-astra",string selection="gpt-6.3-astra"){
            return Analysis.Evaluate(new Observation{Source="Codex",Project="无接触核验",Thread="passive",
                Id="passive/"+n,At=DateTime.Now.AddMinutes(n-45),Prompt=(45+n)+"+24",Answer=pass?(69+n).ToString():"00",
                Selection=selection,Stats=new Metrics{Finished=true,Mode="high"}}).WithEvent(actual);
        }
        static void AbilityTests(){
            var checks=new Metrics();
            Action<string,int> run=(cmd,status)=>checks.CheckCommand(new Dictionary<string,object>{{"command",cmd},{"exit_code",status}});
            run("Write-Output 'npm test'",0);
            run("@'\nassert x > 0\n'@ | Set-Content test.py",0);
            run("Get-Content README.md",0);
            run("npm run build; Write-Output done",0);
            Verify(checks.CheckExit==-1,"ordinary commands, text and masked exit ignored");
            run("@'\nassert document.pages == 3\n'@ | python -",0);
            Verify(checks.CheckExit==0&&checks.CheckType=="脚本检查","inline process with assertions");
            checks=new Metrics();
            run("$ErrorActionPreference='Stop'\nif($doc.Count -ne 3){throw 'not 3'}",0);
            Verify(checks.CheckType=="条件检查"&&checks.CheckTool=="","guarded condition is weak and excluded from comparisons");
            run("node --check extension/watch.js",0);
            Verify(checks.CheckType=="静态检查","syntax check detected");
            run("npm run build",0);run("npm test",1);run("node --check src/app.js",0);
            Verify(checks.CheckExit==1&&checks.CheckType=="测试","unrelated syntax check does not erase a test failure");
            run("npm test",0);
            Verify(checks.CheckExit==0,"rerun replaces one check not an extra sample");
            checks=new Metrics();
            run("node tests/checks.cjs\nif($LASTEXITCODE){throw 'failed'}\nGet-Item output",0);
            Verify(checks.CheckExit==0&&checks.CheckType=="测试","explicit exit guard preserved in larger script");
            checks=new Metrics();
            run("node tests/checks.cjs\nif($LASTEXITCODE){throw 'failed'}\nGet-Item output",1);
            Verify(checks.CheckExit==-1,"wrapper failure does not falsely fail a test");
            Verify(Math.Abs(AbilityTrend.LowerTail(new[]{0,0,0,5,5,5})-.05)<.00001,"exact directional small sample limit");
            Verify(AbilityTrend.LowerTail(new[]{0,5,5,5,5,5})>.05&&AbilityTrend.LowerTail(new[]{5,5,5,5,5,5})==1,"single misses and ties not significant");
            var view=new LensApp(true);var hidden=new Baseline();var alternate=new Baseline();
            var variants=new List<Report>();
            for(int i=0;i<6;i++){
                var r=Passive(i,i<3);view.Accept(r);variants.Add(r);
                var different=Passive(i,i<3,"gpt-6.3-luna");
                var none=Passive(i,i<3,"");
                alternate.Review(different);hidden.Review(none);
                Verify(r.Result.Reliability==different.Result.Reliability&&r.Result.Reliability==none.Result.Reliability&&
                    r.Result.Risk==different.Result.Risk&&r.Result.Risk==none.Result.Risk,"label cannot raise or lower ability evidence");
                if(i<5)Verify(!r.Result.Decline&&r.Result.Verdict!="疑似降智","insufficient repetitions cannot trigger decline");
                if(i==5)Verify(r.Result.Decline&&r.Result.Verdict=="疑似降智"&&none.Result.Decline&&different.Result.Decline&&
                    r.Result.Trend.Contains("0/3")&&r.Result.Trend.Contains("3/3"),"same label, three repeated new failures detected with or without metadata");
            }
            var last=variants.Last();
            Verify(last.Result.Reliability>variants.First().Result.Reliability&&last.IdentityScore>0&&last.Result.SupportText.IndexOf("型号")<0,"more matched evidence increases support independently");
            view.Open("details");ToggleEvidence(view);Render(view,"passive-decline");
            Verify(DetailsText(view).Contains("同类核验")&&DetailsText(view).Contains("gpt-6.3-astra"),"observed decline and model evidence shown separately");
            var next=Passive(6,true);view.Accept(next);
            Verify(!next.Result.Decline&&next.Result.Verdict=="本条校验通过"&&view.archive.Flags.Any(r=>r.RecordKey==last.RecordKey),"recovery does not erase old warnings");
            var streams=new Baseline();
            for(int i=0;i<9;i++){
                var r=Passive(i,i<3);
                if(i>=3&&i<6)r.Stats.Mode="low";
                if(i>=6)r.Stats.Rule="json";
                streams.Review(r);Verify(!r.Result.Decline,"incomparable rules or reasoning conditions cannot mix");
            }
            var stable=new Baseline();
            for(int i=0;i<10;i++){
                var r=Passive(i,false);stable.Review(r);
                Verify(!r.Result.Decline&&LensApp.Warning(r),"long-running poor results remain abnormal without claiming new decline");
            }
            var tool=new Baseline();
            for(int i=0;i<6;i++){
                var r=SampleTurn(i);r.Stats.Workspace=Data.Hash("one");r.Stats.CheckCommand(new Dictionary<string,object>{{"command","npm test"},{"exit_code",i<3?0:1}});
                tool.Review(r);
                if(i==5)Verify(r.Result.Decline&&r.Result.Verdict=="检查通过率下降","tool breakage does not establish model regression");
            }
            var outside=SampleTurn(7);outside.Stats.Workspace=Data.Hash("two");
            outside.Stats.CheckCommand(new Dictionary<string,object>{{"command","npm test"},{"exit_code",1}});
            tool.Review(outside);
            Verify(outside.Result.Trend==""&&!outside.Result.Decline,"other workspace never supplies command trend");
            var fake=new Baseline();
            var idOnly=Analysis.Evaluate(new Observation{Source="网页",Id="e",Thread="t",Answer="一段无法直接核对的说明",Selection="gpt-6.3-astra"}).WithEvent("gpt-6.3-astra");
            fake.Review(idOnly);
            Verify(idOnly.Result.Verdict=="暂无法判断"&&idOnly.Result.Reliability==0&&idOnly.Result.Risk<0&&idOnly.IdentityScore>0,"model-only evidence contributes zero ability confidence");
            Console.WriteLine("PASS constant Astra label, changed label, absent label, stable poor performance, recovery, command and task separation");
        }
    }
}
