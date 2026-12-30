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
  await click("#product-toggle");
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
  await click("#product-preview");
  await click("#product-pick");
  await click('#product-detail button:text-is("DKC:36002")');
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
