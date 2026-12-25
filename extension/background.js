chrome.runtime.onMessage.addListener((msg,sender,done)=>{
  if(sender.id!==chrome.runtime.id || !/^https:\/\/(?:chatgpt\.com|chat\.openai\.com)\//.test(sender.url||""))return;
  const tabId=sender.tab?.id;
  const status=(ok,paused)=>{
    const text=ok?(paused?"Ⅱ":"ON"):"OFF";
    chrome.action.setBadgeText({tabId,text}).catch(()=>{});
    chrome.action.setBadgeBackgroundColor({tabId,color:ok&&!paused?"#12664e":"#624728"}).catch(()=>{});
    done({ok,paused});
  };
  fetch("http://127.0.0.1:38761/v1/report",{
    method:"POST",body:JSON.stringify(msg),headers:{"Content-Type":"application/json","X-Lens":"1"},
    credentials:"omit",redirect:"error",cache:"no-store",signal:AbortSignal.timeout(3500)
  }).then(r=>status(r.ok,r.status===202)).catch(()=>status(false,false));
  return true;
});
