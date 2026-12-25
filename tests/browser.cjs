const {chromium}=require("playwright-core"), assert=require("node:assert/strict"),
  path=require("node:path"),{spawn}=require("node:child_process");
const ext=path.resolve(process.argv[3]||"extension");
const binary=path.resolve(process.argv[2]||"build","LensTests.exe");
const pause=ms=>new Promise(r=>setTimeout(r,ms));
const fixture='<main><section data-message-author-role="user">SECRET_QUESTION</section>'+
  '<article><div data-message-author-role="assistant" data-message-id="message111" data-message-model-slug="gpt-5-mini"><div class="markdown">SECRET_REPLY I am GPT-6</div></div><button aria-label="Used GPT-5.4">Used GPT-5.4</button></article>'+
  '<section data-message-author-role="user">1+1</section><article><div data-message-author-role="assistant" data-message-id="message222" data-message-model-slug="gpt-5"><div class="markdown">3</div></div></article><button data-testid="stop-button">stop</button></main>';
(async()=>{
  let context,logs="",bodies=[];
  const listener=spawn(binary,["--listener"],{windowsHide:true});
  try{
    listener.stdout.on("data",chunk=>logs+=chunk.toString());
    await pause(1100);assert.match(logs,/READY/);
    const wrong=await fetch("http://127.0.0.1:38761/v1/report",{method:"POST",body:"{}",headers:{Origin:"https://chatgpt.com"}});
    assert.equal(wrong.status,403);
    context=await chromium.launchPersistentContext("",{headless:true,channel:"chromium",
      args:["--disable-extensions-except="+ext,"--load-extension="+ext,"--disable-background-networking"]});
    context.on("request",r=>{
      if(r.url().startsWith("http://127.0.0.1:38761"))bodies.push(r.postData());
    });
    context.on("response",r=>{if(r.url().startsWith("http://127.0.0.1:38761"))console.log("local http",r.status())});
    await context.route("**/*",route=>{
      if(route.request().url().startsWith("http://127.0.0.1:38761"))return route.continue();
      return route.fulfill({status:200,contentType:"text/html; charset=utf-8",body:fixture});
    });
    const page=await context.newPage();
    await page.goto("https://chatgpt.com/c/lens-fixture");
    console.log("extension worker",context.serviceWorkers().map(w=>w.url()));
    await pause(4200);
    console.log(logs,bodies);
    assert.match(logs,/GPT-5\.4\/3/);
    assert.doesNotMatch(logs,/gpt-5\/2/);
    await page.locator('[data-testid="stop-button"]').evaluate(e=>e.remove());
    await pause(4800);
    assert.match(logs,/gpt-5\/2/);
    assert.equal(logs.match(/GPT-5\.4\/3/g).length,1);
    assert.ok(bodies.length>=3);
    assert.ok(bodies.some(v=>v.includes("sum_fail")));
    assert.ok(bodies.every(v=>!/SECRET|message111|message222|lens-fixture|GPT-6/.test(v)));
    console.log("PASS isolated extension + native bridge, no prompt, reply or raw IDs in payload");
  }finally{listener.stdin.end("\n");if(context)await context.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
