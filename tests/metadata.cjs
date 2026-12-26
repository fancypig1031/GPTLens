"use strict";
const {readResponse,readXHR,makeExtractor,pathOK,chatSocket,socketFrames}=require("../extension/metadata.js");
const assert=require("node:assert/strict"),vm=require("node:vm"),fs=require("node:fs"),{webcrypto}=require("node:crypto");
const origin="https://chatgpt.com";
const chat=(id,metadata,role="assistant")=>({id,author:{role},metadata,content:{parts:["PRIVATE_ANSWER"]}});
async function main(){
  assert.ok(pathOK("/backend-api/f/conversation",origin));
  assert.ok(pathOK("/backend-api/conversation/abcd-123456?x=2",origin));
  assert.ok(!pathOK("https://chatgpt.com.example/backend-api/conversation",origin));
  assert.ok(!pathOK("/backend-api/accounts",origin));
  const seen=[],add=makeExtractor(v=>seen.push(v));
  add({message:chat("a00001",{model_slug:"gpt-5.1",requested_model_slug:"gpt-5.2",other:"PRIVATE"})});
  assert.deepEqual(seen[0],{id:"a00001",model_slug:"gpt-5.1",requested_model_slug:"gpt-5.2"});
  add({message:chat("user002",{model_slug:"gpt-4"},"user")});
  add({o:"replace",p:"/message/metadata/model_slug",v:"gpt-6"});
  assert.equal(seen.length,1);
  add({v:{message:chat("b00002",{})}});
  add({o:"patch",v:[{o:"add",p:"/message/metadata/model_slug",v:"gpt-5-mini"},
    {o:"add",p:"/message/metadata/routing",v:{from_model:"gpt-5",to_model:"gpt-5-mini",reason:"fallback"}}]});
  assert.deepEqual(seen.at(-1),{id:"b00002",model_slug:"gpt-5-mini",routed_from_model:"gpt-5",routed_to_model:"gpt-5-mini",is_fallback:true});
  add({message:chat("tool314",{model_slug:"gpt-5-mini"},"tool")});
  add({message:chat("hidden1",{model_slug:"gpt-4",is_visually_hidden_from_conversation:true})});
  add({message:chat("ignored",{model_slug:"not a model"})});
  assert.equal(seen.length,2);
  const raw="data: "+JSON.stringify({message:chat("stream1",{model_id:"gpt-5.4"})})+"\r\n\r\ndata: "+JSON.stringify({p:"/message/metadata",o:"replace",v:{actual_model:"gpt-5.4-mini"}})+"\n\ndata: [DONE]\n\n";
  const stream=new ReadableStream({start(c){for(const s of raw.match(/[\s\S]{1,7}/g))c.enqueue(new TextEncoder().encode(s));c.close()}});
  const mock=new Response(stream,{headers:{"Content-Type":"text/event-stream; charset=UTF-8"}});
  await readResponse(mock,v=>seen.push(v));
  assert.equal(await mock.text(),raw);
  assert.equal(seen.at(-1).actual_model,"gpt-5.4-mini");
  const json=new Response(JSON.stringify({mapping:{t:{message:chat("data010",{actual_model:"gpt-5.4",routing:{to_model:"gpt-5.4"}})}}}),{headers:{"Content-Type":"application/json"}});
  await readResponse(json,v=>seen.push(v));
  assert.equal(seen.at(-1).id,"data010");
  assert.ok(!JSON.stringify(seen).includes("PRIVATE"));
  const events=[],record=makeExtractor(x=>events.push(x),true);
  const finish=(id,meta={},values={})=>({...chat(id,meta),channel:"final",recipient:"all",
    status:"finished_successfully",end_turn:true,...values});
  record({mapping:{a:{message:finish("hist001",{model_id:"gpt-5"})}}});
  assert.equal(events[0].completed,undefined);
  record({message:finish("hidden1",{actual_model:"gpt-5"},{channel:"analysis"})});
  record({message:finish("hidden2",{actual_model:"gpt-5"},{recipient:"python"})});
  record({message:finish("hidden3",{actual_model:"gpt-5"},{content:{content_type:"thoughts"}})});
  assert.equal(events.length,1);
  record({message:finish("reply01",{model_id:"gpt-5"},{status:"in_progress",end_turn:null})});
  record({v:{message:finish("reply02",{model_id:"gpt-6"},{end_turn:false})}});
  assert.ok(!events.some(e=>e.completed));
  record({message_id:"reply01",o:"patch",v:[
    {o:"replace",p:"/message/end_turn",v:true},
    {o:"replace",p:"/message/status",v:"finished_successfully"},
    {o:"add",p:"/message/metadata/routing/from_model",v:"gpt-5.2"},
    {o:"add",p:"/message/metadata/routing/to_model",v:"gpt-5"},
    {o:"add",p:"/message/metadata/routing/reason",v:"fallback_quota"}]});
  assert.deepEqual(events.at(-1),{id:"reply01",model_id:"gpt-5",completed:true,
    routed_from_model:"gpt-5.2",routed_to_model:"gpt-5",is_fallback:true});
  const endEvent=events.at(-1),before=events.length;
  record({message_id:"unknown5",o:"add",p:"/message/metadata/routing/reason",v:"fallback"});
  assert.equal(events.length,before);
  record({o:"replace",p:"/message/end_turn",v:true});
  assert.deepEqual(events.at(-1),{id:"reply02",model_id:"gpt-6",completed:true});
  record({message:finish("invis01",{model_id:"gpt-5"},{end_turn:false})});
  record({o:"patch",v:[{o:"replace",p:"/message/end_turn",v:true},
    {o:"add",p:"/message/metadata/is_visually_hidden_from_conversation",v:true}]});
  assert.ok(!events.some(e=>e.id==="invis01"&&e.completed));
  const final=finish("final01",{model_slug:"gpt-5-mini",routing:{reason:"transport_fallback"}});
  const ws=[],accept=socketFrames(meta=>ws.push(meta));
  assert.equal(chatSocket("wss://ws.chatgpt.com/channel"),true);
  for(const url of ["wss://chatgpt.com.example/","ws://chatgpt.com/","wss://example.com","wss://chatgpt.com:9000/"])assert.equal(chatSocket(url),false);
  accept("not JSON");
  accept(new Uint8Array(5));
  accept(JSON.stringify({payload:{message:finish("socket1",{model:{id:"gpt-5.4",slug:"gpt-5"}})}}));
  assert.deepEqual(ws,[{id:"socket1",model_id:"gpt-5.4",model_slug:"gpt-5",completed:true}]);
  accept(JSON.stringify({message:chat("socket2",{model_id:"gpt-5.1"})}));
  accept(JSON.stringify({o:"replace",p:"/message/metadata/model_id",v:"gpt-5-mini"}));
  accept(JSON.stringify({o:"replace",message_id:"other42",p:"/message/metadata/model_id",v:"gpt-5-mini"}));
  assert.equal(ws.length,2);
  accept(JSON.stringify({data:{o:"replace",message_id:"socket1",p:"/message/metadata/is_fallback",v:true}}));
  assert.equal(ws.at(-1).id,"socket1");
  assert.equal(ws.at(-1).is_fallback,true);
  const terminalOutput={type:"message",role:"assistant",status:"completed",id:"output1",phase:"final_answer",content:[{text:"PRIVATE"}]};
  const terminalPacket=output=>JSON.stringify({type:"response.completed",response:{status:"completed",model:"gpt-5.4",output}});
  accept(terminalPacket([terminalOutput,{...terminalOutput,id:"output2"}]));
  accept(terminalPacket([{...terminalOutput,role:"tool"}]));
  assert.equal(ws.length,3);
  accept(terminalPacket([terminalOutput,{type:"reasoning"},{...terminalOutput,phase:"commentary"}]));
  assert.deepEqual(ws.at(-1),{id:"output1",model:"gpt-5.4",completed:true});
  assert.ok(!JSON.stringify(ws).includes("PRIVATE"));
  await readResponse(new Response("data: "+JSON.stringify({message:final})+"\n\n",
    {headers:{"content-type":"text/event-stream"}}),v=>events.push(v));
  assert.deepEqual(events.at(-1),{id:"final01",model_slug:"gpt-5-mini",completed:true});
  const xhr={responseURL:origin+"/backend-api/f/conversation",status:200,responseType:"text",
    responseText:"data: "+JSON.stringify({message:final})+"\n\n",getResponseHeader:()=>"text/event-stream"};
  const loaded=[];
  readXHR({...xhr,status:403},origin,v=>loaded.push(v));
  readXHR({...xhr,responseURL:"https://another.example/backend-api/f/conversation"},origin,v=>loaded.push(v));
  readXHR({...xhr,responseURL:origin+"/backend-api/accounts"},origin,v=>loaded.push(v));
  assert.equal(loaded.length,0);
  readXHR(xhr,origin,v=>loaded.push(v));
  assert.deepEqual(loaded,[events.at(-1)]);
  readXHR({...xhr,responseType:"json",getResponseHeader:()=>"application/json",response:{mapping:{x:{message:final}}}},origin,v=>loaded.push(v));
  assert.deepEqual(loaded[1],{id:"final01",model_slug:"gpt-5-mini"});
  // Install the actual page adapter in an isolated JS context. Both transports
  // are local fakes, so no browser, credential store, or network is involved.
  const bridged=[],nativeCalls=[];
  class FakeXHR {
    open(method,url){Object.assign(this,xhr,{responseURL:url});return 123}
    addEventListener(name,fn){if(name==="load")this.notify=fn}
  }
  const response=new Response(xhr.responseText,{headers:{"content-type":"text/event-stream"}});
  Object.defineProperty(response,"url",{value:xhr.responseURL});
  const original=Promise.resolve(response);
  let sockets=0;
  class FakeSocket {
    constructor(url){sockets++;this.url=url}
    addEventListener(type,cb){if(type==="message")this.receive=cb}
    send(value){return value}
  }
  const mainWorld={XMLHttpRequest:FakeXHR,WebSocket:FakeSocket,fetch(...args){nativeCalls.push(args);return original},
    postMessage:(data,host)=>bridged.push({data,host})};
  const isolated=vm.createContext({window:mainWorld,location:{origin},TextDecoder,URL});
  vm.runInContext(fs.readFileSync("extension/metadata.js","utf8"),isolated);
  const body={method:"POST",body:"PRIVATE_REQUEST"};
  const returned=mainWorld.fetch(xhr.responseURL,body);
  assert.equal(returned,original);
  assert.equal(await (await returned).text(),xhr.responseText);
  for(let i=0;!bridged.length&&i<20;i++)await new Promise(resolve=>setImmediate(resolve));
  assert.equal(bridged.length,1);
  assert.equal(nativeCalls.length,1);
  assert.equal(nativeCalls[0][1],body);
  const instance=new FakeXHR();
  assert.equal(instance.open("GET",xhr.responseURL),123);
  instance.notify();
  instance.open("GET",origin+"/backend-api/accounts");instance.notify();
  assert.equal(bridged.length,2);
  assert.ok(bridged.every(v=>v.host===origin&&v.data.value.completed&&v.data.value.id==="final01"));
  assert.equal(sockets,0);
  const foreign=new mainWorld.WebSocket("wss://example.test/");
  assert.equal(foreign.receive,undefined);
  const socket=new mainWorld.WebSocket("wss://ws.chatgpt.com/channel");
  assert.ok(socket instanceof FakeSocket);
  assert.equal(socket.send("PRIVATE_OUTGOING"),"PRIVATE_OUTGOING");
  socket.receive({data:JSON.stringify({message:final})});
  assert.equal(bridged.length,3);
  assert.equal(sockets,2);
  assert.ok(!JSON.stringify(bridged).includes("PRIVATE"));
  // Standalone content-script integration: no browser, network, native host or user session.
  let time=100000,listen,scan,posted=[];
  const fakeWindow={addEventListener:(type,cb)=>{if(type==="message")listen=cb}};
  const assistant=(id,role,answer)=>({
    dataset:{messageAuthorRole:role,messageId:id,messageModelSlug:role==="assistant"?"gpt-5":""},
    textContent:answer,closest:()=>null,querySelector:()=>null,
    cloneNode:()=>({textContent:answer,querySelectorAll:()=>[]})
  });
  const list=[assistant("prompt1","user","PRIVATE_Q"),assistant("data010","assistant","PRIVATE_A"),assistant("stream1","assistant","PRIVATE_B")];
  const context=vm.createContext({window:fakeWindow,location:{origin,pathname:"/c/secret-path"},document:{
    querySelector:()=>null,querySelectorAll:()=>list},Date:{now:()=>time},MutationObserver:class{observe(){}},
    crypto:webcrypto,TextEncoder,clearTimeout(){},setTimeout(){},setInterval(cb){scan=cb},
    chrome:{runtime:{sendMessage:async body=>{posted.push(JSON.parse(JSON.stringify(body)));return {ok:true}}}}});
  for(const filename of ["checks.js","audit.js","watch.js"])vm.runInContext(fs.readFileSync("extension/"+filename,"utf8"),context);
  const broadcast=(value,host=origin)=>listen({source:fakeWindow,origin:host,data:{kind:"GPTLens.reply.v3",value}});
  broadcast(seen.at(-1));
  broadcast({id:"stream1",model_id:"gpt-2"},"https://other.example");
  await scan();time+=2500;await scan();
  let replies=posted.filter(v=>v.kind==="reply");
  assert.equal(replies.length,2);
  assert.equal(replies[0].metadata.actual_model,"gpt-5.4");
  assert.equal(replies[1].metadata,undefined);
  broadcast({id:"stream1",model_id:"gpt-5-mini",is_fallback:true,secret:"PRIVATE"});
  await scan();time+=2500;await scan();
  replies=posted.filter(v=>v.kind==="reply");
  assert.equal(replies.length,3);
  assert.equal(replies[2].id,replies[1].id);
  assert.deepEqual(replies[2].metadata,{model_id:"gpt-5-mini",is_fallback:true});
  broadcast(endEvent);
  broadcast({...endEvent,extra:"PRIVATE"});
  broadcast(events[0]);
  await scan();await scan();
  replies=posted.filter(v=>v.kind==="reply");
  assert.equal(replies.length,4);
  assert.equal(replies[3].check,"metadata");
  assert.equal(replies[3].metadata.is_fallback,true);
  assert.equal(replies[3].metadata.completed,undefined);
  list.push(assistant("reply01","assistant","PRIVATE_BODY"));
  await scan();time+=700;await scan();
  replies=posted.filter(v=>v.kind==="reply");
  assert.equal(replies.length,5);
  assert.equal(replies[3].id,replies[4].id);
  assert.equal(replies[4].chars,12);
  assert.equal(replies[4].fresh,true);
  assert.equal(replies[0].fresh,false);
  assert.equal(replies[4].criteria.length,25);
  assert.ok(replies[4].criteria.every(Number.isInteger));
  list.pop();
  broadcast({id:"reply01",actual_model:"gpt-5.1"});
  await scan();await scan();
  replies=posted.filter(v=>v.kind==="reply");
  assert.equal(replies.length,6);
  assert.equal(replies[5].id,replies[4].id);
  assert.equal(replies[5].metadata.actual_model,"gpt-5.1");
  assert.ok(!/PRIVATE|secret-path|data010|stream1|reply01/.test(JSON.stringify(posted)));
  const wrapped=assistant("","assistant","PRIVATE_TEST");
  wrapped.closest=selector=>selector==="[data-message-id]"?{dataset:{messageId:"wrap001"},querySelectorAll:()=>[wrapped]}:null;
  list.push(wrapped);
  broadcast({id:"wrap001",model_slug:"gpt-5.2"});
  await scan();time+=2200;await scan();
  assert.equal(posted.at(-1).metadata.model_slug,"gpt-5.2");
  assert.ok(!/PRIVATE|wrap001/.test(JSON.stringify(posted)));
  list.push(assistant("question32","user","你之前理解错了，PRIVATE_PROMPT"),
    assistant("reply32","assistant","PRIVATE_BODY 请核对当前版本的测试结果、项目记录和报告。"));
  await scan();time+=2200;await scan();
  assert.equal(posted.at(-1).profile.length,14);
  assert.equal(posted.at(-1).correction,true);
  assert.ok(posted.at(-1).profile.every(Number.isInteger));
  assert.ok(!/PRIVATE|question32|reply32|请核对|理解错/.test(JSON.stringify(posted)));
  assert.equal(posted.at(-1).feedback,-1);
  assert.match(posted.at(-1).taskKey,/^[a-f0-9]{24}$/);
  list.push(assistant("q101","user","之后的答复一律以「PRIVATE」开头。"),assistant("reply101","assistant","知道了"),
            assistant("q102","user","继续测试"),assistant("reply102","assistant","PRIVATE 检查"),
            assistant("q103","user","继续测试"),assistant("reply103","assistant","普通内容"));
  await scan();time+=2000;await scan();
  assert.deepEqual(posted.at(-2).terms,[1,0,0]);
  assert.deepEqual(posted.at(-1).terms,[1,1,1]);
  assert.equal(posted.at(-2).taskKey,posted.at(-1).taskKey);
  assert.ok(!/PRIVATE|开头|普通内容|继续测试|reply10/.test(JSON.stringify(posted)));
  list.push(assistant("question44","user","处理时长为2分钟。PRIVATE_RECORD"),
    assistant("reply44","assistant","已收到，PRIVATE_ACK"),
    assistant("question45","user","请据此回答。PRIVATE_INPUT"),
    assistant("reply45","assistant","处理时长是96秒。PRIVATE_REPLY。17元 + 4元 = 22元。"));
  await scan();time+=2200;await scan();
  const counters44=posted.at(-1).review;
  assert.ok(counters44&&counters44.length===15&&counters44.every(Number.isInteger));
  assert.deepEqual(counters44.slice(3,7),[1,1,1,1]);
  assert.equal(counters44[12],1);
  assert.ok(!/PRIVATE|处理时长|question4|reply4|96秒|17元/.test(JSON.stringify(posted)));
  console.log("PASS fetch/XHR, SSE, WebSocket frames, interleaving, isolated roles, completed responses, wrapper IDs, late route, no raw content or IDs");
}
main().catch(e=>{console.error(e);process.exitCode=1});
