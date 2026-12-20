// Driven by Tests.TestBrowserTabs. Playwright owns the temporary browser profile.
const {chromium}=require("playwright");
const readline=require("node:readline");

async function run(channel) {
  if(!["msedge","chrome"].includes(channel) || process.env.SECONDME_TAB_TEST!==channel)
    throw Error("Run from test.ps1 -BrowserTabs");
  const input=readline.createInterface({input:process.stdin});
  const ctx=await chromium.launchPersistentContext("",{
    channel,headless:false,viewport:null,serviceWorkers:"block",
    args:["--disable-extensions","--disable-background-networking","--window-size=960,680"]
  });
  try {
    ctx.setDefaultTimeout(5000);
    await ctx.route("**/*",route=>route.fulfill({contentType:"text/html",
      body:"<title>Second Me local test</title><main>Offline test page</main>"}));
    const first=ctx.pages()[0];
    const same=await ctx.newPage(), other=await ctx.newPage();
    await first.goto("https://one.test/a?private-param=1");
    await same.goto("https://one.test/b");
    await other.goto("https://two.test/");
    await first.bringToFront();
    const session=await ctx.browser().newBrowserCDPSession();
    const pid=(await session.send("SystemInfo.getProcessInfo")).processInfo.find(x=>x.type==="browser").id;
    console.log(pid);
    for await (const command of input) {
      switch(command) {
        case "details":
          await first.reload();
          await first.goto("https://one.test/search?q=private-param");
          await first.goBack();
          await first.goForward();
          break;
        case "same": await same.bringToFront(); break;
        case "other": await other.bringToFront(); break;
        case "navigate": await other.goto("https://three.test/private-param"); break;
        case "paused": await other.goto("https://paused.test/"); break;
        case "first": await first.bringToFront(); break;
        case "exit": return;
        default: throw Error("Unknown step: "+command);
      }
      console.log(command);
    }
  } finally {
    input.close();
    await ctx.close();
  }
}
run(process.argv[2]).catch(error=>{console.error(error);process.exitCode=1;});
