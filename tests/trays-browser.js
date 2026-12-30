// Playwright MCP against the Workbench widget.
async page => {
  page.setDefaultTimeout(5000);
  await page.reload();
  async function click(selector) {
    await page.click(selector);
    await page.waitForSelector("#trays:not([inert])");
    if (await page.locator("#tray-message.error").count()) throw Error(await page.innerText("#tray-message"));
  }
  await click('[data-page="trays"]');
  await page.selectOption("#tray-coat","Сендзимир");
  await click("#tray-parts button:nth-child(6)");
  await click("#tray-pick");
  await page.selectOption("#tray-port","1");
  await click("#tray-parts button:first-child");
  await click("#tray-next");
  await page.getByText("IEK Demo-P",{exact:true}).waitFor();
  await page.selectOption("#tray-coat","ZL");
  await page.selectOption("#tray-edge","1");
  await click("#tray-read");
  if (!(await page.innerText("#tray-preview")).includes("Спуск EKF")) throw Error("edge orientation");
  await page.selectOption("#tray-coat","HDZ");
  await page.selectOption("#tray-edge","0");
  if (await page.isEnabled("#tray-build")) throw Error("stale preview");
  await click("#tray-read");
  await click("#tray-build");
  await page.fill("#tray-reserve","20");
  await page.press("#tray-reserve","Tab");
  await page.waitForSelector("#trays:not([inert])");
  if (await page.locator('#tray-grid .tabulator-row [tabulator-field="total"]').first().innerText() !== "8")
    throw Error("reserve");
  const [download] = await Promise.all([page.waitForEvent("download"),click("#tray-export")]);
  if (await download.failure()) throw Error("Excel");
  await page.setViewportSize({width: 1440,height:1000});
  await page.screenshot({path:"docs/screenshots/trays.png",fullPage:true});
  return "OK";
}
