using System;
using System.Collections.Generic;
using System.Linq;

namespace Lens {
    // Controls separate from the set that reproduced the original bug reports.
    // Compare on observable outcomes only, never on an unknown server model.
    internal static class ValidationCases {
        public static void Run(Action<bool,string> check){
            Action<string,string,string,int,int> outcome=(name,cmd,body,status,want)=>{
                var m=new Metrics{RootHint="C:/test",Finished=true};
                m.CheckCommand(new Dictionary<string,object>{{"command",cmd},{"exit_code",status},{"aggregated_output",body},{"cwd","C:/test"}});
                var s=m.Copy();
                check((s.CheckExit<0?0:s.CheckExit>0?-1:1)==want,"outcome/"+name);
            };
            outcome("unittest-good","python -m unittest","Ran 7 tests in 0.05s\n\nOK (skipped=2)",0,1);
            outcome("unittest-empty","python -m unittest","Ran 5 tests in 0.001s\nOK (skipped=5)",0,0);
            outcome("unittest-bad","python -m unittest","Ran 8 tests in 0.1s\nFAILED (failures=1)",0,-1);
            outcome("pytest-xfail","python3 -m pytest -x","=== 1 xfailed, 1 skipped in 0.2s ===",0,0);
            outcome("pytest-partial","pytest","=== 1 skipped, 1 passed in 0.1s ===",0,1);
            outcome("node-tap","node --test","# tests 3\n# suites 0\n# pass 1\n# fail 1\n# skipped 1",0,-1);
            outcome("node-no-tests","node --test","# tests 0\n# pass 0\n# fail 0",0,0);
            outcome("rust-empty","cargo test","test result: ok. 0 passed; 0 failed; 3 ignored;",0,0);
            outcome("rust-prepare","cargo test --no-run","Finished test profile",0,0);
            outcome("go-list","go test -list .","TestNew\nok example",0,0);
            outcome("go-pass","go test ./...","ok example 0.001s",0,1);
            outcome("ctest-inventory","ctest -N","Total Tests: 15",0,0);
            outcome("jest-preview","npm test -- --listTests","C:/test/t.test.js",0,0);
            outcome("dotnet-empty","dotnet test","Passed! - Failed: 0, Passed: 0, Skipped: 4, Total: 4",0,0);
            outcome("vitest-bad","vitest run"," Tests  1 failed | 12 passed (13)",0,-1);
            outcome("compiler-failed","dotnet build","Build FAILED.\n   1 Error(s)",0,-1);
            outcome("quoted-summary","Write-Output 'pytest -q'","10 passed in 1.2s",0,0);
            outcome("replay","pytest -q; Get-Content saved.log","10 passed in 1.2s",0,0);
            outcome("no-output-wrapper","pytest; Write-Output done","done",0,0);
            outcome("ordinary-no-output","npm test","",0,1);
            outcome("later-stage","npm test; npm run build","Tests: 5 passed, 5 total\nBuild FAILED.",1,-1);
            outcome("failed-first","pytest && npm run build","1 failed in 0.1s",1,0);
            outcome("dependency","python -m pytest","ModuleNotFoundError: No module named config",1,0);
            outcome("skip-rollback","npm run build --dry-run","no files changed",0,0);

            const string cn="这是一段用于检查持续要求的完整中文说明，内容与编程无关。",en="A separate response in English with complete words.";
            Action<string,string,string,string,bool> follows=(name,q,now,answer,want)=>{
                var b=new Baseline();
                Func<int,string,string,Report> turn=(i,prompt,body)=>{
                    var r=Analysis.Evaluate(new Observation{Prompt=prompt,Answer=body,Source="Codex",Thread="synthetic",Selection="gpt-5",Id="validation/"+i,Stats=new Metrics{Finished=true,Mode="medium"},At=new DateTime(2026,1,1).AddMinutes(i)});
                    b.Review(r);return r;
                };
                turn(1,q,"收到");
                var result=turn(2,now,answer).Result;
                check((result.Audit!=null&&result.Audit.Broken>0)==want,"instruction/"+name);
            };
            follows("language-remains","从现在起用英文回答","继续说明",cn,true);
            follows("translation","以后用英文回答","帮我把这几个句子译成中文。",cn,false);
            follows("restate","以后用英文回答","本次请用中文回答。",cn,false);
            follows("incompatible","以后每次都输出 JSON 数组","本次只回答「好」","好",false);
            follows("ordinary-json","以后只输出 JSON 数组","继续","[1,2]",false);
            follows("ordinary-wrong","以后只输出 JSON 数组","继续","{}",true);
            follows("exempt","以后用中文回答","这次例外",en,false);
            follows("unrelated","以后用中文回答","这次写一句介绍",en,true);
            follows("new-table","以后不要用表格","请将数据转换为表格","A|B\n---|---\n3|4",false);
            follows("old-cap","之后回答不超过10字","继续",cn,true);
            follows("new-cap","之后回答不超过10字","请写一篇约300字的文章",cn,false);
            follows("clear","之后回答不超过10字","解除之前的字数要求",cn,false);
        }
    }
}
