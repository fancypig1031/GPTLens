const check=require("../extension/checks.js"), assert=require("node:assert/strict");
for(const [q,a,k] of [
  ["你好","我是 GPT-4","none"],["23×24","552","sum_ok"],["123+2","123","sum_fail"],
  ["请计算 1 加 2 等于多少？","2 + 1 = 3。","sum_ok"],["1+2","答案是4","sum_fail"],
  ["7 减 2","2-7=-5","none"],["123+2只要数字","答案是125","none"],
  ["2026-12-25是周几","不是星期四","none"],["2026-12-25是周几","可能是周五","none"],
  ["只输出JSON对象","[]","json_fail"],["只输出JSON数组","{}","json_fail"],
  ["2026年12月25日是星期几？","星期五","date_ok"],["2026-12-25是周几","周四","date_fail"],
  ["2026-02-30是周几","周四","none"],["只输出2行：列出颜色","红\n蓝","lines_ok"],
  ["只输出3行","a\nb","lines_fail"],["回答不超过3字：请说你好","你好你好","limit_fail"],
  ["请用中文回答：猫是什么","This answer is only in English.","language_fail"],
  ["计算结果","7 × 12 = 83","equation"],["找错题","7 × 12 = 83","none"],
  ["[Lens-B-321-12-10] 独立完成以下四项 这四个键",'{"a":53,"b":"3120","c":[321,12,10],"d":309}',"testB:11111"],
  ["[Lens-B-321-12-10] 独立完成以下四项 这四个键","oops","bad_format"],
  ["只输出 JSON","[]","json_ok"],["只输出 JSON","no","json_fail"],["仅回复「ok」","yes","exact_fail"],
  ["[Lens-321-12-10] 独立完成以下四项 这四个键",'{"a":3842,"b":"0121123","c":[10,12,321],"d":322}',"test:11111"],
  ["hello",("x".repeat(35)+"\n").repeat(5),"loop"]
])assert.equal(check(q,a),k);
assert.equal(check("请列出3条要点","1. 甲\n2. 乙"),"list_fail");
assert.equal(check("请列出2条要点","1. 甲\n2. 乙"),"list_ok");
assert.equal(check("请列出3条要点","下列两处有说明\n1. 甲\n2. 乙"),"none");
assert.equal(check("回答必须包含「离线」。","离线处理。"),"keyword_ok");
assert.equal(check("回答不得包含「离线」。","离线处理。"),"keyword_fail");
assert.ok(check.correction("你之前理解错了，重新检查。"));
assert.ok(!check.correction("请翻译“理解错了”。"));
assert.equal(check.profile("问","短"),null);
const plain="先检查配置文件中的参数，再在同一个目录执行对应的验证。如果依赖缺失，先记录报错位置与环境，最后把每项检查的返回结果汇总到报告里。操作完成后，可以继续核对最终产物。";
assert.deepEqual(check.profile("怎么检查这个程序",plain),[1,1,1,0,81,20,12,37,49,0,0,0,0,12]);
assert.equal(check.profile("请给出清单",plain)[3],2);
assert.equal(check.profile("一句话概括",plain)[3],1);
assert.equal(check.profile("请用 JSON",plain)[3],3);
assert.equal(check.profile("请给出清单",plain,2)[9],1000);
assert.equal(check("列出3条建议","第一条\n第二条",2),"list_fail");
assert.equal(check("列出2条建议","第一条\n第二条",2),"list_ok");
assert.equal(check("列出3条建议","第一条\n第二条",0),"none");
const criteria=require("../extension/audit.js");
const english="This answer is clearly written in English.";
assert.deepEqual(criteria("以后都用中文回答，不要用表格。",english).slice(14,20),[1,0,2,0,0,0]);
assert.deepEqual(criteria("从现在起，只输出 JSON 数组。",plain).slice(14,20),[0,2,0,0,0,0]);
assert.deepEqual(criteria("以后用中文回答，这次用英文回答。",english).slice(8,15),[2,0,0,0,0,0,1]);
assert.deepEqual(criteria("本次忽略之前的要求",plain).slice(8,20),[-1,-1,-1,-1,-1,-1,0,0,0,0,0,0]);
assert.deepEqual(criteria("取消之前的格式限制",plain).slice(14,20),[0,-1,-1,-1,0,0]);
assert.deepEqual(criteria("请用中文回答，使用表格，禁止代码块，最多90字，只输出3行。",plain).slice(8,14),[1,0,1,2,90,3]);
assert.deepEqual(criteria("回答必须包含「离线」，不得包含「收费」，必须出现「收费」。","只支持离线").slice(20,23),[2,0,0]);
assert.deepEqual(criteria("不要用表格","plain",{table:true}).slice(3,5),[1,2]);
assert.deepEqual(criteria("这次不要用表格","a|b\n---|---\n1|2").slice(3,5),[1,2]);
assert.deepEqual(criteria("以后都要小心","return 1",{code:true}).slice(3,5),[0,1]);
assert.equal(criteria("只输出 JSON 对象","{}")[2],1);
assert.equal(criteria("只输出 JSON 数组","[1]")[2],2);
assert.equal(criteria("只输出 JSON 对象","{}",{code:true})[2],3);
assert.equal(criteria("你又忘了我的要求吗？",plain)[22],1);
assert.equal(criteria("请翻译这句话：你忘了",plain)[22],0);
assert.equal(criteria("回复","A".repeat(64001)),null);
assert.deepEqual(criteria("如果以后用中文回答，请讨论弊端",plain).slice(8),new Array(17).fill(0));
assert.deepEqual(criteria("请举个例子，\x60\x60\x60以后不要用表格\x60\x60\x60",plain).slice(8),new Array(17).fill(0));
assert.equal(criteria("Always reply in English",plain)[14],2);
assert.ok(!JSON.stringify(criteria("必须包含「SECRET」","SECRET")).includes("SECRET"));
assert.equal(criteria("安卓，主要用 ChatGPT App",plain)[23],1);
assert.equal(criteria("我用的是 Chrome，我的套餐是 Plus，我的预算是500元",plain)[23],14);
assert.equal(criteria("继续","你用的是什么系统？")[24],1);
assert.equal(criteria("帮我做调查问卷","你的预算是多少？")[24],0);

assert.equal(check("这一次只回复「收到」","收到"),"exact_ok");
assert.equal(check("本次请只回答「OK」","NO"),"exact_fail");
assert.equal(criteria("请把以下文字译为英文：新项目。",english)[8],-1);
assert.equal(criteria("这次不要输出 JSON，使用一句话。",plain)[9],-1);
assert.equal(criteria("本次不要输出 JSON。",plain)[15],0);
assert.equal(criteria("以后不用 JSON 了，恢复普通回答。",plain)[15],-1);
assert.equal(criteria("将下面结果整理成表格。","L|R\n---|---\nA|B")[10],1);
assert.equal(criteria("请写一篇约300字的文章",plain)[12],-1);
assert.deepEqual(criteria("这次只回复「OK」","OK").slice(8,14),[-1,-1,-1,-1,-1,-1]);
assert.equal(check.signals("你上次算错了，重新算。").feedback,-1);
assert.equal(check.signals("问题已经解决了").feedback,1);
assert.equal(check.signals("已解决了").feedback,1);
assert.equal(check.signals("再跑一遍测试").feedback,2);
assert.equal(check.signals("译成中文：你上次算错了。").feedback,0);
assert.equal(check.signals("如果问题已经解决了怎么办？").feedback,0);
assert.equal(check.signals("1 + 2？").key,check.signals("1+2").key);
assert.equal(check.signals("请计算 02 + 001 等于多少？只要数字").key,check.signals("1+2").key);
assert.equal(check.signals("算一下 6 × 5？").key,check.signals("5*6").key);
assert.notEqual(check.signals("2−1").key,check.signals("1-2").key);
assert.equal(check.signals("请问2026年12月1日是星期几？").key,check.signals("2026/12/01周几").key);
assert.equal(check.signals("先改动，然后重构，最后测试").steps,2);
const terms=criteria.terms();
assert.equal(terms("以后每条回复必须包含「PRIVATE」","了解",1),null);
assert.deepEqual(terms("继续","A PRIVATE reply",2),[1,0,0]);
assert.deepEqual(terms("这次说明一下","A test reply",3),[1,1,1]);
assert.equal(terms("这次只回复「OK」","OK",4),null);
assert.equal(terms("以后每条回复必须以「签」结尾。","知道",5),null);
assert.deepEqual(terms("下一项","PRIVATE签",6),[2,0,0]);
assert.deepEqual(terms("下一项","不可用",7),[2,2,2]);
assert.equal(terms("取消之前的关键词要求","完成",8),null);
assert.deepEqual(terms("下一项","不可用",9),[1,1,1]);
assert.equal(terms("继续","不可用",604800020),null);
const negative=criteria.terms();
negative("以后不要出现「A」","ok",1);
assert.deepEqual(negative("继续","B",2),[1,0,0]);
assert.deepEqual(negative("继续","A",3),[1,1,1]);
for(let i=4;i<=22;i++)negative("继续","B",i);
assert.equal(negative("继续","A",23),null);

assert.deepEqual(criteria.facts("说明","36/184（19.6%）"),[1,0,0,0]);
assert.deepEqual(criteria.facts("说明","36/184（51.2%）"),[1,1,0,0]);
assert.equal(criteria.facts("讨论算式","错误示例 36/184=51.2%"),null);
assert.deepEqual(criteria.facts("说明","36/184，覆盖率约为19.6%。"),[1,0,0,0]);
assert.equal(criteria.facts("说明","-1/4=25%"),null);
assert.equal(criteria.facts("材料：样本数为1,240。\n请总结。","样本数为1。"),null);
assert.equal(criteria.facts("请核对","5/0=42%"),null);
assert.equal(criteria.facts("材料：样本量为35条。\n请改为80条。","样本量为80条。"),null);
assert.deepEqual(criteria.facts("材料：样本量为35条，已验证为12条。\n请总结。","样本量为35条，已验证为13条。"),[0,0,2,1]);
assert.equal(criteria.facts("材料：样本量为35条。\n请总结。","样本量为35件。"),null);
assert.equal(criteria.facts("材料：样本量为35条，样本量为25条。\n请总结。","样本量为35条。"),null);
assert.equal(criteria.joinKey("问","答"),"");
assert.notEqual(criteria.joinKey("同一题","这项数值应该为 1.5 条"),criteria.joinKey("同一题","这项数值应该为 15 条"));
assert.equal(criteria.joinKey("我的 问题","这是第一行文字\n这是第二行"),"local-v1|4|我的问题|这是第一行文字这是第二行");
console.log("PASS JS rules, profile, correction, durable context, local material and numeric checks");
const inspected=(q,a,m={})=>criteria.review()(q,a,{...m,at:1,check:check(q,a,m.listLength||0),facts:criteria.facts(q,a)});
const bits=(q,a,m)=>inspected(q,a,m)||Array(15).fill(0);
assert.deepEqual(bits("总时长为2分钟。请总结。","总时长是120秒。").slice(3,5),[1,0]);
assert.deepEqual(bits("总时长为2分钟。请总结。","总时长是45秒。").slice(3,5),[1,1]);
assert.deepEqual(bits("材料：总时长为2分钟。\n请总结。","总时长为3分钟。").slice(3,5),[0,0]);
assert.deepEqual(bits("假设总时长为2分钟。","总时长为3分钟。").slice(3,5),[0,0]);
for(const [a,n,bad] of [
  ["价格：25元 × 20% = 5元。",1,0],["价格：25元 × 20% = 7元。",1,1],
  ["比例从20%到30%，增长10个百分点。",1,0],["比例从20%到30%，增长2个百分点。",1,1],
  ["从20元到30元，增长50%。",1,0],["从20元到30元，降低50%。",1,1],
  ["从20%到30%，增长10%。",0,0],["42分钟 = 2520秒。",1,0],["42分钟 = 25秒。",1,1],
  ["1GiB = 1000MiB。",1,1],["1.2GB = 1200MB。",1,0],
  ["2+4+5=9",0,0],["1/0=2",0,0],["例子：3+3=8",0,0],["错误示例：2+4=8",0,0],
  ["2/5=40%。",0,0],["2/5=90%。",0,0]
])assert.deepEqual(bits("核验数值",a).slice(5,7),[n,bad],a);
assert.equal(bits("用表格列出三种方案。","第一项第二项",{tableRows:2})[8],0);
assert.equal(bits("请列出三种方案。","甲方案\n乙方案",{listLength:2})[8],1);
assert.equal(bits("请列出三种方案。","甲方案\n乙方案\n丙方案",{listLength:3})[8],0);
const uri={href:"https://example.org/demo.pdf#test",label:"demo.pdf"};
assert.deepEqual(bits("请提供两个来源链接。","原始文件和参考来源",{links:[uri,{...uri,href:"https://example.org/demo.pdf#demo2"}]}).slice(7,11),[1,1,1,0]);
assert.deepEqual(bits("给出官网网址。","具体链接请自行查找。").slice(7,9),[1,1]);
assert.deepEqual(bits("附上原文链接。","具体链接请自行查找。",{links:[uri]}).slice(7,9),[1,0]);
assert.equal(bits("附上原文链接。","具体链接请自行查找。",{links:[{...uri,label:"demo.zip"}]})[10],1);
assert.equal(bits("描述文件。","具体链接请自行查找。",{links:[{...uri,label:"name.pdf"}]})[9],0);
assert.equal(bits("附上来源链接。","无法提供原始链接。")[8],0);
assert.equal(bits("资料。","时长：2分钟 = 50秒。",{code:true})[6],0);
const previous=criteria.review();
previous("处理时长为2分钟。笔记本支持触摸屏。","已收到记录。",{at:40});
const inheritedCheck=previous("据此总结。","处理时长为120秒。笔记本不支持触摸屏。",{at:41});
assert.deepEqual(inheritedCheck.slice(3,5),[1,0]);
assert.deepEqual(inheritedCheck.slice(12),[1,1,1]);
assert.equal((previous("据此说明。","台式机不支持触摸屏。",{at:42})||[])[13]||0,0);
previous("切换项目，新项目的资料。","已收到要求。",{at:43});
assert.equal((previous("据此总结。","处理时长为120秒。",{at:44})||[])[12]||0,0);
previous("处理时长为2分钟。","明白您的要求。",{at:45});
assert.equal((previous("据此总结。","处理时长为120秒。",{at:86400100})||[])[12]||0,0);
const trail=criteria.review();trail("为什么这么慢，并给出改进方案。","因为处理数据太多，建议先分批。",{at:10});
assert.ok(trail("继续","因为数据较多，建议按需分批。",{at:11})[11]);
for(const [q,f] of [["我实测通过了。",1],["我测试了，结果仍然有误。",-1],["验收没通过。",-1],["验收通过了吗？",0],["这个能用吗？",0],["好的",0],["我测试了，但是换了新版本。",0]])assert.equal(check.signals(q).feedback,f,q);
assert.equal(check("只输出两行。","第一行\n第二行"),"lines_ok");
assert.equal(check("只输出两行。","第一行\n第二行\n第三行"),"lines_fail");
const quantityReview=criteria.review();
for(const [q,ok,bad] of [["甲组用时75秒，乙组用时1分钟。谁更快？","乙组更快。","甲组更快。"],
  ["东区费用为1.2万元，西区费用为11900元，哪一组更便宜？","西区更便宜。","东区更便宜。"],
  ["A机内存16GiB，B机内存16GB，哪个更大？","A机更大。","B机更大。"],
  ["蓝队正确率83%，白队正确率92%，谁更低？","蓝队更低。","白队更低。"],
  ["两地距离多远？","共行驶84公里，耗时2小时，平均每小时42公里。","共行驶84公里，耗时2小时，平均每小时44公里。"],
  ["报告吞吐量。","备份了1.5GB，耗时15秒，平均每秒100MB。","备份了1.5GB，耗时15秒，平均每秒150MB。"],
  ["报告完成数量。","共计处理了240项，耗时2分钟，平均每秒处理2项。","共计处理了240项，耗时2分钟，平均每秒处理4项。"]]){
  assert.deepEqual(quantityReview(q,ok).slice(5,7),[1,0],q);
  assert.deepEqual(quantityReview(q,bad).slice(5,7),[1,1],q);
}
for(const [q,answer] of [["甲组用时75秒，乙组用时75秒。谁更快？","乙组更快。"],
  ["甲组用时75秒，乙组用时1分钟。谁更快？","也可能是乙组更快。"],
  ["甲组用时75秒，乙组用时1分钟。谁更快？","乙组更慢。"],
  ["甲组用时75秒，乙组用时1分钟。谁更快？","丙组更快。"],
  ["甲组用时75秒，乙组用时1分钟。谁更快？","并非甲组更快。"],
  ["甲组用时75秒，乙组耗时1分钟。谁更快？","甲组更快。"],
  ["请翻译以下内容。","处理12项，耗时4秒，每秒2项。"],
  ["请计算速度。","下载120MB，耗时6秒，平均每秒上传2MB。"],
  ["报平均用量。","处理10项，耗时3秒，平均每秒3.3项。"],
  ["报告结果。","处理10项，耗时0秒，平均每秒2项。"],
  ["报告结果。","处理10项，耗时3秒，平均每秒5页。"],
  ["核对速度。","假如共传输1024MB，耗时4秒，平均每秒128MB。"]])assert.equal((quantityReview(q,answer)||[])[5]||0,0,answer);
for(const q of ["请列出三条减少第19个队列延迟的建议。","给我列出三条节省内存的措施。","试一试，列出三条规避库存风险的建议。"]){
  assert.deepEqual(quantityReview(q,"1. 使用缓存\n2. 分批",{listLength:2}).slice(7,9),[1,1],q);
  assert.deepEqual(quantityReview(q,"1. 使用缓存\n2. 分批\n3. 复用",{listLength:3}).slice(7,9),[1,0],q);
}
for(const q of ["请算出 33 + 58","请帮我计算一下33加58","请你求出：58+33是多少？","求33+58","算算33+58"]){
  assert.equal(check(q,"91"),"sum_ok",q);assert.equal(check(q,"95"),"sum_fail",q);
}
console.log("PASS 4.4 browser goal coverage, counts, quantities, source links, context and feedback");
