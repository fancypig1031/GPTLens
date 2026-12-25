/* Only already-returned ChatGPT responses are read. No additional request,
   request body, cookies, credentials, headers or conversation text are sent. */
(()=>{
  "use strict";
  const fields=["actual_model","model_id","model_slug","model","requested_model","requested_model_slug",
    "routed_from_model","routed_to_model"];
  const safe=v=>typeof v==="string"&&/^(?:gpt[- ]?\d|chatgpt[- ]?\d|o\d|codex[- ])[a-z0-9._\- ]{0,62}$/i.test(v)?v:"";
  const validId=s=>typeof s==="string"&&/^[\w-]{6,128}$/.test(s);
  const pathOK=(url,origin)=>{
    try{
      const u=new URL(url,origin);
      return u.origin===origin&&/^\/backend-(?:api|anon)\/(?:f\/)?conversation(?:\/[a-z0-9_-]{8,128})?\/?$/i.test(u.pathname);
    }catch{return false}
  };
  const fallback=s=>typeof s==="string"&&/^(?:model[_ -]?)?fallback(?:[_ -](?:model|capacity|quota|limit|rate_limit|unavailable))?$/i.test(s);
  function makeExtractor(send,live=false){
    // Each response has an independent cursor. Keep only allowlisted data, so a
    // later ID-addressed patch cannot leak into an adjacent turn or tool call.
    let current=null,changing=null;
    const states=new Map();
    function emit(state,history=false){
      if(changing){changing.add(state);return}
      if(!state||state.skip||Object.keys(state.value).length<2)return;
      const meta={...state.value};
      if(!history&&live&&state.done&&state.end)meta.completed=true;
      const version=JSON.stringify(meta);
      if(version!==state.version){state.version=version;send(meta)}
    }
    function copy(state,meta){
      if(!meta||typeof meta!=="object")return;
      const out=state.value;
      for(const k of fields)if(safe(meta[k]))out[k]=meta[k];
      if(meta.model&&typeof meta.model==="object"){
        if(safe(meta.model.id))out.model_id=meta.model.id;
        if(safe(meta.model.slug))out.model_slug=meta.model.slug;
      }
      const route=meta.routing;
      if(safe(route?.from_model))out.routed_from_model=route.from_model;
      if(safe(route?.to_model))out.routed_to_model=route.to_model;
      if(meta.is_fallback===true||route?.is_fallback===true||fallback(route?.reason)||fallback(meta.fallback_reason))out.is_fallback=true;
      if(meta.is_visually_hidden_from_conversation===true)state.skip=true;
    }
    function flags(state,m){
      if(m.status!==undefined)state.done=m.status==="finished_successfully"||m.status==="completed";
      if(m.end_turn!==undefined)state.end=m.end_turn===true;
      if((m.channel&&m.channel!=="final"&&m.channel!=="final_answer")||
          (m.recipient&&m.recipient!=="all")||m.metadata?.is_visually_hidden_from_conversation===true||
          ["thoughts","reasoning_recap","code","execution_output"].includes(m.content?.content_type))state.skip=true;
    }
    function message(m,history=false){
      current=null;
      if(!m||typeof m!=="object"||!validId(m.id))return;
      if(m.author?.role!=="assistant"){states.delete(m.id);return}
      const state=states.get(m.id)||{value:{id:m.id}};
      flags(state,m);copy(state,m);copy(state,m.metadata);
      if(state.skip){states.delete(m.id);return}
      if(!history){
        states.set(m.id,state);current=state;
        while(states.size>64)states.delete(states.keys().next().value);
      }
      emit(state,history);
    }
    function patch(o,parentId){
      if(!o||!["add","replace","set"].includes(o.o))return;
      if(o.p==="/message"){message(o.v);return}
      const id=o.message_id??parentId;
      const state=id===undefined?current:states.get(id);
      if(!state||state.skip||typeof o.p!=="string")return;
      const m=o.p.match(/^\/message\/(?:(metadata)\/)?([a-z_]+)(?:\/([a-z_]+))?$/);
      if(!m)return;
      const [,meta,key,sub]=m;
      if(key==="routing"&&sub&&["from_model","to_model","reason","is_fallback"].includes(sub))copy(state,{routing:{[sub]:o.v}});
      else if(sub)return;
      else if(!meta&&key==="metadata")copy(state,o.v);
      else if(!meta&&["end_turn","status","recipient","channel"].includes(key))flags(state,{[key]:o.v});
      else if(fields.includes(key)||["routing","is_fallback","fallback_reason","is_visually_hidden_from_conversation"].includes(key))copy(state,{[key]:o.v});
      else return;
      emit(state);
    }
    return data=>{
      if(!data||typeof data!=="object")return;
      if(data.type==="response.completed"){
        // Accept a result-level model only for one explicit, completed assistant
        // output. Don't assign it to tools, prior steps or every node in a tree.
        current=null;
        const r=data.response;
        if(!r||r.status!=="completed"||!safe(r.model)||!Array.isArray(r.output))return;
        const messages=r.output.filter(m=>m?.type==="message"&&m.role==="assistant"&&m.status==="completed"&&
          (!m.phase||m.phase==="final_answer")&&validId(m.id));
        if(messages.length===1){
          const m=messages[0];
          message({id:m.id,author:{role:"assistant"},status:"completed",end_turn:true,channel:m.channel,recipient:m.recipient,
            model:r.model,metadata:m.metadata});
        }
        return;
      }
      if(data.type==="message_stream_complete"||data.type==="message_completed"){
        const state=states.get(data.message_id);
        if(state&&state.done&&data.end_turn===true){state.end=true;emit(state)}
        return;
      }
      if(data.mapping&&typeof data.mapping==="object"){
        for(const node of Object.values(data.mapping).slice(-250))message(node?.message,true);
        current=null;return;
      }
      if(data.message)message(data.message);
      else if(data.v?.message)message(data.v.message);
      else if(data.p==="/message")message(data.v);
      else if(data.o==="patch"&&Array.isArray(data.v)){
        // Commit a patch atomically: hidden flags and end_turn may be in the
        // same frame. Never announce a transient completion mid-frame.
        const updated=changing=new Set();
        try{for(const op of data.v)patch(op,data.message_id)}
        finally{changing=null}
        for(const state of updated)emit(state);
      }
      else patch(data);
    };
  }
  function sseBlock(s,consume){
    const data=s.split(/\r?\n/).filter(x=>x.startsWith("data:")).map(x=>x.slice(5).trimStart()).join("\n");
    if(data&&data!=="[DONE]"&&data.length<=1024*1024)try{consume(JSON.parse(data))}catch{}
  }
  async function readResponse(response,send){
    const kind=(response.headers.get("content-type")||"").split(";")[0].trim().toLowerCase();
    if(!response.ok||!response.body||!["text/event-stream","application/json"].includes(kind))return;
    const sse=kind==="text/event-stream",limit=sse?1024*1024:12*1024*1024;
    const reader=response.clone().body.getReader(),decoder=new TextDecoder(),consume=makeExtractor(send,sse);
    let buf="",ended=false;
    function parse(s){try{consume(JSON.parse(s))}catch{}}
    const block=s=>sseBlock(s,consume);
    try{
      while(true){
        const {value,done}=await reader.read();
        buf+=decoder.decode(value,{stream:!done});
        if(sse){
          const blocks=buf.split(/\r?\n\r?\n/);buf=blocks.pop();
          blocks.forEach(block);
        }
        if(buf.length>limit)break;
        if(done){ended=true;if(sse)block(buf);else parse(buf);break}
      }
    }finally{if(!ended)reader.cancel().catch(()=>{});reader.releaseLock()}
  }
  function readXHR(xhr,origin,send){
    if(xhr.status<200||xhr.status>=300||!pathOK(xhr.responseURL,origin))return;
    const kind=(xhr.getResponseHeader("content-type")||"").split(";")[0].trim().toLowerCase();
    if(kind!=="application/json"&&kind!=="text/event-stream")return;
    const sse=kind==="text/event-stream",consume=makeExtractor(send,sse);
    if(xhr.responseType==="json"&&!sse){consume(xhr.response);return}
    if(xhr.responseType!==""&&xhr.responseType!=="text")return;
    const body=xhr.responseText;
    if(!body||body.length>12*1024*1024)return;
    if(sse)for(const block of body.split(/\r?\n\r?\n/))sseBlock(block,consume);
    else consume(JSON.parse(body));
  }
  function chatSocket(url){
    try{
      const u=new URL(url);
      return u.protocol==="wss:"&&!u.port&&["chatgpt.com","chat.openai.com","ws.chatgpt.com"].includes(u.hostname);
    }catch{return false}
  }
  function socketFrames(send){
    const consume=makeExtractor(send,true);
    return frame=>{
      if(typeof frame!=="string"||frame.length>1048576||!/"(?:message|message_id|response\.completed)"/.test(frame))return;
      let envelope;
      try{envelope=JSON.parse(frame)}catch{return}
      // Multiplexed sockets can carry different threads simultaneously. Do not
      // reuse an implicit cursor, or inspect arbitrary strings embedded in JSON.
      for(const item of [envelope,envelope?.payload,envelope?.data]){
        if(!item||typeof item!=="object"||item.mapping)continue;
        if(item.message?.author||item.v?.message?.author||item.type==="response.completed"){
          consume(item);break;
        }
        if(!validId(item.message_id))continue;
        if(item.o==="patch"&&Array.isArray(item.v)){
          if(item.v.some(op=>op?.message_id!==undefined&&op.message_id!==item.message_id))continue;
          if(item.v.some(op=>op?.p==="/message"))continue;
        }else if(item.p==="/message")continue;
        consume(item);break;
      }
    };
  }
  if(typeof module==="object"&&typeof window==="undefined"){module.exports={readResponse,readXHR,makeExtractor,pathOK,chatSocket,socketFrames};return}
  const origin=location.origin;
  if(!["https://chatgpt.com","https://chat.openai.com"].includes(origin))return;
  const send=value=>window.postMessage({kind:"GPTLens.reply.v3",value},origin);
  const native=window.fetch;
  window.fetch=function(...args){
    const promise=Reflect.apply(native,this,args);
    promise.then(res=>{
      if(pathOK(res.url,origin))return readResponse(res,send);
    }).catch(()=>{});
    return promise;
  };
  // Some builds use XMLHttpRequest. Only observe completed, same-origin
  // conversation responses. The request and returned value remain unchanged.
  if(window.XMLHttpRequest){
    const proto=window.XMLHttpRequest.prototype,open=proto.open,seen=new WeakSet();
    proto.open=function(...args){
      const result=Reflect.apply(open,this,args);
      try{
        if(!seen.has(this)&&typeof args[1]==="string"&&pathOK(args[1],origin)){
          seen.add(this);
          this.addEventListener("load",()=>{try{readXHR(this,origin,send)}catch{}});
        }
      }catch{}
      return result;
    };
  }
  // Observe JSON responses on sockets already opened by the page. No socket
  // is created by the extension, and outgoing messages are never inspected.
  if(typeof window.WebSocket==="function"){
    const Base=window.WebSocket;
    window.WebSocket=new Proxy(Base,{
      construct(target,args,newTarget){
        const socket=Reflect.construct(target,args,newTarget);
        if(chatSocket(socket.url)){
          const receive=socketFrames(send);
          socket.addEventListener("message",event=>{try{receive(event.data)}catch{}});
        }
        return socket;
      }
    });
  }
})();
