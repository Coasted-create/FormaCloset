// Optional offline browser check. Requires playwright-core and installed Edge or Chrome.
const { chromium } = require('playwright-core');
const { pathToFileURL } = require('node:url');
const path = require('node:path');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const filename=path.resolve(__dirname,'../artifacts/private/FormaCloset-Tour.html');
const executablePath = [process.env.EDGE_PATH, process.env['ProgramFiles(x86)']+'\\Microsoft\\Edge\\Application\\msedge.exe', process.env.ProgramFiles+'\\Google\\Chrome\\Application\\chrome.exe'].find(s=>s && fs.existsSync(s));
(async()=>{
 const browser=await chromium.launch({executablePath,headless:true,args:['--disable-background-networking']});
 try {
  const page=await browser.newPage({viewport:{width:1450,height:975},offline:true});
  const errors=[];
  page.on('pageerror',e=>errors.push(String(e)));
  await page.goto(pathToFileURL(filename).href);
  await page.locator('#steps button').first().waitFor({timeout:4000});
  assert.equal(await page.locator('#steps button').count(),19);
  const check=async(i)=>{
    const state=await page.evaluate(async()=>{
       const image = document.querySelector('#screen');
       await image.decode();
       return [document.querySelector('#step').textContent, image.naturalWidth,document.body.scrollWidth <= innerWidth+1];
    });
    assert.equal(parseInt(state[0]),i);
    assert.ok(state[1]>750 && state[2],state);
  };
  await check(1);
  await page.locator('button[title="Show Color"]').click();
  await check(2);
  await page.locator('button[title="Show Details"]').click();
  await check(3);
  await page.locator('button[title="Show Option A"]').click();
  await check(6);
  await page.locator('button[title="Show Studio"]').click();
  await check(13);
  await page.locator('button[title="Show Options"]').click();
  await check(14);
  await page.locator('button[title="Show Toggles"]').click();
  await check(15);
  await page.locator('button[title="Show Studio"]').click();
  await page.locator('button[title="Show Option A"]').click();
  await check(6);
  await page.screenshot({path:path.resolve(__dirname,'../.local/tour-desktop.png'),fullPage:true});
  await page.locator('button[title="Show Option B"]').click();
  await check(8);
  await page.locator('button[title="Show Try on"]').click();
  await check(9);
  for (const [label,number] of [['Priorities',17],['Protection',18],['Normalize',19]]) {
    await page.locator('button[title="Show '+label+'"]').click();
    await check(number);
  }
  await page.locator('#steps button').nth(8).click();
  await check(9);
  await page.locator('button[title="Show Decision"]').click();
  await check(10);
  for(const [width,height] of [[1440,810],[390,844]]){
   await page.setViewportSize({width,height});
   await page.locator('#steps button').first().click();
   for(let i=1;i<=19;i++){
    await check(i);
    await page.keyboard.press('ArrowRight');
   }
   await page.locator('#language').click();
   assert.deepEqual(errors,[]);
  }
  console.log('PASS offline tour, 38 language views, priorities, protection, normalization, mobile, desktop, color search, choice B and Keep review');
 } finally {await browser.close();}
})().catch(err=>{console.error(err);process.exitCode=1;});
