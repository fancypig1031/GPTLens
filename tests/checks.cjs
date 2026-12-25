const check=require("../extension/checks.js"), assert=require("node:assert/strict");
for(const [q,a,k] of [
  ["你好","我是 GPT-4","none"],["23×24","552","sum_ok"],["123+2","123","sum_fail"],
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
console.log("PASS JS rules");
