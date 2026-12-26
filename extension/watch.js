"use strict";
(()=>{
  let timer, busy=false, next=false, lastHealth=0, enabled=false;
  const observed=new Map(),sent=new Map(),firstSeen=new Map();
  const messages=new Map(),completed=new Map(),posted=new Map();
  const bounded=(map,n)=>{while(map.size>n)map.delete(map.keys().next().value)};
  const cached=new WeakMap();
  const model=s=>/^(?:gpt[- ]?\d|chatgpt[- ]?\d|o\d|codex(?:$|[- ])|auto$)[a-zA-Z0-9 ._()\-]{0,65}$/i.test(s?.trim())?s.trim():"";
  const hash=async s=>Array.from(new Uint8Array(await crypto.subtle.digest("SHA-256",new TextEncoder().encode(s))).slice(0,12),v=>v.toString(16).padStart(2,"0")).join("");
  const send=async payload=>{
    try{return await chrome.runtime.sendMessage(payload)}catch{return {ok:false}}
  };
  window.addEventListener("message",e=>{
    if(e.source!==window||e.origin!==location.origin||e.data?.kind!=="GPTLens.reply.v3")return;
    const meta=e.data.value;
    if(typeof meta?.id!=="string"||!/^[\w-]{6,128}$/.test(meta.id))return;
    const clean={...messages.get(meta.id)};
    for(const key of ["actual_model","model_id","model_slug","model","requested_model","requested_model_slug","routed_from_model","routed_to_model"]){
      if(typeof meta[key]==="string"&&model(meta[key])&&!/^auto$/i.test(meta[key].trim()))clean[key]=model(meta[key]);
    }
    if(meta.is_fallback===true)clean.is_fallback=true;
    if(Object.keys(clean).length===0)return;
    const same=JSON.stringify(messages.get(meta.id))===JSON.stringify(clean);
    if(!same){
      messages.delete(meta.id);messages.set(meta.id,clean);
      while(messages.size>250){
        const first=messages.keys().next().value;
        messages.delete(first);completed.delete(first);posted.delete(first);
      }
    }
    if(meta.completed===true&&!completed.has(meta.id))completed.set(meta.id,location.pathname);
    else if(same)return;
    schedule(120);
  });
  function content(el){
    if(cached.has(el))return cached.get(el);
    const node=el.querySelector(".markdown")||el;
    if(node.textContent.length>64000){
      const preview=node.textContent.slice(0,64001);cached.set(el,preview);return preview;
    }
    const clone=node.cloneNode(true);
    clone.querySelectorAll('button,svg,[aria-hidden="true"],.sr-only').forEach(e=>e.remove());
    clone.querySelectorAll("br,p,li,div").forEach(e=>e.append("\n"));
    const text=clone.textContent.trim();
    cached.set(el,text);return text;
  }
  function annotation(el){
    const turn=el.closest('article,[data-testid^="conversation-turn-"],[data-turn="assistant"]');
    if(!turn)return "";
    for(const b of turn.querySelectorAll("button,[role=button],[data-testid*=model],footer span")){
      if(b.closest(".markdown,pre,code"))continue;
      for(const s of [b.getAttribute("aria-label"),b.getAttribute("title"),b.textContent]){
        if(!s||s.length>115)continue;
        const m=s.trim().match(/^(?:(?:Used|Model used|Answered (?:by|with)|Generated (?:by|with))[\s:：]+|(?:本次(?:回答|回复|回覆)?|此(?:回答|回复|回覆))?(?:已?使用了?|由)[\s:：]*)(.{2,70}?)(?:\s*(?:回答|回复|回覆|生成))?[。.]?$/i);
        if(m&&model(m[1]))return model(m[1]);
      }
    }
    return "";
  }
  function messageNode(el){
    if(el.dataset.messageId)return el;
    // Certain layouts split the role and message ID across wrapper nodes.
    // A wrapper shared by multiple authors is never safe to join.
    const parent=el.closest("[data-message-id]");
    if(parent&&parent.querySelectorAll("[data-message-author-role]").length===1)return parent;
    const nested=el.querySelectorAll?.("[data-message-id]");
    if(nested?.length===1&&!nested[0].closest(".markdown,pre,code"))return nested[0];
    return el;
  }
  const pageModel=el=>model(el.dataset.messageModelSlug)||model(el.dataset.modelSlug)||model(el.dataset.modelId)||model(el.dataset.messageModelId);
  async function flush(){
    // Forward only explicit terminal stream messages, never history nodes or
    // partial generations. Reuse the same digest for the later DOM inspection.
    for(const [raw,path] of completed){
      const metadata=messages.get(raw);
      if(!metadata||!(metadata.actual_model||metadata.model_id||metadata.model_slug||metadata.model||
          metadata.routed_to_model||metadata.routed_from_model||metadata.is_fallback))continue;
      const version=JSON.stringify(metadata);
      if(posted.get(raw)===version)continue;
      const id=await hash(raw),thread=await hash(path==="/"?"/pending/"+raw:path);
      const result=await send({kind:"reply",id,thread,metadata,check:"metadata"});
      if(!result?.ok||result.paused){enabled=false;return}
      posted.set(raw,version);
    }
  }
  async function scan(){
    if(busy){next=true;return}
    busy=true;
    try{
      const now=Date.now();
      if(!lastHealth||now-lastHealth>(enabled?10000:3500)){
        lastHealth=now;
        const health=await send({kind:"ping"});
        const ready=health?.ok&&!health.paused;
        if(ready&&!enabled){posted.clear();observed.clear();sent.clear()}
        enabled=ready;
      }
      if(!enabled)return;
      if(completed.size)await flush();
      if(!enabled)return;
      const main=document.querySelector("main")||document;
      const nodes=Array.from(main.querySelectorAll("[data-message-author-role]")).slice(-42);
      const termsFor=lensTerms(),reviewFor=lensReviewTrail();
      const last=nodes.filter(e=>e.dataset.messageAuthorRole==="assistant").at(-1);
      const generating=!!document.querySelector('[data-testid="stop-button"],button[aria-label="Stop generating"],button[aria-label="停止生成"]');
      const thread=await hash(location.pathname);
      const picker=main.querySelector('[data-testid="model-switcher-dropdown-button"]')||document.querySelector('header [data-testid="model-switcher-dropdown-button"]');
      const selected=model(picker?.textContent?.trim().replace(/^ChatGPT\s+(?=GPT|o\d)/i,""));
      let question="",settle=false;
      for(const el of nodes){
        if(el.closest('[aria-hidden="true"]'))continue;
        if(el.dataset.messageAuthorRole==="user"){question=content(el);continue}
        if(el.dataset.messageAuthorRole!=="assistant")continue;
        if(el===last&&(generating||el.querySelector(".result-streaming,.streaming-animation")))continue;
        const answer=content(el);if(!answer)continue;
        const record=messageNode(el),rawId=record.dataset.messageId;
        const id=await hash(rawId||thread+question+answer);
        const used=annotation(el);
        const slug=pageModel(el)||pageModel(record);
        const metadata=messages.get(rawId);
        const fresh=!!rawId&&location.pathname!=="/"&&completed.get(rawId)===location.pathname;
        const table=!!el.querySelector(".markdown table"),code=!!el.querySelector(".markdown pre");
        const markdown=el.querySelector(".markdown");
        const only=markdown?.children?.length===1?markdown.firstElementChild:null;
        const listLength=!code&&!table&&only&&/^(?:UL|OL)$/.test(only.tagName)&&!only.querySelector("li li")?only.children.length:0;
        if(!firstSeen.has(id))firstSeen.set(id,now);
        const terms=termsFor(question,answer,firstSeen.get(id));
        const nodesA=Array.from(el.querySelectorAll?.(".markdown a[href]")||[]).slice(0,48);
        const links=nodesA.map(n=>({href:n.getAttribute("href")||"",label:n.textContent||""}));
        const tables=Array.from(el.querySelectorAll?.(".markdown table")||[]);
        const tableRows=tables.length===1&&only===tables[0]?tables[0].querySelectorAll("tbody > tr").length:0;
        const facts=lensFacts(question,answer);
        let check=checkReply(question,answer,listLength);
        if(code&&check==="json_ok")check="json_fail";
        const review=reviewFor(question,answer,{facts,at:firstSeen.get(id),check,listLength,tableRows,links,code});
        const version=await hash(JSON.stringify(terms)+"|"+JSON.stringify(review)+"|"+question+"|"+answer+"|"+used+"|"+slug+"|"+JSON.stringify(metadata)+"|"+fresh+table+code+listLength);
        if(sent.get(id)===version)continue;
        const old=observed.get(id);
        if(!old||old.version!==version){observed.set(id,{version,at:now});settle=true;continue}
        const wait=completed.has(rawId)?650:1800;
        if(now-old.at<wait){settle=true;continue}
        const chat=location.pathname==="/"?await hash("/pending/"+(rawId||id)):thread;
        const criteria=lensCriteria(question,answer,{table,code});
        const signals=lensTaskSignals(question);
        const taskKey=signals.key?await hash("task|"+signals.key):"";
        const link=lensJoinKey(question,answer);
        const pair=link?await hash(link):"";
        const result=await send({kind:"reply",id,thread:chat,used,slug,metadata,selected:el===last?selected:"",check,criteria,fresh,
          pair,facts,review,
          task:taskKind(question),ask:question.length,chars:answer.length,
          terms,taskKey,steps:signals.steps,feedback:signals.feedback,
          profile:lensProfile(question,answer,el.querySelectorAll?.(".markdown li")?.length||0),correction:signals.feedback<0});
        if(!result?.ok||result.paused){enabled=false;break}
        sent.set(id,version);
        if(metadata&&completed.has(rawId))posted.set(rawId,JSON.stringify(metadata));
      }
      for(const map of [observed,sent,firstSeen])bounded(map,1200);
      if(settle)schedule(680);
    }finally{busy=false;if(next){next=false;schedule()}}
  }
  let due=0;
  function schedule(ms=400){
    const target=Date.now()+ms;
    if(timer&&due<=target)return;
    clearTimeout(timer);due=target;
    timer=setTimeout(()=>{timer=null;scan()},ms);
  }
  new MutationObserver(changes=>{
    for(const change of changes){
      const node=change.target.nodeType===1?change.target:change.target.parentElement;
      const el=node?.closest("[data-message-author-role]");
      if(el)cached.delete(el);
    }
    schedule();
  }).observe(document,{subtree:true,childList:true,characterData:true,attributes:true,attributeFilter:["data-message-model-slug","data-message-id","data-model-slug","data-model-id","data-message-model-id","aria-label"]});
  setInterval(scan,2500);schedule();
})();
