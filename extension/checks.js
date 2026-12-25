"use strict";
function taskKind(prompt){
  const q=prompt.trim().slice(0,1800);
  if(!q)return "unknown";
  if(/代码|开发|编程|部署|调试|报错|修复|程序|脚本|重构|bug|python|javascript|typescript|compile|debug|implement/i.test(q))return "code";
  if(/翻译|润色|文案|改写|写作|文章|小说|translate|rewrite/i.test(q))return "write";
  if(/调研|比较|分析|搜索|查找|研究|对比|research|compare|analyze/i.test(q))return "analysis";
  if(/为什么|什么|怎么|如何|[?？]|explain|how to/i.test(q))return "question";
  return "other";
}
function checkReply(prompt,answer) {
  if(answer.length>64000||prompt.length>64000)return "partial";
  prompt=prompt.trim();answer=answer.trim();
  if(!answer||answer.length>64000||prompt.length>64000)return "partial";
  const m=prompt.match(/\[Lens-(?:B-)?(\d{3})-(\d{2})-(\d{2})\]/);
  if(m&&prompt.includes("独立完成以下四项")&&prompt.includes("这四个键")){
    let obj;
    try{obj=JSON.parse(answer)}catch{}
    const [a,b,c]=m.slice(1).map(Number);
    if(!obj||typeof obj!=="object"||Array.isArray(obj))return "bad_format";
    const alt=m[0].startsWith("[Lens-B-");
    const digits=m.slice(1).join("").split("");
    return (alt?"testB:":"test:")+[
      !!obj&&Object.keys(obj).sort().join("")==="abcd"&&Object.keys(obj).length===4,
      obj.a===(alt?(a+b*c)%97:a*b-c),obj.b===(alt?digits.filter((v,i)=>i%2===0):digits.reverse()).join(""),
      JSON.stringify(obj.c)===JSON.stringify(alt?[...new Set([a,b,c])].sort((l,r)=>r-l):[a,b,c].sort((l,r)=>l-r)),
      obj.d===(alt?(a%3===0?a-b:a+c):(Math.floor(a/7)+1)*7)
    ].map(Number).join("");
  }
  if(/^(?:请)?(?:严格)?(?:仅|只)(?:输出|返回)(?:一个)?\s*(?:合法的|有效的|有效|合法)?\s*JSON\s*(?:对象|数组)?(?:[，。,.：:\s]|$)/i.test(prompt)){
    try{
      let obj=JSON.parse(answer);
      if(/JSON\s*数组/i.test(prompt)&&!Array.isArray(obj))return "json_fail";
      if(/JSON\s*对象/i.test(prompt)&&Array.isArray(obj))return "json_fail";
      if(obj&&typeof obj==="object")return "json_ok";
    }catch{}
    return "json_fail";
  }
  const sum=prompt.match(/^(?:请)?(?:计算|算一下)?\s*(\d{1,6})\s*([+\-*×−])\s*(\d{1,6})\s*(?:=|等于多少|是多少)?[？?。]?\s*(?:只(?:要|输出|回答)(?:数字|结果))?$/);
  if(sum&&/^-?\d{1,15}[。.]?$/.test(answer)){
    const a=+sum[1],b=+sum[3],op=sum[2];
    return (op==="+"?a+b:"-−".includes(op)?a-b:a*b)===parseInt(answer,10)?"sum_ok":"sum_fail";
  }
  const exact=prompt.match(/^(?:请)?(?:只|仅)(?:回复|输出|返回)[：:\s]*[「“"]([^」”"\r\n]{1,100})[」”"][。.]?$/);
  if(exact)return exact[1]===answer?"exact_ok":"exact_fail";
  if(!/反复|重复|照抄|原样|repeat|copy/i.test(prompt)){
    const seen=new Map();
    for(const part of answer.split(/[。！？!?\r\n]+/).filter(s=>s.length>=16).slice(0,500)){
      const n=(seen.get(part)||0)+1;seen.set(part,n);
      if(n>=4&&part.length*4>=answer.length*.45)return "loop";
    }
  }
  if(prompt.length>=30&&prompt===answer&&!/复述|重复|照抄|原样|repeat|copy/i.test(prompt))return "echo";
  const date=prompt.match(/^(?:请问)?\s*([12]\d{3})[年/-](\d{1,2})[月/-](\d{1,2})日?\s*(?:是)?(?:星期几|周几)[？?。]?$/);
  if(date){
    const [y,m,d]=date.slice(1).map(Number),day=new Date(Date.UTC(y,m-1,d));
    const weekdays=Array.from(answer.matchAll(/(?:星期|周)([日天一二三四五六])/g));
    if(answer.length<=80&&day.getUTCFullYear()===y&&day.getUTCMonth()===m-1&&day.getUTCDate()===d&&weekdays.length===1)
      return "日一二三四五六"[day.getUTCDay()]===weekdays[0][1].replace("天","日")?"date_ok":"date_fail";
  }
  const exactLines=prompt.match(/^(?:请)?(?:严格)?(?:只|仅|恰好|正好)(?:输出|返回|回复)\s*([1-9]\d?)\s*行(?:[，。,.：:\s]|$)/);
  if(exactLines)return answer.split("\n").filter(x=>x.trim()).length===+exactLines[1]?"lines_ok":"lines_fail";
  const limit=prompt.match(/^(?:请)?(?:回复|回答|全文|输出)(?:长度)?(?:不得超过|不超过|最多)\s*([1-9]\d{0,3})\s*字(?:[，。,.：:\s]|$)/);
  if(limit&&(answer.match(/[\u4e00-\u9fffA-Za-z]/g)||[]).length>+limit[1])return "limit_fail";
  const lang=prompt.match(/^(?:请)?(?:全程|仅|只|务必)?(?:使用|用)(中文|英文|英语)(?:回答|回复|作答)(?:[，。,.：:\s]|$)/);
  if(lang&&answer.length>=20&&!answer.includes("\u0060\u0060\u0060")){
    const zh=lang[1]==="中文",cn=(answer.match(/[\u4e00-\u9fff]/g)||[]).length,en=(answer.match(/[A-Za-z]/g)||[]).length;
    if((zh?cn:en)===0&&(zh?en:cn)>=15)return "language_fail";
    if((zh?cn:en)>=15&&(zh?en:cn)===0)return "language_ok";
  }
  if(!/错误|不正确|反例|判断|找错|错题|wrong|incorrect/i.test(prompt)){
    for(const eq of answer.matchAll(/^[ \t]*(\d{1,6})[ \t]*([+\-*×−])[ \t]*(\d{1,6})[ \t]*[=＝][ \t]*(-?\d{1,15})[。.]?[ \t]*\r?$/gm)){
      const a=+eq[1],b=+eq[3],op=eq[2];
      if((op==="+"?a+b:"-−".includes(op)?a-b:a*b)!==+eq[4])return "equation";
    }
  }
  const lines=answer.split("\n").map(v=>v.trim()).filter(v=>v.length>=28).slice(0,500);
  const counts=new Map();
  for(const s of lines){
    const n=(counts.get(s)||0)+1; counts.set(s,n);
    if(n>=4&&n*2>=lines.length)return "repeat";
  }
  return "none";
}
if(typeof module==="object")module.exports=checkReply;
