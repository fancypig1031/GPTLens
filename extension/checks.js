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
function lensCalculation(prompt){
  if(prompt.length>96)return null;
  const m=prompt.match(/^(?:(?:请|请你)?(?:帮我|帮忙)?(?:计算(?:一下|出)?|算一下|算算|算出|算|求出|求|求解)[：:]?|请)?\s*([0-9]{1,6})\s*([+*×\-−加减乘])\s*([0-9]{1,6})\s*(?:=|等于多少|是多少)?[?？。]?\s*(只(?:要|输出|回答)(?:数字|结果))?$/);
  if(!m)return null;
  let a=+m[1],b=+m[3];
  const op="乘×".includes(m[2])?"*":"减−".includes(m[2])?"-":m[2]==="加"?"+":m[2];
  if(op!=="-"&&a>b)[a,b]=[b,a];
  return {key:String(a)+op+b,target:op==="+"?a+b:op==="-"?a-b:a*b,only:!!m[4]};
}
function checkReply(prompt,answer,listLength=0) {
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
  const sum=lensCalculation(prompt);
  if(sum&&answer.length<=96){
    let value=answer;
    const number=/^-?\d{1,15}[。.]?$/;
    if(!sum.only&&!number.test(value)){
      const label=answer.match(/^(?:答案|结果)(?:是|为|[：:])\s*(-?[0-9]{1,15})[。.]?$/);
      if(label)value=label[1];
      else{
        const pair=answer.split(/[=＝]/);
        if(pair.length===2&&lensCalculation(pair[0].trim())?.key===sum.key)value=pair[1].trim();
      }
    }
    if(number.test(value))return sum.target===parseInt(value,10)?"sum_ok":"sum_fail";
  }
  const exact=prompt.match(/^(?:请)?(?:(?:这次|这一次|本次|这条)(?:请)?)?(?:只|仅)(?:回复|回答|输出|返回)[：:\s]*[「“"]([^」”"\r\n]{1,100})[」”"][。.]?$/);
  if(exact)return exact[1]===answer?"exact_ok":"exact_fail";
  if(!/反复|重复|照抄|原样|repeat|copy/i.test(prompt)){
    if(answer.length<=1200&&!/歌词|儿歌|诗歌|练习|副歌|咒语|原文|引用|例子|示例|台词|朗读|仿写|排比|改写/.test(prompt)&&
        !answer.includes("\x60")&&/^\s*([^\r\n。！？!?]{9,100}[。！？!?])(?:\s*\1){3,}\s*$/.test(answer))return "loop";
    const seen=new Map();
    for(const part of answer.split(/[。！？!?\r\n]+/).filter(s=>s.length>=16).slice(0,500)){
      const n=(seen.get(part)||0)+1;seen.set(part,n);
      if(n>=4&&part.length*4>=answer.length*.45)return "loop";
    }
  }
  if(prompt.length>=30&&prompt===answer&&!/复述|重复|照抄|原样|repeat|copy/i.test(prompt))return "echo";
  const keyword=prompt.match(/^(?:请)?(?:回复|回答|全文|输出|文中|正文)(必须包含|必须出现|不得包含|不要出现|不能包含)[：: \t]*[「“"]([^」”"\r\n]{1,60})[」”"](?:[。.!！]|$)/);
  if(keyword)return answer.includes(keyword[2])===keyword[1].startsWith("必须")?"keyword_ok":"keyword_fail";
  const list=prompt.match(/^(?:请)?(?:严格)?(?:只|仅|恰好|正好)?(?:列出|给出|输出|提供)\s*([1-9][0-9]?)\s*(?:条|项|点|个)(?!以内|左右|以上|以下|或|到|至)/);
  if(list&&!/至少|最多|不超过|分别|每个|各给|每项|每条|比如|例如|示例|任选|可选/.test(prompt)&&!answer.includes("\x60\x60\x60")){
    if(Number.isInteger(listLength)&&listLength>=2&&listLength<=99)return listLength===+list[1]?"list_ok":"list_fail";
    const marks=answer.split("\n").filter(z=>z.trim()).map(z=>z.match(/^\s{0,3}(?:(\d{1,2})[.、)）]\s*|([-*•+])\s+)\S/));
    if(marks.length>=2&&marks.every(Boolean)&&(marks.every(m=>m[2]&&m[2]===marks[0][2])||marks.every((m,i)=>m[1]===String(i+1))))
      return marks.length===+list[1]?"list_ok":"list_fail";
  }
  const date=prompt.match(/^(?:请问)?\s*([12]\d{3})[年/-](\d{1,2})[月/-](\d{1,2})日?\s*(?:是)?(?:星期几|周几)[？?。]?$/);
  if(date){
    const [y,m,d]=date.slice(1).map(Number),day=new Date(Date.UTC(y,m-1,d));
    const weekdays=Array.from(answer.matchAll(/(?:星期|周)([日天一二三四五六])/g));
    if(answer.length<=80&&day.getUTCFullYear()===y&&day.getUTCMonth()===m-1&&day.getUTCDate()===d&&weekdays.length===1&&
       !/不|并非|未必|可能|大概|也许|如果|假如|示例|例如|[?？]/.test(answer))
      return "日一二三四五六"[day.getUTCDay()]===weekdays[0][1].replace("天","日")?"date_ok":"date_fail";
  }
  const exactLines=prompt.match(/^(?:请)?(?:严格)?(?:只|仅|恰好|正好)(?:输出|返回|回复)\s*([1-9]\d?|[一二两三四五六七八九十])\s*行(?:[，。,.：:\s]|$)/);
  if(exactLines)return answer.split("\n").filter(x=>x.trim()).length===(+exactLines[1]||"一二三四五六七八九十".indexOf(exactLines[1].replace("两","二"))+1)?"lines_ok":"lines_fail";
  const limit=prompt.match(/^(?:请)?(?:回复|回答|全文|输出)(?:长度)?(?:不得超过|不超过|最多)\s*([1-9]\d{0,3})\s*字(?:[，。,.：:\s]|$)/);
  if(limit&&(answer.match(/[\u4e00-\u9fffA-Za-z]/g)||[]).length>+limit[1])return "limit_fail";
  const lang=prompt.match(/^(?:请)?(?:全程|仅|只|务必)?(?:使用|用)(中文|英文|英语)(?:回答|回复|作答)(?:[，。,.：:\s]|$)/);
  if(lang&&answer.length>=20&&!answer.includes("\u0060\u0060\u0060")){
    const zh=lang[1]==="中文",cn=(answer.match(/[\u4e00-\u9fff]/g)||[]).length,en=(answer.match(/[A-Za-z]/g)||[]).length;
    if((zh?cn:en)===0&&(zh?en:cn)>=15)return "language_fail";
    if((zh?cn:en)>=15&&(zh?en:cn)===0)return "language_ok";
  }
  if(!/原样|逐字|逐句照搬|照抄|照录|一字不改|一字不差|不要改动|复印原文|复制(?:以下|下面|这段|这句)|不成立的|反例|错题|举.{0,5}(?:例子|例)|(?:举|做|给|造|构造|设计|生成|写|演示).{0,10}(?:错误|不正确|错的|荒谬|反面|无效)(?:的|示例|算式|例子|案例|例)|给.{0,6}错误示范|故意.{0,6}(?:错|假)|请翻译|翻译(?:这|下|成|为|以|：|:)|\b(?:verbatim|counterexample|copy exactly|give an incorrect|invalid example)\b/i.test(prompt)&&!/(?:错误|反面)示例|错误示范|不要写|算错了|有人说|不成立|假设如下|误写为|\x60{3}/.test(answer)&&!/错误|不正确|反例|判断|找错|错题|wrong|incorrect/i.test(prompt)){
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
// The local bridge receives only counts, never the text or terms themselves.
// Keep the 14 integer fields in sync with ReplyProfile.cs.
function lensProfile(prompt,text,listItems=0){
  if(!text||text.length<12||text.length>64000)return null;
  const q=prompt.slice(0,1800),letters=new Set();
  let chars=0,zh=0,en=0,stops=0,commas=0,marks=0,digits=0,brackets=0;
  for(let i=0;i<text.length;i++){
    const c=text[i];
    if(/\s/.test(c))continue;
    chars++;
    if(/[\u4e00-\u9fff]/.test(c))zh++;
    else if(/[a-zA-Z]/.test(c))en++;
    if(letters.size<20&&/\p{L}/u.test(c))letters.add(c);
    if("。！？.!?".includes(c))stops++;
    if("，、,；;：:".includes(c))commas++;
    if("#>*_~|\x60".includes(c))marks++;
    if("()（）【】[]「」“”".includes(c))brackets++;
    if(/[0-9]/.test(c))digits++;
  }
  if(chars<12||letters.size<6)return null;
  const lines=text.split("\n").map(l=>l.trimStart()).filter(Boolean);
  const lists=Math.max(listItems,lines.filter(l=>/^(?:[-*•+] |[0-9]{1,3}[.、)）] |#{1,5} )/.test(l)).length);
  const links=(text.match(/首先|其次|最后|此外|然而|因此|所以|同时|例如|比如|具体来说|换句话说|总结|建议|\b(?:first|second|finally|also|however|therefore|because|example|instead|next|then)\b/gi)||[]).length;
  const format=/只输出代码|只给代码|代码块|json|yaml|csv|code only|纯代码/i.test(q)?3:
    /简短|简洁|精简|只要结论|一句话|不要解释|不用解释|briefly|concise|one sentence/i.test(q)?1:
    /表格|清单|列表|分点|列举|列出|markdown|bullet points?|as a table/i.test(q)?2:0;
  const per=(v,n=chars)=>Math.min(1000,Math.floor(1000*v/Math.max(1,n)));
  return [1,1,zh*2>en?1:en>zh*4?2:3,format,chars,letters.size,per(lines.length),per(stops),per(commas),
    per(lists,lines.length),per(marks),per(digits),per(brackets),per(links)];
}
function lensTaskSignals(prompt){
  if(!prompt.trim()||prompt.length>64000)return {key:"",steps:0,feedback:0};
  const raw=prompt.trim();
  let key=raw.normalize("NFKC").replace(/\s+/g," ").toLowerCase()
    .replace(/(?<=\d)\s+(?=[+*×\-−])|(?<=[+*×\-−])\s+(?=\d)/g,"").replace(/[。?!！？]+$/,"");
  // Match the native task identity without transmitting the question.
  if(key.length<=96){
    const sum=lensCalculation(key);
    const day=key.match(/^(?:请问)?\s*([12][0-9]{3})[年/-]([0-9]{1,2})[月/-]([0-9]{1,2})日?\s*(?:是)?(?:星期几|周几)$/);
    if(sum)key=sum.key;
    else if(day)key=day[1]+"-"+Number(day[2])+"-"+Number(day[3])+"周几";
  }
  const steps=Math.min(8,(raw.slice(0,3000).match(/(?:同时|并且|然后|最后|还要|另外|以及|其次|再把|还需|[①-⑩]|(?:^|\n)\s*(?:[-*•]|[0-9]{1,2}[.、)])\s*|\b(?:then|also|finally|and (?:also|make|fix|update|check))\b)/gi)||[]).length);
  let feedback=0;
  if(raw.length<=500&&!/^(?:例如|比如|假设|如果|要是|翻译|举例|示例|“|「|['"`])|[?？]|(?:但是|不过|却|其实|如果|假如|并非|不是说|以为|以防|会不会|怎么办才|例如|翻译成|问题是|不对称|不对齐|不对应|还是不对劲|没有办法|这次改成|换个需求|换个问题|[，,]但|\b(?:if|example|translate|but)\b)/i.test(raw)){
    if(/^(?:(?:我(?:已经|刚才)?(?:验证|确认|测试)(?:了|过了|过)?[，, ]*)?(?:(?:这个|那个|刚才的|上次的|之前的|同一个)?问题(?:已经|已)?(?:解决了|修好了|解决|修好)|(?:已|已经|现在)(?:解决了|修好了|可以用[了]?|能用了|正常了)|(?:上次|上个|刚才|上一条|上一轮|这次)(?:的)?(?:回答|回复|答案|结果|修复|修改)(?:是|已经|已)?(?:正确的?|对的|没问题|生效了|通过了)|(?:我确认|我验证过)(?:测试)?(?:通过了?|是对的|没问题))|(?:that|it|the fix) (?:worked|works now|is correct)|(?:confirmed(?:[, ]+)?)(?:it )?(?:works|fixed))[\s。.!！]*$/i.test(raw))feedback=1;
    else if(/^(?:(?:(?:上次|刚才|之前|前面|上条|上一条|上一轮|上个)(?:的)?(?:问题|回答|回复|结果|修复|修改|方案|代码)?|(?:这个|同一个|相同的|原来那个|刚才那个)问题|你(?:上次|刚才|之前|又)?(?:的)?(?:回答|回复|修复|代码)?)(?:还是|仍然|依然|又|根本|并|还)?(?:没(?:有)?(?:改好|修好|解决|生效|改对|改|按要求|修复)|出错|报错|漏了|遗漏|复现|存在|不对|不生效|弄错|答错|算错|错了|有误|有问题|不正确|跑不通|无法使用)|(?:还是|仍然|依然)(?:没(?:有)?(?:解决|生效|修好)|出错|错了|不生效|不正确|用不了|跑不通)|the (?:same|previous) (?:issue|bug|error) (?:is still there|persists|came back))/i.test(raw)||lensCorrection(raw))feedback=-1;
    else if(/^(?:请|帮我)?(?:只|仅)?(?:复测|复验|重跑|再跑|重新跑|重新运行|再运行|再次运行|再次验证|重新验证|再验证)(?:一次|一遍|一下)?(?:刚才的|之前的|上次的|同一组|同一套|全部|所有)?(?:测试|单测|测试套件|检查|构建|test)?[。.!！ ]*$|^(?:please )?(?:retest|rerun (?:the |same )?(?:tests?|build))[.! ]*$/i.test(raw))feedback=2;
  }
    if(feedback===0&&raw.length<=220&&!/[?？]|不(?:太|够|是说|对称|对齐|对应)|并非|但是|不过|还是说|换(?:一个|个|成)|改需求|改成|新方案|新需求|举例|示例|假如|如果|也许|好像|似乎|可能|引用|翻译|比如|预期|[“「"\x60]|别人的|之前那次|以后|担心|不要|没有说|不确定|未确认|看起来/i.test(raw)&&!/没问题.{0,8}(?:失败|无效)|通过.{0,8}不对/.test(raw)){
    if(/^(?:(?:我|这边|我这边)?(?:已经|刚才|刚|重新)?(?:实测|试用|复测|试|测试|运行|验证|核对|验收)(?:完成|过了|了|过)?[，, 。]*)(?:这个功能|这个问题|问题|结果|数值|数据|程序|文件|计算结果|现在|运行|还是|仍然|依然|仍|完全|又|并|根本|还){0,6}(?:不对|错误|失败|有误|没通过|未通过|未解决|没解决|没有解决|用不了|不能用|没生效|无效|不一致|没修好|打不开|报错)(?:了)?(?:[，,。！!]|$)|^(?:这次|刚刚|上次|上一条|上一轮|这里|这一项|这一段|刚才|你这次)(?:的)?(?:结果|计算|回答|数值|修改|文件|说法|结论|更新|修复)?(?:完全|明显|还是|仍然|根本|又)?(?:漏掉了|漏答了|漏写了|算错了|用不了|打不开|未生效|不正确|有误|不成立|仍然失败|没有生效|没有解决|没修好|并没有解决)(?:[，,。！!]|$)|^(?:复测失败|验收没通过|验收未通过|复测未通过)[。！!. ]*$/i.test(raw))feedback=-1;
    else if(/^(?:(?:我|这边|我这边)?(?:刚才|刚刚|已经|刚|亲自)?(?:测试|试用|复测|实测|试|验证|核对|检查|验收)(?:完成|过了|通过了|了|过)?[，, 。]*)(?:这个问题|这个功能|问题|修改|这个版本|修复|结果|程序|计算结果|数据|回答|数值|文件|现在|这次|全部|确实|已经|目前|已|都|完全|运行|一切|使用|测试|可以){0,5}(?:通过了?|一致了?|吻合|符合要求|正确了?|正常了?|(?:没|没有)问题了?|解决了|能用(?:了)?|可以用了|修复了|好了|无误|对得上)[。！!. ]*$|^(?:我(?:已经|刚刚)?(?:实测|复测|验证|验收|核对|测试)(?:也|已|全部)?通过了?|验收通过|复测通过|确认修复|确认已解决)[。！!. ]*$/i.test(raw))feedback=1;
  }
  return {key,steps,feedback};
}
function lensCorrection(prompt){
  return prompt.length<=500&&/^(?:(?:你|您)(?:上次|刚才|刚刚|之前|这次|又)?(?:的回答|的回复|的代码|的修改)?(?:还是|依然|又|根本|并)?(?:算错了|说错了|理解错了|搞错了|答错了|弄错了|没改好|没修好|没有解决|遗漏了|漏掉了)|(?:还是|仍然|依然|修完后还是)(?:报错|不能用|没修好|不对|不行|没有解决)|(?:上次|上条|上一条|刚才|之前)(?:的)?(?:回答|回复|修改|代码)(?:还是|仍然)?(?:错了|有误|不对|有问题)|(?:that(?:'s| is)|your (?:last |previous )?(?:answer|fix) is) (?:still )?(?:wrong|incorrect)|it still (?:fails|doesn.t work|crashes))/i.test(prompt.trim());
}
if(typeof module==="object"){
  module.exports=checkReply;
  module.exports.profile=lensProfile;
  module.exports.correction=lensCorrection;
  module.exports.signals=lensTaskSignals;
}
