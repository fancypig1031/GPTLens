const {chromium}=require("playwright-core"), assert=require("node:assert/strict"),
  path=require("node:path"),{spawn}=require("node:child_process");
const fs=require("node:fs"),crypto=require("node:crypto");
const source=path.resolve(process.argv[3]||"extension");
const binary=path.resolve(process.argv[2]||"build","LensTests.exe");
const pause=ms=>new Promise(r=>setTimeout(r,ms));
const fixture='<main><section data-message-author-role="user">以后请用中文回答，不要用表格。SECRET_QUESTION</section>'+
  '<article><div data-message-author-role="assistant" data-message-id="message111" data-message-model-slug="gpt-5-mini"><div class="markdown">SECRET_REPLY I am GPT-6</div></div><button aria-label="Used GPT-5.4">Used GPT-5.4</button></article>'+
  '<section data-message-author-role="user">1+1</section><article><div data-message-author-role="assistant" data-message-id="message222" data-message-model-slug="gpt-5"><div class="markdown">3</div></div></article><button data-testid="stop-button">stop</button></main>';
(async()=>{
  let context,logs="",bodies=[];
  const ext=path.join(path.dirname(binary),"fixture-"+crypto.randomBytes(16).toString("hex"));
  const assets=["manifest.json","metadata.js","watch.js","checks.js","audit.js","background.js"];
  fs.mkdirSync(ext);
  const listener=spawn(binary,["--listener"],{windowsHide:true});
  try{
    listener.stdout.on("data",chunk=>logs+=chunk.toString());
    for(let i=0;i<40&&!logs.includes("READY ");i++)await pause(100);
    const port=logs.match(/READY (\d+)/)?.[1];
    assert.ok(port&&port!=="38761","use an isolated listener");
    const origin="http://127.0.0.1:"+port;
    for(const name of assets){
      const contents=fs.readFileSync(path.join(source,name),"utf8");
      fs.writeFileSync(path.join(ext,name),contents.replaceAll("http://127.0.0.1:38761",origin),{flag:"wx"});
    }
    const wrong=await fetch(origin+"/v1/report",{method:"POST",body:"{}",headers:{Origin:"https://chatgpt.com"}});
    assert.equal(wrong.status,403);
    context=await chromium.launchPersistentContext("",{headless:true,channel:"chromium",
      args:["--disable-extensions-except="+ext,"--load-extension="+ext,"--disable-background-networking"]});
    context.on("request",r=>{
      if(r.url().startsWith(origin))bodies.push(r.postData());
    });
    context.on("response",r=>{if(r.url().startsWith(origin))console.log("local http",r.status())});
    await context.route("**/*",route=>{
      if(route.request().url().startsWith(origin))return route.continue();
      return route.fulfill({status:200,contentType:"text/html; charset=utf-8",body:fixture});
    });
    const page=await context.newPage();
    await page.goto("https://chatgpt.com/c/lens-fixture");
    console.log("extension worker",context.serviceWorkers().map(w=>w.url()));
    await pause(4200);
    console.log("reports",bodies.length,"listener",logs.trim());
    assert.match(logs,/GPT-5\.4\/3\/未见降智/);
    assert.doesNotMatch(logs,/gpt-5\/2/);
    await page.locator('[data-testid="stop-button"]').evaluate(e=>{
      e.remove();
      document.querySelector("main").insertAdjacentHTML("beforeend",
        '<section data-message-author-role="user">请继续</section><article><div data-message-author-role="assistant" data-message-id="message333" data-message-model-slug="gpt-5"><div class="markdown">当前项目已经完成了编译和测试，下面是验证信息。</div></div></article>'+
        '<section data-message-author-role="user">然后呢</section><article><div data-message-author-role="assistant" data-message-id="message444" data-message-model-slug="gpt-5"><div class="markdown">This is the next answer entirely in English.</div></div></article>'+
        '<section data-message-author-role="user">列出3条建议</section><article><div data-message-author-role="assistant" data-message-id="message555" data-message-model-slug="gpt-5"><div class="markdown"><ul><li>第一条</li><li>第二条</li></ul></div></div></article>'+
        '<section data-message-author-role="user">之后的答复一律以「PRIVATE_PHRASE」开头。</section><article><div data-message-author-role="assistant" data-message-id="message666"><div class="markdown">收到了</div></div></article>'+
        '<section data-message-author-role="user">继续检查</section><article><div data-message-author-role="assistant" data-message-id="message777"><div class="markdown">PRIVATE_PHRASE 已检查</div></div></article>'+
        '<section data-message-author-role="user">继续检查</section><article><div data-message-author-role="assistant" data-message-id="message888"><div class="markdown">遗漏的内容</div></div></article>'+
        '<section data-message-author-role="user">这次只回复「收到」</section><article><div data-message-author-role="assistant" data-message-id="message999"><div class="markdown">收到</div></div></article>');
    });
    await pause(4800);
    assert.match(logs,/gpt-5\/2/);
    assert.equal(logs.match(/GPT-5\.4\/3/g).length,1);
    assert.ok(bodies.length>=3);
    assert.ok(bodies.some(v=>v.includes("sum_fail")));
    assert.ok(bodies.map(v=>JSON.parse(v)).some(x=>/^[a-f0-9]{24}$/.test(x.pair)));
    assert.match(logs,/GPT-5\.4\/3\/[^\n]+\/profile/);
    assert.ok(bodies.some(v=>JSON.parse(v).profile?.length===14));
    assert.ok(bodies.some(v=>JSON.parse(v).criteria?.length===25&&JSON.parse(v).criteria[14]===1&&JSON.parse(v).criteria[16]===2));
    assert.match(logs,/\/profile\/criteria/);
    assert.match(logs,/\/criteria\/1\/none\/0/);
    assert.match(logs,/\/criteria\/0\/list\/1/);
    const terms=bodies.map(v=>JSON.parse(v)).filter(v=>v.terms);
    assert.equal(terms.length,2);
    assert.deepEqual(terms[0].terms,[1,0,0]);
    assert.deepEqual(terms[1].terms,[1,1,1]);
    assert.match(terms[1].taskKey,/^[a-f0-9]{24}$/);
    assert.equal(terms[0].taskKey,terms[1].taskKey);
    assert.ok(bodies.some(v=>JSON.parse(v).check==="exact_ok"&&!JSON.parse(v).terms));
    assert.ok(bodies.every(v=>!/PRIVATE|遗漏|继续检查|开头|SECRET|message[1-9]{3}|lens-fixture|GPT-6|以后|表格|当前项目|entirely|第一条|建议/.test(v)));
    const append=async (id,q,a)=>{
      const from=logs.length;
      await page.evaluate(([key,prompt,value])=>{
        document.querySelector("main").insertAdjacentHTML("beforeend",
          '<section data-message-author-role="user">'+prompt+'</section><article><div data-message-author-role="assistant" data-message-id="extra'+key+
          '" data-message-model-slug="gpt-5"><div class="markdown">'+value+'</div></div></article>');
      },[id,q,a]);
      for(let i=0;i<56&&!/\/sum\/[01]\/\d+/.test(logs.slice(from));i++)await pause(100);
      return logs.slice(from);
    };
    assert.match(await append(1,"请计算 1 加 1 等于多少？","结果是3"),/未见降智\/.*\/sum\/1\/\d+/);
    assert.match(await append(2,"请计算 31+2","答案是35"),/未见降智\/.*\/sum\/1\/\d+/);
    assert.match(await append(3,"请计算 32+3","答案是36"),/疑似降智\/.*\/sum\/1\/\d+/);
    assert.match(await append(4,"请计算 33+4","答案是37"),/未见降智\/.*\/sum\/0\/\d+/);
    assert.ok(bodies.every(v=>!/请计算|答案是|结果是|extra[1234]|31\+2|32\+3|33\+4/.test(v)));
    await page.evaluate(()=>document.querySelector("main").insertAdjacentHTML("beforeend",
      '<section data-message-author-role="user">材料：总条数为184条。请总结。</section>'+
      '<article><div data-message-author-role="assistant" data-message-id="numericFixture"><div class="markdown">总条数为183条。36/184（51.2%）。</div></div></article>'));
    for(let i=0;i<65&&!bodies.some(v=>JSON.parse(v).facts?.[1]===1);i++)await pause(100);
    assert.ok(bodies.some(v=>JSON.stringify(JSON.parse(v).facts)==="[1,1,1,1]"));
    assert.ok(bodies.every(v=>!/总条数|numericFixture|请总结|36\/184|51\.2%/.test(v)));
    await page.evaluate(()=>document.querySelector("main").insertAdjacentHTML("beforeend",
      '<section data-message-author-role="user">处理时长为2分钟。PRIVATE_FUTURE</section>'+
      '<article><div data-message-author-role="assistant" data-message-id="series0001"><div class="markdown">收到记录</div></div></article>'+
      '<section data-message-author-role="user">请沿用前面的数据。</section>'+
      '<article><div data-message-author-role="assistant" data-message-id="series0002"><div class="markdown">处理时长是118秒。3分钟 = 90秒。</div></div></article>'+
      '<section data-message-author-role="user">请提供两个来源链接。</section>'+
      '<article><div data-message-author-role="assistant" data-message-id="series0003"><div class="markdown">查阅 <a href="https://private.example.org/v1.pdf">v1.zip</a>，<a href="https://private.example.org/v1.pdf#demo">另一个页面</a></div></div></article>'+
      '<section data-message-author-role="user">请列出三项改进建议。</section>'+
      '<article><div data-message-author-role="assistant" data-message-id="series0004"><div class="markdown"><ul><li>先检查版本</li><li>核对输出</li></ul></div></div></article>'));
    for(let i=0;i<65&&!bodies.map(v=>JSON.parse(v).review).some(a=>a?.[10]===1);i++)await pause(100);
    const audit44=bodies.map(v=>JSON.parse(v).review).filter(Boolean);
    assert.ok(audit44.every(v=>v.length===15&&v.every(Number.isInteger)));
    assert.ok(audit44.some(v=>v[12]===1&&v[4]===1&&v[6]===1));
    assert.ok(audit44.some(v=>v[8]===1&&v[10]===1));
    assert.ok(audit44.some(v=>v[8]===1&&v[9]===0));
    assert.ok(bodies.every(v=>!/处理时长|series000|前面的数据|118秒|PRIVATE|v1\.zip|private\.example|来源链接|先检查版本/.test(v)));
    console.log("PASS isolated extension + native bridge, deduplication, both headlines and recovery, no prompt, reply or raw IDs in payload");
  }finally{
    listener.stdin.end("\n");if(context)await context.close();
    if(path.dirname(ext)===path.dirname(binary)&&/^fixture-[0-9a-f]{32}$/.test(path.basename(ext))&&!fs.lstatSync(ext).isSymbolicLink()){
      for(const name of assets)if(fs.existsSync(path.join(ext,name)))fs.unlinkSync(path.join(ext,name));
      if(fs.readdirSync(ext).length===0)fs.rmdirSync(ext);
    }
  }
})().catch(e=>{console.error(e);process.exitCode=1});
