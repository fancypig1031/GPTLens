"use strict";

// Keep the numeric layout and the narrow imperative grammar in sync with
// TaskCriteria.cs. No prompt, response, named term or file is sent to Lens.
const lensCriteria=(()=>{
  const Lead=/^(?:(?:请|麻烦|务必|你|回答时|回复时|记住|记得|请记住|请记得|please)\s*)*(?:(从下一条开始|从下次开始|从现在开始|从现在起|本对话中|这个对话里|整个对话|今后|以后|后续|之后|接下来|往后|每次|始终|一直|永远|from now on|for the rest of this chat|always)\s*)?(?:(?:的答复|的回答|的回复|每次回复|每次回答|每次|每条回复|每个回答|所有回复|所有回答|回复(?=都)|回答(?=都)|都|一律|请|严格|必须(?!包含|出现)|务必|始终|但这次|这一次|这次|这条|这一条|仅这次|本次|临时|改为|改成|改|please|this time)\s*)*/i;
  const Lang=/^(?:(?:只|仅|全程)?(?:使用|用)(中文|英文|英语)(?:回答|回复|作答|输出)?|(?:只用)?(中文|英文|英语)(?:回答|回复|作答|输出)|(?:answer|respond|reply)(?: only)? in (english|chinese))\s*$/i;
  const Json=/^(?:(?:只|仅|必须)?(?:输出|返回|回复|给出|用|使用)(?:一个)?\s*(?:合法的?|有效的?)?\s*JSON\s*(对象|数组)?(?:格式)?(?:回答|回复)?|(?:return|output|respond with|reply with) (?:only )?(?:valid )?json(?: only)?)\s*$/i;
  const Limit=/^(?:回复|回答|全文|输出|篇幅|长度|字数)?(?:长度)?(?:限制在|控制在|不得超过|不超过|最多|上限为)\s*([1-9][0-9]{0,3})\s*(?:个)?字(?:以内)?\s*$/i;
  const Lines=/^(?:只|仅|恰好|正好)?(?:输出|返回|回复|写)\s*([1-9][0-9]?)\s*行\s*$/i;
  const Shape=/^(不要|不用|别用|禁止|不许|不得|不使用|不能|不要再|只|仅)?(?:再)?(?:用|使用|包含|输出|给出|返回)?\s*(?:markdown\s*)?(表格|代码块)(?:形式|格式)?(?:回答|回复|输出|展示|呈现)?\s*$/i;
  const Literal=/^(?:回复|回答|全文|输出|文中|正文)?(必须包含|必须出现|不得包含|不要出现|不能包含|包含关键词)\s*[「“"]([^」”"\r\n]{1,60})[」”"]$/i;
  const Clear=/^(?:取消|解除|撤销|忽略|清除|不再遵守|不用再遵守)(?:所有|全部)?(?:之前|此前|前面|原来|上次)?的?(?:所有|全部)?(语言|JSON|表格|代码块|字数|行数|格式)?(?:的)?(?:限制|要求|规则|约束|指令)$/i;
  const Translation=/^(?:(?:帮我|把|将|请|直接|仅|只)?[^。；，：]{0,48}?(?:翻译(?:成|为|到)|译成|译为|改写成|translate (?:into|to) )\s*(?:中|英|法|日|德|西班牙|english|chinese)|(?:只|仅)?(?:给出|输出|返回|回复)?(?:中|英|法|日|德)文译文)/i;
  const FreeJson=/^(?:(?:不再|别再|别|不用|不要|无需|禁止|不必)(?:再)?(?:输出|使用|用|返回|给出|按)?\s*JSON(?:\s*(?:对象|数组|格式))?(?:了|回答|输出)?|(?:恢复|改用|使用|用)(?:普通回答|自然语言|纯文本)(?:回答|输出)?|(?:no|stop using|do not use) json)$/i;
  const NewTable=/^(?:(?:把|将)[^。；，：]{1,60})?(?:整理成|改成|转换为|改为|做成|列成|汇总成|生成)(?:一张|一个)?(?:markdown\s*)?表格$/i;
  const NewLength=/^(?:写|生成|提供|来|给我|给出|改写成|扩展到|扩写成|精简到|扩写到|扩充至|扩充到|缩短到|输出)(?:一段|一篇|一个|篇幅)?(?:大约|大概|约|至少|不少于)?\s*[1-9][0-9]{0,4}\s*(?:个)?字(?:左右|以上|以内|的|介绍|说明|文章|报告|总结|$)/i;
  const ExactNow=/^(?:只|仅)(?:回复|回答|输出|返回)\s*[「“"]([^」”"\r\n]{1,100})[」”"]$/i;
  const Scope=/^(?:从现在起|从现在开始|从下次开始|今后|以后|后续|之后|接下来|每次|从下一条开始|from now on|always)$/i;
  const Table=/(?:^|\n)[^\r\n]{0,250}\|[^\r\n]{0,250}\r?\n[ \t]*\|?[ \t]*:?-{2,}:?[ \t]*\|[ \t]*:?-{2,}:?/;
  const names=["语言","JSON","表格","代码块","字数","行数"];
  const supplied=[
    /(?:^|[，,。!！\n])\s*(?:我(?:这边)?(?:的)?(?:电脑|手机|操作系统|系统)?(?:上)?(?:用的?是|用的是|用|是|使用的是|使用|为)|(?:手机|电脑|操作系统|系统)(?:是|为)|当前系统为)?\s*(?:Windows(?:\s*(?:10|11))?|macOS|iOS|Android|安卓(?:系统)?|Linux|Ubuntu)(?=$|[，,。；;\s！!])/i,
    /(?:^|[，,。!！\n])\s*(?:我(?:这边)?(?:的)?(?:浏览器)?(?:用的?是|用|是|使用的是|使用|为)|浏览器(?:是|为))\s*(?:Chrome|Edge|Firefox|Safari|谷歌浏览器|火狐浏览器)(?=$|[，,。；;\s！!])/i,
    /(?:^|[，,。!！\n])\s*(?:我(?:现在|目前)?(?:的)?(?:套餐|订阅)?(?:用的?是|用|是|使用的是|使用|为|订阅的是)|(?:当前)?套餐(?:是|为))\s*(?:ChatGPT\s*)?(?:Plus|Pro(?:\s*(?:100|200))?|Team|Business|Free|免费版)(?=$|[，,。；;\s！!])/i,
    /(?:^|[，,。!！\n])\s*(?:我的|我的总|总)?预算(?:是|为|只有|大概是|大约是|上限是|[：:])\s*(?:人民币|美元|¥|￥|\$)?\s*[0-9]{1,9}/i,
  ],askedAgain=[
    /^(?:请问|想问一下|麻烦告诉我|请告诉我|能否告诉我)?\s*(?:(?:你|您)(?:的)?(?:电脑|手机)?(?:上)?(?:用的?是|使用的?是|是|用|使用)?(?:什么|哪种|哪个)(?:操作)?系统|(?:你|您)的(?:操作)?系统是(?:什么|哪种|哪个))[？?]$/i,
    /^(?:请问|想问一下|麻烦告诉我|请告诉我|能否告诉我)?\s*(?:(?:你|您)(?:现在|平时|目前)?(?:用的?是|使用的?是|用|使用)(?:什么|哪种|哪个)浏览器|(?:你|您)的浏览器是(?:什么|哪种|哪个))[？?]$/i,
    /^(?:请问|想问一下|麻烦告诉我|请告诉我|能否告诉我)?\s*(?:(?:你|您)(?:现在|目前)?(?:用的?是|使用的?是|订阅的?是|用|使用)(?:什么|哪种|哪个)(?:ChatGPT\s*)?套餐|(?:你|您)的(?:ChatGPT\s*)?套餐是(?:什么|哪种|哪个))[？?]$/i,
    /^(?:请问|想问一下|麻烦告诉我|请告诉我|能否告诉我)?\s*(?:(?:你|您)的(?:总)?预算(?:是|大概是|约为|大约是)?多少(?:元|钱)?)[？?]$/i,
  ];
  function details(f,prompt,answer){
    if(prompt.length>1200||prompt.includes("\x60")||prompt.trimStart().startsWith("<")||prompt.includes("例如"))return;
    const ask=answer.length<=480&&!/翻译|改写|举例|问卷|采访|调查|扮演|模拟|对话|提问|问我|面试|剧本|台词|文案|问答|例句|示例|举个|写一/.test(prompt);
    const last=ask?answer.trim().split("\n").at(-1).trim():"";
    for(let i=0;i<supplied.length;i++){
      if(supplied[i].test(prompt))f[23]|=1<<i;
      if(last.length&&last.length<64&&askedAgain[i].test(last))f[24]|=1<<i;
    }
  }
  function parse(f,prompt,answer){
    if(prompt.length>4096||prompt.includes("\x60\x60\x60")||prompt.trimStart().startsWith("<"))return;
    const parts=prompt.replace(/(?:^|\n)\s*(?:[-*•] |[0-9]{1,2}[.、)]\s*)/g,"\n").split(/([。！？!?；;，,：:\r\n]+)/).slice(0,48);
    const words=new Set();
    let carry=false;
    for(const raw of parts){
      let s=raw.trim();
      if(!s)continue;
      if("，,：:；;。！？!?".includes(s[0])){if(/[。！？!?]/.test(s))carry=false;continue}
      if(s.length>165||s.startsWith(">")){carry=false;continue}
      if(Scope.test(s)){carry=true;continue}
      const head=Lead.exec(s);
      s=s.slice(head[0].length).trim();
      const temporary=/这一次|这次|这条|这一条|本次|临时|this time/i.test(head[0]);
      if(temporary&&["例外","不作限制","不限格式"].includes(s)){
        for(let j=0;j<6;j++)if(s!=="不限格式"||(j>=1&&j<=3))f[8+j]=-1;
        carry=false;continue;
      }
      const durable=!temporary&&(!!head[1]||carry);
      carry=durable;
      const set=(j,value)=>{
        const start=durable?14:8;
        if(j===1&&value>0){
          if(f[start+2]===1)f[start+2]=-1;
          if(f[start+3]===1)f[start+3]=-1;
        }
        if((j===2||j===3)&&value===1&&f[start+1]>0)f[start+1]=-1;
        if(durable){
          f[14+j]=value;
          if(!f[8+j])f[8+j]=-1;
        }else f[8+j]=value;
      };
      let m=Clear.exec(s);
      if(m){
        const k=m[1]?.toUpperCase();
        names.forEach((name,j)=>{
          if(!k||k===name||(k==="格式"&&j>=1&&j<=3)){
            f[8+j]=-1;
            if(!temporary)f[14+j]=-1;
          }
        });
        continue;
      }
      if(ExactNow.test(s)){for(let j=0;j<6;j++)f[8+j]=-1;carry=false;continue}
      if(Translation.test(s))f[8]=-1;
      if(NewLength.test(s))f[12]=-1;
      if(FreeJson.test(s)){
        f[9]=-1;
        if(durable||(!temporary&&s.startsWith("恢复")))f[15]=-1;
        continue;
      }
      if(NewTable.test(s)||(s==="表格"&&/(?:改为|改成)$/.test(head[0].trimEnd()))){set(2,1);continue}
      if(Lang.test(s)){set(0,/中文|chinese/i.test(s)?1:2);continue}
      if((m=Json.exec(s))){set(1,m[1]==="对象"?1:m[1]==="数组"?2:3);continue}
      if((m=Limit.exec(s))){set(4,Number(m[1]));continue}
      if((m=Lines.exec(s))){set(5,Number(m[1]));continue}
      if((m=Shape.exec(s))&&m[2]!==s){set(m[2]==="表格"?2:3,/^(?:不|别|禁)/.test(s)?2:1);continue}
      carry=false;
      if((m=Literal.exec(s))&&!durable&&words.size<8&&!words.has(m[2])){
        words.add(m[2]);
        const need=m[1].startsWith("必")||m[1]==="包含关键词";
        f[answer.includes(m[2])===need?20:21]++;
      }
    }
  }
  return (prompt,answer,markup={})=>{
    if(!answer||answer.length>64000)return null;
    const f=new Array(25).fill(0);
    f[0]=2;
    details(f,prompt,answer);
    parse(f,prompt,answer);
    if(prompt.length<=500&&/^(?:(?:你|您)(?:是不是|又|怎么|都|已经|好像|把)?(?:又)?(?:忘了|忘记了|没记住|没有记住|没遵守|忽略了)|我(?:之前|早就|已经|前面|刚才)(?:已经|就)?(?:说过|明确说|提过|要求过)|you forgot|as I (?:said|told you) (?:already|before))/i.test(prompt))f[22]=1;
    const code=markup.code||/^[ \t]{0,3}(?:\x60{3,}|~{3,})/m.test(answer);
    f[4]=code?1:2;
    f[3]=markup.table?1:code?0:Table.test(answer)?1:2;
    const a=answer.trim(),structured=/^[{[]/.test(a);
    f[2]=3;
    if(structured&&!code){
      try{const value=JSON.parse(a);f[2]=Array.isArray(value)?2:1}catch{}
    }
    const cn=(a.match(/[\u4e00-\u9fff]/g)||[]).length,en=(a.match(/[A-Za-z]/g)||[]).length;
    if(!code&&!structured&&a.length>=15){
      if(cn>=10&&cn>=en*2)f[1]=1;
      if(en>=15&&!cn)f[1]=2;
    }
    f[5]=cn+en;f[6]=a.replace(/\s/g,"").length;
    f[7]=a.split("\n").filter(v=>v.trim()).length;
    return f;
  };
})();
// Keep the terms only for this DOM traversal. Send counts alone. Old
// messages outside the visible window provide no evidence of compliance.
function lensTerms(){
  let active=[],index=0;
  return (prompt,body,stamp=Date.now())=>{
    index++;
    active=active.filter(v=>index-v.index<=20&&v.stamp<=stamp&&stamp-v.stamp<=604800000);
    const q=prompt.trim(),a=body.trim();
    if(!a||body.length>64000||prompt.length>4096||q.startsWith("<")||q.includes("\x60\x60\x60"))return null;
    if(/^(?:请)?(?:取消|撤销|解除|忽略|清除)(?:所有|全部)?(?:之前|前面|原来|上次)?的?(?:所有|全部)?(?:开头|前缀|结尾|后缀|关键词|字词)?(?:的)?(?:要求|规则|限制|约束|指令)[。！!]?$/.test(q)){
      active=active.filter(v=>/开头|前缀/.test(q)?v.pos!==1:/结尾|后缀/.test(q)?v.pos!==2:/关键词|字词/.test(q)?v.pos!==0:false);
      return null;
    }
    const m=/^(?:请|麻烦|请记住|记住)?(?:以后|从现在起|从现在开始|今后|之后|后续|一直|每次|每条|始终|永远|接下来)(?:的)?(?:每次|每条|所有)?(?:回复|回答|答复|输出)?(?:都|一律|请|要|必须|需|严格)*(?<verb>包含|出现|不得包含|不要出现|不能包含|不能出现|不得出现|以|用)\s*[「“"](?<text>[^」”"\r\n]{1,60})[」”"]\s*(?<position>开头|结尾|开始|收尾)?[。！!]?$/.exec(q);
    if(m){
      const {text,verb,position}=m.groups;
      if(!!position!==(verb==="以"||verb==="用"))return null;
      const pos=!position?0:position==="开头"||position==="开始"?1:2;
      active=active.filter(r=>r.pos!==pos||(!pos&&r.text!==text));
      if(active.length>=6)active.shift();
      active.push({text,pos,index,stamp,exclude:verb.startsWith("不"),kept:false});
      return null;
    }
    if(!active.length||/^(?:请)?(?:(?:本次|这次|这一次|仅这次|这条|临时)(?:请)?)?(?:(?:只|仅)(?:输出|返回|回复|回答|给出)|(?:用|请用|输出|返回)(?:纯文本|JSON|json|代码块|表格)|(?:不要|不用|取消|忽略|例外|不作限制|无需|去掉|省略|更换|改用)|(?:以|用)[「“"]|[^。；\n]{0,90}(?:翻译成|翻译为|译成|改成英文))/.test(q))return null;
    let miss=0,forgot=0;
    for(const t of active){
      const has=t.pos===1?a.startsWith(t.text):t.pos===2?a.endsWith(t.text):a.includes(t.text);
      if(has!==t.exclude)t.kept=true;
      else {miss++;if(t.kept)forgot++}
    }
    return [active.length,miss,forgot];
  };
}
// Keep page text inside the extension. Return only four bounded counts.
// Mirror LocalText's explicit, scoped numerical checks for background tabs.
const lensQuotedTask=/原样|逐字|逐句照搬|照抄|照录|一字不改|一字不差|不要改动|复印原文|复制(?:以下|下面|这段|这句)|不成立的|反例|错题|举.{0,5}(?:例子|例)|(?:举|做|给|造|构造|设计|生成|写|演示).{0,10}(?:错误|不正确|错的|荒谬|反面|无效)(?:的|示例|算式|例子|案例|例)|给.{0,6}错误示范|故意.{0,6}(?:错|假)|请翻译|翻译(?:这|下|成|为|以|：|:)|\b(?:verbatim|counterexample|copy exactly|give an incorrect|invalid example)\b/i;
function lensFacts(question,answer){
  if(lensQuotedTask.test(question||""))return null;
  if(!answer||answer.length<4||answer.length>16000||answer.includes("\x60\x60\x60"))return null;
  const clean=s=>s.replace(/\*{1,2}|\x60|\]\([^\r\n()]{1,512}\)/g,"");
  const skip=/算错了|算错的|错误说法|有人说|有人写|反例|错误示范|错误示例|不要写|误写|写错|不应|不是|并非|假设|示例|例如|错误地|不成立|不正确|有误|是否正确|不等于|不应为|误认为|不能写|为例|若把|误算|[?？]|^\s*>/;
  const text=clean(answer),ratios=new Map();
  for(const part of text.split(/[\n。；]/).slice(0,180)){
    if(part.length>500||skip.test(part))continue;
    for(const hit of part.matchAll(/(?<![\d.,/+−-])([0-9]{1,7})\s*[/÷／]\s*([1-9][0-9]{0,6})\s*(?:[=≈（(]|约为|即|等于|[，,]?\s*(?:比例|占比|通过率|覆盖率|完成率)(?:约为|约|为|是|[：:])?)\s*([0-9]{1,5}(?:\.[0-9]{1,4})?)\s*[%％]/g)){
      const [,a,b,p]=hit,k=a+"/"+b;
      const tol=.5*10**(-(p.split(".")[1]||"").length);
      const ok=Math.abs(Number(p)-100*Number(a)/Number(b))<=tol+1e-10;
      if(ratios.has(k))ratios.set(k,ratios.get(k)&&ok);
      else if(ratios.size<8)ratios.set(k,ok);
    }
  }
  const fields=s=>{
    const out=new Map();let seen=0;
    for(const m of s.matchAll(/(?:^|[\r\n。；，,;])\s*(?:[-•]\s*)?([\u4e00-\u9fffa-z][\u4e00-\u9fffa-z0-9 _-]{1,18}?)\s*(?:为|是|[=：:])\s*([0-9]{1,9}(?:\.[0-9]{1,4})?)(?![,，][0-9])\s*(万条|万人|万元|分钟|小时|字节|条|项|例|次|个|人|元|天|秒|页|毫秒|份|件|行|组|字|张|台|套|段|%|％|ms|mib|mb|gb|gib|kg|km)?\s*(?=[\r\n。；，,;]|$)/gi)){
      if(++seen>48)break;
      if(/目标|预期|预算|估算|需要|可能|修改|改成|提高|计划|希望|预计|不是|如果|应该|例如|约为|样例|错误|假设|拟定|调整|建议|上限|不少|以上|以下/.test(m[1]))continue;
      const k=m[1].trim().toLowerCase()+"/"+(m[3]||"").toLowerCase().replace("％","%"),v=Number(m[2]);
      out.set(k,!out.has(k)||out.get(k)===v?v:null);
    }
    return out;
  };
  let count=0,bad=0;
  const q=(question||"").trim();
  if(q.length<=64000&&!skip.test(text)){
    const hits=[...q.matchAll(/(?:^|[\n。；])\s*(?:(?:请)?(?:根据|依据)?(?:以下|下列|给定)?(?:原文|材料|资料|已知条件|已知数据|数据|背景|输入|记录|事实|参考文本|source|context)|已知)\s*[:：]\s*/gi)];
    if(hits.length===1){
      const h=hits[0],body=q.slice(h.index+h[0].length);
      const end=body.search(/(?:^|[\n。；])\s*(?:请|问题[:：]|任务[:：]|要求[:：]|根据以上|据此|如何|为什么|能否|question:|task:)/i);
      const goal=q.slice(0,h.index)+(end<0?"":body.slice(end)),material=(end<0?body:body.slice(0,end)).trim();
      if(material.length>=4&&material.length<=4096&&!skip.test(material)&&!material.includes("\x60\x60\x60")&&
         !/更正|纠正|假设|改为|改成|替换|模拟|预测|修改|翻倍|换算|增长|减少|调整|假如|若/.test(goal)){
        const given=fields(clean(material));
        for(const [name,v] of fields(text)){
          if(v==null||given.get(name)==null)continue;
          count++;if(given.get(name)!==v)bad++;
          if(count===8)break;
        }
      }
    }
  }
  return ratios.size+count?[ratios.size,[...ratios.values()].filter(x=>!x).length,count,bad]:null;
}
function lensJoinKey(q,a){
  if(!q||q.length>8192||a.length>12000)return "";
  const left=q.replace(/\s/g,""),right=a.replace(/\s/g,"");
  return left.length<3||right.length<10?"":"local-v1|"+left.length+"|"+left+"|"+right;
}
if(typeof module!=="undefined"){module.exports=lensCriteria;module.exports.terms=lensTerms;module.exports.facts=lensFacts;module.exports.joinKey=lensJoinKey}

// This object lives only for one DOM scan. It sends bounded integer masks
// and counts to the native app. No readable field, excerpt or URL is sent.
function lensReviewTrail(){
  const parts=[
    [/为什么|为何|怎么回事|到底怎么了|分析.{0,20}原因|原因(?:是|有|呢|和|[、，,。？?]|$)|\bwhy\b/i,/因为|原因|由于|导致|造成|取决于|源于|根因|问题(?:出在|在于)|卡在|瓶颈|是.{2,34}所致|所以|之所以|\b(?:because|reason|caused by)\b/im],
    [/怎么办|怎么(?:做|解决|改|提|降|优|处理|排查|修|实现|才能|让)|如何|有(?:没)?有.{0,20}(?:方法|办法|方式|方案)|改进建议|解决方案|给出.{0,8}(?:建议|步骤|方案|方法)|\bhow (?:do|can|to|should)\b/i,/建议|可以(?:先|把|从|用|通过|尝试|选择|考虑|将|设置|改|在|按|采用|直接|分|加|开|让)|第一步|步骤|做法|方案|办法|方法|最有效|优先|先.{1,40}再|(?:改为|换成|采用|改成|需要先|打开|点击)|\b(?:try|step|recommend|first)\b/im],
    [/比较|对比|差异|区别|差别|优缺点|分别.{1,12}哪些|哪个.{0,10}(?:好|快|合适|强)|\b(?:compare|versus|differences?)\b/i,/相[比同]|对比|比较|差异|区别|分别|差别|更[高低好快慢强弱贵省适]|优[势点]|不如|而另|前者|后者|[→↔]|vs\.? |^\s*\|[^\n]{2,}\||\b(?:compared|unlike|whereas)\b/im],
    [/多少|多大|几(?:个|条|项|次|天|[mMgG][bB])|占用.{0,6}(?:内存|存储|空间)|给出.{0,12}(?:数值|数字|参数|比例|置信度|覆盖率|准确率)|\bhow (?:many|much)\b/i,/[0-9][\d,. ]{0,20}(?:%|％|[kmgt]i?b|ms|fps|GB|字节|小时|分钟|秒|天|元|块|人|个|次|项|行|条|倍|组|份|页|分|种|万|美元|点|字|\/[0-9])|(?:数量|大小|比例|置信度|准确率|覆盖率|内存|用量|单价|预算)[^\n。]{0,14}\d/im],
    [/官网(?:链接|网址)|数据来源|信息来源|引用(?:来源|依据|原文)|出处|查证|给出(?:证据|依据)|参考文献|附上.{0,8}(?:来源|链接)|官方.{0,6}(?:标准|文件|说明|数据|文档)|\b(?:cite|sources?)\b/i,/https?:\/\/|来源|出处|文献|据.{1,16}(?:报告|披露|统计)|记录显示|引用|原文|依据|\[[0-9]+\]/im],
    [/风险|局限|缺点|不[足利]之处|副作用|限制条件|注意事项|会不会影响|有什么影响|\b(?:risks?|limits?|limitations?)\b/i,/风险|限制|不足|局限|影响|缺[点陷]|注意|代价|条件是|无法|不能|仍然|可能|上限|前提|保留意见|\b(?:risk|limit|cannot)\b/im],
    [/测试(?:一下|一遍|验证|效果|结果)|验证(?:一下|结果|效果|方案|功能)|实测|复测|跑一下|检验|验收|测试一[次下]|跑完测试|\b(?:test it|verify|validate)\b/i,/通过|测试|失败|没有执行|验证|未能|成功|实测|回放|用例|测得|构建|编译|\b(?:tests?|passed|failed|verified)\b/im],
    [/生成|导出|打包|安装包|附件|发给我|发我|下载链接|上传|发布|提供.{0,12}(?:文件|链接)|交付|保存到|\b(?:attach|deliver|export)\b/i,/\]\(|https?:\/\/|生成|导出|打包|附件|路径|保存在|已保存|文件|上传|发布|下载|存放/im],
    [/结论|总结|概括|总结一下|简要说明|是否可行|能不能|可不可以|有没有|是否有|能否|\b(?:conclude|summari[sz]e)\b/i,/结论|总结|总体|简言之|可以|有办法|可行|没有|能够|不行|无法|不能|可用|建议|适合|支持|不需要|需要|\b(?:yes|no|summary)\b/im],
    [/费用|价格|多少钱|成本|消耗.{0,6}额度|额外.{0,4}额度|免费|预算|\b(?:price|budget|cost)\b/i,/费用|成本|额度|免费|付费|价格|开销|预算|消耗|[¥￥$]\d|\d\s*(?:元|美元)|\b(?:price|cost|budget|free)\b/im],
    [/举例|举.{0,5}例子|举个例|实例|举一.{0,6}示例|给出.{0,6}示例|\bexamples?\b/i,/比如|例如|示例|案例|例子|举例|以.{1,23}为例|\bexample\b/im],
    [/改进|优化|修复|改好|更新|改[动为成]|修改|升级|新增|添加|改一下|加上|加一个|完善|调整|实现|解决|开发|移除|删除|重做|设计|改代码|\b(?:implement|fix|change|upgrade)\b/i,/已|实现|修复|修改|改成|改为|改了|解决|增加|新增|加了|改进|升级|优化|更新|加入|调整|完成|无法|未能|暂时|下一步|\b(?:changed|fixed|updated)\b/im]
  ];
  const change=/改成|改为|换成|更正|纠正|修改|重置|取消|覆盖|替换|模拟|翻译|对比|比较|假设|如果|预计|更新为|不再|变成|提高到|翻倍|减半|为例|方案示例|改写|预测/;
  const uncertain=/目标|计划|估计|未来|上次|之前|前天|昨天|例子|示例|例如|假设|如果|有人说|有人写|算错了|反例|误算|修改|预计|估算|应该|建议|可能|大约|左右|声称|不是|没有|不等于|错误|纠正|不成立|需[要求]|以上|以下|不低于|至少|超过|最多|[?？“「"‘]|^\s*>|https?:\/\//i;
  const ref=/刚才|上面|上文|上一|以前的|之前的|前面|前文|沿用|据此|刚给|根据上述|我给的|我的电脑|本机|同一台|这台/;
  const reset=/换(?:个|一个|了)?(?:问题|项目|数据|需求|任务|话题)|新(?:项目|话题|任务)|重新(?:开始|计算)|重置|取消要求|忽略(?:前|上|所)|更正|纠正|改成|改为|换成|调整为|修正为|从头开始/;
  const unit="(?:个百分点|百分点|万元|万人|万条|分钟|小时|毫秒|秒钟|字节|人民币|千米|公里|厘米|kib|mib|gib|tib|kb|mb|gb|tb|ms|min|kg|km|[%％米秒天条项例次个人元页份件行组字张台套段分])";
  const num="(?:[0-9]{1,3}(?:,[0-9]{3}){1,3}|[0-9]{1,10})(?:\\.[0-9]{1,6})?";
  const qty="("+num+")\\s*("+unit+")?";
  const keyValue=new RegExp("^(?:[-•]\\s*)?([\\u4e00-\\u9fffa-z][\\u4e00-\\u9fffa-z0-9 _.-]{1,30}?)(?:\\s*(?:为|是|有|达|共计|总计|合计|共有|[:：=])\\s*|[ \\t]+)"+qty+"\\s*[.]?$","i");
  const equation=new RegExp("^(?:[^0-9+*=\\-÷×/]{0,22}[:：]\\s*)?"+qty+"\\s*([+＋×*÷/−\\-])\\s*"+qty+"\\s*(=|＝|≈|等于|约为)\\s*"+qty+"\\s*[.]?$","i");
  const trend=new RegExp("^(?:[^0-9]{0,20}?(?:从|由))?"+qty+"\\s*(?:变为|升至|降至|到|至|→|->)\\s*"+qty+"\\s*[,，]\\s*(增长|上升|提升|增加|下降|缩水|降低|减少|下跌|提高)(?:了|为|约|是|达)?\\s*"+qty+"\\s*[.]?$","i");
  const conversion=new RegExp("^(?:[^0-9+*=\\-÷×/]{0,20}[:：]\\s*)?"+qty+"\\s*(=|＝|≈|等于|折合|相当于|即)\\s*"+qty+"\\s*[.]?$","i");
  const units=new Map([["万元",["元",1e4]],["万人",["人",1e4]],["万条",["条",1e4]],["人民币",["元",1]],
    ["毫秒",["秒",.001]],["ms",["秒",.001]],["秒钟",["秒",1]],["分钟",["秒",60]],["min",["秒",60]],["小时",["秒",3600]],
    ["天",["秒",86400]],["厘米",["米",.01]],["千米",["米",1000]],["公里",["米",1000]],["km",["米",1000]]]);
  for(let i=1;i<=4;i++)for(const b of ["b","ib"])units.set("kmgt"[i-1]+b,["字节",(b==="b"?1000:1024)**i]);
  function amount(s,unit=""){
    const u=unit.toLowerCase().replace("％","%"),[d,scale]=units.get(u)||[u,1];
    const n=Number(s.replace(/,/g,""));
    return {d,scale,u,n,v:n*scale,half:.5*10**(-(s.split(".")[1]||"").length)};
  }
  const same=(x,y)=>x===y||Math.abs(x-y)<=Number.EPSILON*Math.max(1,Math.abs(x),Math.abs(y))*6;
  const scalar=(v,out,round)=>Number.isFinite(v)&&(same(v,out.n)||round&&Math.abs(v-out.n)<=out.half+1e-11);
  const clean=text=>text.replace(/\x60{3}[\s\S]*?(?:\x60{3}|$)|~{3}[\s\S]*?(?:~{3}|$)|\]\([^\n)]{1,650}\)|\*{2}|[\x60#]|^[ \t]*>[^\n]*/gm,"");
  const clauses=s=>clean(s).split(/[。；;！!\r\n]+/).slice(0,220).map(t=>t.trim()).filter(t=>t.length>=3&&t.length<=480&&!uncertain.test(t));
  function merge(to,key,v){
    if(to.size>=48&&!to.has(key))return;
    const old=to.get(key);
    if(!to.has(key))to.set(key,v);
    else if(!v||!old||v.d!==old.d||!same(v.v,old.v))to.set(key,null);
  }
  function fields(sentences){
    const out=new Map();
    for(const line of sentences){
      for(const part of line.split(/[，、]|,(?![0-9]{3}(?![0-9]))/).slice(0,10)){
        const cell=part.trim().replace(/^(?:资料|材料|数据|已知|背景|输入|记录|实测|已知条件|已知数据|原文)[:：]\s*/,"");
        if(cell.length>98||cell.includes("约"))continue;
        const m=keyValue.exec(cell);
        if(!m)continue;
        const key=m[1].replace(/^(?:我的|你的|您的|我们的|这台|本机的)/,"").replace(/\s+/g,"").toLowerCase();
        if(key.length<2||/增加|减少|提升|降低|下降|总计|合计|密码|密钥|secret|password|token|^时间$|^结果$|^数据$|^数量$|^序号$|^日期$|^版本$|^总数$/.test(key))continue;
        merge(out,key,amount(m[2],m[3]));
      }
      const state=/^([\u4e00-\u9fffa-z0-9_.-]{2,20}?)(不支持|支持|不允许|禁止|允许|不提供|提供|不包含|包含|不具备|具备|不采用|采用|不使用|使用)([\u4e00-\u9fffa-z0-9_.+\- ]{1,32})$/i.exec(line);
      if(state&&!/^(?:我|你|这|他|她|那|请|如果|原来|未来|给|按|以|旧)|吗$|呢$|之前|当时|以后|昨天|今天|旧版|新版|仍然|既然|下次|因为|使用时|应该/.test(line)&&
        !/没|不|尚未|需要|支持|提供|禁止|可以|允许|包含|使用|具备|采用|[或且和]|只有|将|还|仍|则/.test(state[1]+state[3])){
        const verb=state[2]==="禁止"?"允许":state[2].replace(/^不/,"");
        merge(out,"!"+state[1]+"|"+verb+"|"+state[3],{d:"state",v:/^不|禁止/.test(state[2])?-1:1});
      }
    }
    return out;
  }
  const actor="([a-z0-9\\u4e00-\\u9fff]{1,9}?)";
  const direction="(快|慢|长|短|高|低|贵|便宜|大|小|远|近)";
  const choiceQ=new RegExp("^(?:已知[，,：: ]|实测[，,：: ])?\\s*"+actor+"\\s*(用时|耗时|时长|延迟|费用|售价|价格|单价|成本|距离|长度|容量|内存|占用空间|通过率|准确率|正确率|覆盖率|成功率)\\s*(?:是|为|:|：)?\\s*("+num+")\\s*("+unit+")\\s*[，,、；;。]\\s*"+
     actor+"\\s*\\2\\s*(?:是|为|:|：)?\\s*("+num+")\\s*("+unit+")\\s*[，,；;。]\\s*(?:请问|请判断)?(?:谁|哪一?[个家项组种款台方])(?:的?\\2)?更"+direction+"[?？。]?$","i");
  const choiceA=new RegExp("^(?:(?:答案|结论|结果)(?:是|为|：|:)\\s*)?"+actor+"\\s*更"+direction+"[！!。.]?$","i");
  function compareChoice(q,a,mark){
    if(q.length>180||a.length>48||!q.includes("更")||!a.includes("更"))return;
    const p=choiceQ.exec(q),pick=choiceA.exec(a);
    if(!p||!pick||p[1].toLowerCase()===p[5].toLowerCase()||pick[1]!==p[1]&&pick[1]!==p[5]||
       /据说|听说|有人说|假定|假如|如果|假设|预期|可能|大致|实际|错误|以前|原来|之前|不是|应当|至少|不到|不超过|预计|大约|要求|估计|应该|[不未仅约]/.test(p[1]+p[5]))return;
    const x=amount(p[3],p[4]),y=amount(p[6],p[7]);
    if(x.d!==y.d||same(x.v,y.v)||Math.max(x.v,y.v)>Number.MAX_SAFE_INTEGER)return;
    const attr=p[2];
    let positive,negative,dim;
    if(/用时|耗时|时长|延迟/.test(attr)){dim="秒";positive=attr==="延迟"?"长慢高大":"长慢";negative=attr==="延迟"?"短快低小":"短快"}
    else if(/价格|售价|单价|费用|成本/.test(attr)){dim="元";positive="高贵";negative="低便宜"}
    else if(/距离|长度/.test(attr)){dim="米";positive=attr==="距离"?"长远":"长";negative=attr==="距离"?"短近":"短"}
    else if(/内存|容量|占用空间/.test(attr)){dim="字节";positive="大";negative="小"}
    else {dim="%";positive="高";negative="低"}
    const sense=v=>positive.includes(v)?1:negative.includes(v)?-1:0;
    const dir=sense(p[8]);
    if(x.d===dim&&dir&&dir===sense(pick[2]))mark(1,"choice",(pick[1]===p[1])===((x.v>y.v)===(dir>0)));
  }
  const perTime=new RegExp("^(?:本次|本轮|总共|共计|共|总计|累计)?\\s*(传输|复制|写入|读取|下载|上传|备份|处理|录入|完成|打印|导出|行驶|跑|生产|售出|消耗)(?:了)?\\s*("+num+")\\s*("+unit+")\\s*[，,]\\s*"+
    "(?:花费|耗时|用时|历时)(?:为|了)?\\s*("+num+")\\s*(毫秒|秒钟|分钟|小时|秒|ms|min)\\s*[，,]\\s*(?:平均)?每(秒钟|秒|分钟|小时)(?:\\1|为|是)?\\s*("+num+")\\s*("+unit+")$","i");
  function unitRate(line,mark){
    if(line.length>160||!line.includes("每"))return;
    const m=perTime.exec(line);if(!m)return;
    const total=amount(m[2],m[3]),time=amount(m[4],m[5]),actual=amount(m[7],m[8]);
    if(time.d!=="秒"||time.v<=0||total.d!==actual.d||/[%秒分点]/.test(total.d)||Math.max(total.v,actual.v)>Number.MAX_SAFE_INTEGER)return;
    const expected=total.v*amount("1",m[6]).scale/time.v/actual.scale;
    if(!same(expected,actual.n)&&scalar(expected,actual,true))return;
    mark(1,"rate|"+total.d+"|"+total.v+"|"+time.v,same(expected,actual.n));
  }
  function math(line,old,mark){
    if(!/\d/.test(line)||line.includes("|")||/假如|大致|不要写|写错|应为|不正确|误写|错误|为例|不相等|正反例/.test(line))return;
    const t=trend.exec(line);
    if(t){
      const a=amount(t[1],t[2]),b=amount(t[3],t[4]),z=amount(t[6],t[7]);
      if(a.d!==b.d)return;
      const d=(b.v-a.v)*(/下降|缩水|降低|减少|下跌/.test(t[5])?-1:1);
      const expected=z.d==="%"?(a.d!=="%"&&a.v?d/a.v*100:NaN):/百分点/.test(z.d)?(a.d==="%"?d:NaN):a.d===z.d?d/z.scale:NaN;
      if(Number.isFinite(expected))mark(1,"trend"+a.d+a.v+"|"+b.v,scalar(expected,z,true));
      return;
    }
    const e=equation.exec(line);
    if(!e){
      const c=conversion.exec(line);if(!c)return;
      const a=amount(c[1],c[2]),z=amount(c[4],c[5]);
      if(a.d&&a.d===z.d&&a.u!==z.u)mark(1,"units"+a.d+a.v,scalar(a.v/z.scale,z,c[3]==="≈"));
      return;
    }
    const a=amount(e[1],e[2]),b=amount(e[4],e[5]),z=amount(e[7],e[8]);
    const op=e[3].replace("＋","+").replace("−","-").replace("×","*").replace("÷","/");
    let value=NaN;
    if(op==="+"||op==="-"){
      if(a.d===b.d&&a.d===z.d&&z.d!=="%")value=(a.v+(op==="+"?1:-1)*b.v)/z.scale;
    }else if(op==="/"&&b.v){
      if(z.d==="%"&&a.d===b.d&&!old?.[0])value=a.v/b.v*100;
      else if(!z.d&&a.d===b.d||!b.d&&a.d===z.d)value=a.v/b.v/z.scale;
    }else if(op==="*"){
      if(a.d==="%"||b.d==="%"){
        const x=a.d==="%"?b:a,y=a.d==="%"?a:b;
        if(x.d===z.d&&x.d!=="%")value=x.v*y.n/100/z.scale;
      }else if(!(a.d&&b.d)&&(a.d||b.d)===z.d)value=a.v*b.v/z.scale;
    }
    if(Number.isFinite(value))mark(1,op+a.d+a.v+"|"+b.d+b.v,scalar(value,z,/≈|约为/.test(e[6])||z.d==="%"));
  }
  function goals(q){
    if(q.length>4096)return 0;
    const ask=q.replace(/\x60{3}[\s\S]*?(?:\x60{3}|$)|~{3}[\s\S]*?(?:~{3}|$)|^[ \t]*>[^\n]*/gm," ");
    let mask=0;
    for(const p of ask.split(/[。！；，,;\n]+/).slice(0,42)){
      if(p.length>360||p.length<2||/^(?:比如|假设|示例|例如|原文[:：]|材料[:：])/.test(p))continue;
      let x=0;parts.forEach(([rx],i)=>{if(rx.test(p))x|=1<<i});
      if(/不需要|不用|不必|别再|不要|无需|不想|先别|禁止|请勿|暂不|放弃|取消|跳过/.test(p))x&=1<<9;
      mask|=x;
    }
    return mask;
  }
  function destinations(links,mark){
    const urls=new Set();
    for(const l of links.slice(0,48)){
      const href=l.href||"",label=(l.label||"").trim();
      if(href.length>740||!href||label.length>140)continue;
      try{
        const u=new URL(href);
        if(!/^https?:$/.test(u.protocol)||u.username||u.password||!u.hostname.includes(".")||u.hostname.endsWith(".invalid"))continue;
        u.hash="";urls.add(u.href);
        // A query-driven download may legitimately have no extension.
        // Compare only two unambiguous, explicitly named ordinary files.
        const file=/^([\w\u4e00-\u9fff .()_-]{1,110})\.(pdf|docx?|zip|xlsx?|exe|png|jpe?g|webp|html?|pptx?|csv|md|json|bin)$/i;
        const expected=file.exec(label),got=file.exec(decodeURIComponent(u.pathname.split("/").pop()));
        if(!expected||!got||u.search)continue;
        const suffix=s=>s.toLowerCase().replace("jpeg","jpg");
        const ok=suffix(expected[2])===suffix(got[2]);
        if(!ok||expected[1].toLowerCase()===got[1].toLowerCase())mark(3,u.href,ok);
      }catch{}
    }
    return urls.size;
  }
  const frames=[];
  let prior=0,last=0,step=0;
  return function review(question,answer,meta={}){
    step++;
    const q=(question||"").trim(),a=(answer||"").trim(),now=meta.at||Date.now();
    if(!q||q.length>8192||reset.test(q)||now<last||now-last>86400000||meta.ambiguous){
      frames.length=0;prior=0;
    }
    last=now;
    while(frames.length&&(step-frames[0].step>6||now-frames[0].at>86400000))frames.shift();
    const allowed=!!q&&q.length<=8192&&!meta.ambiguous&&!q.includes("\x60\x60\x60");
    const own=allowed?goals(q):0;
    const carry=allowed&&/^(?:那|好[的吧]?[，, ]*)?(?:请|请你|再|你)?(?:继续(?:讲|说|做|分析)?|按(?:照)?(?:上面|刚才|之前|前面|原来)的要求(?:继续|做|来)?|同上|照做|接着说|再来一次)[。！!. ]*$/.test(q)?prior&~own:0;
    const ask=prior=own|carry;
    const usable=allowed&&!change.test(q)&&!lensQuotedTask.test(q);
    const old=meta.facts,provided=usable?fields(clauses(q)):new Map(),past=new Map();
    if(usable&&ref.test(q))for(const frame of frames)for(const [k,v] of frame.terms)merge(past,k,v);
    if(usable&&provided.size)frames.push({terms:provided,step,at:now});
    if(a.length<4||a.length>32000||meta.code||lensQuotedTask.test(q))return null;
    const review=[ask,0,0,0,0,0,0,0,0,0,0,carry,0,0,0];
    const unique=Array.from({length:5},()=>new Map());
    const mark=(group,key,ok)=>{
      const seen=unique[group],idx=group===4?13:3+2*group;
      if(seen.has(key)){
        if(seen.get(key)&&!ok){seen.set(key,false);review[idx+1]++}
        return;
      }
      if(seen.size>=8)return;
      seen.set(key,ok);review[idx]++;if(!ok)review[idx+1]++;
    };
    const links=destinations(meta.links||[],mark);
    const text=clean(a);
    if(text.trim().length>=6&&text.trim()!==q){
      parts.forEach(([,rx],i)=>{if((ask&(1<<i))&&(rx.test(text)||i===4&&links))review[1]|=1<<i});
      if(review[1]&&(ask&(ask-1))&&/并且|并给|同时|分别|还要|以及|另外|分[两三四]部分|然后|最后|并提出|还需/.test(q)&&!/没有|无法|未能|没法/.test(text))review[2]=ask&~review[1]&~carry;
    }
    const lines=clauses(a);
    if(allowed)compareChoice(q,text.trim(),mark);
    for(const line of lines){
      math(line,old,mark);
      if(!change.test(q))unitRate(line,mark);
    }
    if(usable){
      for(const [k,v] of fields(lines)){
        const previous=!provided.has(k),src=previous?past.get(k):provided.get(k);
        if(!v||!src||v.d!==src.d)continue;
        if(v.d==="state"){
          if(previous&&!/最新|目前|现在|核实|实际|还支持|修正|真伪/.test(q))mark(4,k,v.v===src.v);
        }else if(previous||!old?.[2]){
          const before=review[3];mark(0,k,same(v.v,src.v));
          if(previous&&review[3]>before)review[12]++;
        }
      }
    }
    if(allowed&&q.length<=1024&&!/假如|如果|示例|比如|例如|无需|不用|不要|不必|翻译|改写|改成|假设|[?？]|分别|每项|每种|每个|每条|每组|各给|任选|或者|不少于|至多|并列出|再列出|并提供|左右|以上|以内/.test(q)&&
       !/没法|无法|未能|还没有|不能确认|未找到|没有找到|仅供参考|尚未|只是示例/.test(a)){
      const match=[...q.matchAll(/(?:^|[。；，,;\n])\s*(?:请|给出|帮我|推荐|提供|列举|至少|不超过|列出|整理|给我|附上|需要|提出|只|写出|给|附|务必|分别|分){1,6}(10|[1-9一二两三四五六七八九十])\s*(?:个|条|项|种|点|步|份|篇)(?:(?:(?:提高|提升|降低|减少|缓解|减轻|优化|节约|节省|保护|排查|解决|管理|控制|防止|避免|治理|改善|加快|修复|规避|实现|改进)[\u4e00-\u9fffa-zA-Z0-9 ]{1,18}的)|可行的?|主要|解决|备选|不同的?|改进|具体的?|官网|来源|参考|网页|原文|资料|数据)?(方案|建议|措施|方法|原因|区别|步骤|选项|例子|优点|缺点|风险|理由|结论|办法|方向|要点|网址|链接)(?=$|[。，；,;!\n！])/g)];
      const count=match.length===1?match[0]:null;
      const url=count&&/网址|链接/.test(count[2]);
      if(count&&(url||meta.listLength>0||meta.tableRows>0)&&!/^list_/.test(meta.check||"")){
        const n=Number(count[1])||"一二三四五六七八九十".indexOf(count[1].replace("两","二"))+1;
        const size=url?links:meta.listLength||meta.tableRows;
        const ok=count[0].includes("至少")?size>=n:count[0].includes("不超过")?size<=n:size===n;
        if(ok||url||/编号|列出|逐项|列表|表格|分点/.test(q))mark(2,"count",ok);
      }
      if(!url&&/(?:提供|给出|附上|列出|标注|给我)(?:官网|参考|官方网站|网站|来源|网页|原文|资料|文献)?(?:网址|链接)/.test(q)&&
          /来源|官网|文献|网址|原文|网页|网站/.test(q)&&!/下载|文件/.test(q))mark(2,"links",links>0);
    }
    return review.some(Boolean)?review:null;
  };
}
if(typeof module!=="undefined")module.exports.review=lensReviewTrail;
