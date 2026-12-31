// Playwright MCP against the Workbench widget.
async page => {
  page.setDefaultTimeout(5000);
  await page.reload();
  await page.setViewportSize({width:1440,height:1000});
  async function ready() {
    await page.waitForSelector("#trays:not([inert])");
    if (await page.locator("#tray-message.error").count()) throw Error(await page.innerText("#tray-message"));
  }
  async function click(selector) {
    await page.click(selector);
    await ready();
  }
  await click('[data-page="trays"]');
  if (await page.isVisible("#route-panel") || await page.locator("#tray-parts").count()) throw Error("duplicate selector");
  if (await page.locator("#product-results > details").count() < 3) throw Error("families");
  await click(".paging button:last-child");
  if (!(await page.innerText(".paging")).includes("21–")) throw Error("branch pagination");
  await click("#product-results summary:text-is('S5')");
  await click("#product-results details:has(> summary:text-is('S5')) summary:text-is('Лотки')");
  await click("#product-results details:has(> summary:text-is('S5')) .branch:visible");
  if (!(await page.innerText("#product-detail")).includes("S5")) throw Error("branch selection");
  await page.selectOption("#manufacturer","EQUIPMENT");
  await ready();
  await page.waitForSelector('[name="voltage"]');
  await page.selectOption("#manufacturer","DKC");
  await ready();
  const search=async text=>{
    await page.fill('#product-search [name="search"]',text);
    await click("#product-search button");
  };
  await search("LX8304K");
  if (await page.isVisible("#product-tools")) throw Error("unchecked product");
  if (!(await page.innerText("#product-detail")).includes("не проверено × не проверено")) throw Error("unknown dimensions");
  await search("35262");
  await page.evaluate(()=>{
    Object.defineProperty(navigator,"clipboard",{configurable:true,value:{
      writeText:async url=>window.copied=url
    }});
  });
  const links=page.locator("#product-detail a");
  if (await links.count()<3) throw Error("missing supplier links");
  for (const link of [links.first(),page.locator(".related a").first(),links.last()]) {
    await page.evaluate(()=>window.copied=null);
    await link.locator("..").getByRole("button",{name:"Скопировать ссылку"}).click();
    if (await page.evaluate(()=>window.copied)!==await link.getAttribute("href")) throw Error("copy link");
  }
  await page.evaluate(()=>delete navigator.clipboard);
  const elbow=page.locator(".accessory").filter({hasText:"DKC:36002"});
  if (!(await elbow.innerText()).includes("90°")) throw Error("missing description");
  await elbow.hover();
  await page.waitForSelector("#product-hint canvas:visible");
  if (!(await page.innerText("#product-detail h3")).includes("35262")) throw Error("hover selected part");
  await page.screenshot({path:"docs/screenshots/trays.png"});
  await page.keyboard.press("Escape");
  if (await page.isVisible("#product-hint")) throw Error("stale hint");
  await page.mouse.move(0,0);
  await elbow.focus();
  await page.waitForSelector("#product-hint canvas:visible");
  await page.keyboard.press("Escape");
  await page.setViewportSize({width:375,height:780});
  for (const id of ["35262600","FC15010"]) {
    await page.locator(".accessory").filter({hasText:id}).hover();
    await page.waitForSelector("#product-hint canvas:visible");
    if (await page.evaluate(()=>document.body.scrollWidth>innerWidth)) throw Error("narrow viewport");
    await page.keyboard.press("Escape");
  }
  await page.setViewportSize({width:1440,height:1000});
  await click("#product-preview");
  await click("#product-pick");
  await elbow.click();
  await ready();
  await click("#product-next");
  const row=page.locator("#tray-grid .tabulator-row").filter({hasText:"CM010610"});
  if (await row.locator('[tabulator-field="total"]').innerText()!=="0") throw Error("duplicate purchase");
  await page.locator("#product-panel").screenshot({path:"docs/screenshots/products.png"});
  const [download] = await Promise.all([page.waitForEvent("download"),click("#tray-export")]);
  if (await download.failure()) throw Error("Excel");
  await search("35262600");
  await page.fill("#product-wall","0.7");
  await click("#product-preview");
  await search("35262");
  await click("#product-pick");
  await search("FC15010");
  await click("#product-preview");
  await click("#product-next");
  await search("FC5010");
  await click("#product-next");
  await page.selectOption("#product-form","turn_h");
  await page.fill("#product-radius","150");
  await click("#product-preview");
  return "OK";
}
