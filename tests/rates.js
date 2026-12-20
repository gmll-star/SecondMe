// Temporary browser profile. All pages are local test responses.
const {chromium}=require('playwright');
const readline=require('node:readline');
const {performance}=require('node:perf_hooks');
const wait=ms=>new Promise(resolve=>setTimeout(resolve,ms));

async function run(channel) {
  if(!['msedge','chrome'].includes(channel)) throw Error('Unexpected channel');
  const input=readline.createInterface({input:process.stdin});
  const ctx=await chromium.launchPersistentContext('',{
    channel,headless:false,viewport:null,serviceWorkers:'block',
    args:['--disable-background-networking','--disable-extensions','--window-size=1000,680']
  });
  try {
    ctx.setDefaultTimeout(5000);
    await ctx.route('**/*',route=>route.fulfill({contentType:'text/html',body:'<title>Rate test</title>Second Me local test'}));
    const tabs=[ctx.pages()[0]];
    for(let i=1;i<=12;i++) tabs.push(await ctx.newPage());
    await Promise.all(tabs.map((tab,i)=>tab.goto('https://p'+i+'.test/')));
    await tabs[0].bringToFront();
    const session=await ctx.browser().newBrowserCDPSession();
    const {processInfo}=await session.send('SystemInfo.getProcessInfo');
    console.log(processInfo.find(p=>p.type==='browser').id);
    for await(const line of input){
      if(line==='exit') break;
      if(line==='reset'){
        await tabs[0].bringToFront();
        console.log('ready');
        continue;
      }
      const hz=Number(line), times=[];
      const begin=performance.now();
      let unfocused=0;
      for(let i=1;i<tabs.length;i++){
        const remaining=begin+(i-1)*1000/hz-performance.now();
        if(remaining>0) await wait(remaining);
        await tabs[i].bringToFront();
        times.push(performance.now());
        if(!await tabs[i].evaluate(()=>document.visibilityState==='visible' && document.hasFocus())) unfocused++;
      }
      console.log([unfocused,...times.map(t=>Math.round(t*1000))].join(' '));
    }
  } finally {
    input.close();
    await ctx.close();
  }
}
run(process.argv[2]).catch(e=>{console.error(e);process.exitCode=1;});
