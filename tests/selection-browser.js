// Playwright MCP on the built widget. Mock CAD, keep the real tree, grid and shell.
async page => {
  page.setDefaultTimeout(5000);
  let revision = 1, handles = ["ab","FF"], document = "first";
  let unavailable = false, polls = 0, reads = 0, reverse = 0, edits = 0;
  const table = {id:"sheet", title:"Sheet", columns:[{field:"name",title:"Name",editor:"input"}],
    rows:[{id:"1", name:"Cable", handles:["AB","AC"]},{id:"2",name:"Tray",handles:["DE"]}]};
  const view = {session:"session",document,ui:{tables:[table],diagnostics:[],
    tree:[{text:"Group",handles:["AB"],children:[{text:"Item",handles:["DE"]}]}]}};
  const mock = async route => {
    const {command,parameters} = route.request().postDataJSON();
    let result = {};
    switch (command) {
      case "XDW_GET_PROFILES": result = {profiles:[{id:"electrical",title:"Test"}]}; break;
      case "XDW_SYNC_FROM_DWG": reads++; result = view; break;
      case "XDW_GET_SELECTION_STATE":
        polls++;
        if (unavailable) return route.fulfill({json:{status:"error",error:{code:"Нет активного документа."}}});
        result = parameters.revision === revision ? {revision} : {revision,handles,document};
        break;
      case "XDW_SELECT_IN_DWG":
        reverse++;
        handles = parameters.handles;
        revision++;
        result = {selected:handles.length};
        break;
      case "XDW_UPDATE_STATE":
        edits++;
        table.rows[0].name = parameters.value;
        result = {...view,pendingUpdatesCount:1};
        break;
    }
    await route.fulfill({json:{status:"ok",result}});
  };
  await page.route("**/rpc", mock);
  try {
    await page.reload();
    await page.click("#sync");
    const cell = page.locator("#grid .tabulator-cell").first();
    await cell.waitFor();
    if (polls) throw Error("polling by default");
    await page.check("#cad-sync");
    await page.waitForSelector("#grid .cad-selected");
    await page.waitForSelector("#tree .cad-selected");
    await page.waitForSelector("#cad-missing:not(:empty)");
    await cell.dblclick();
    const input = cell.locator("input");
    await input.fill("Unsaved");
    handles = []; revision++;
    await page.waitForSelector(".cad-selected",{state:"detached"});
    if (await input.inputValue() !== "Unsaved") throw Error("lost editor");
    await input.press("Enter");
    await page.waitForFunction(() => document.querySelector("#pending").textContent === "1");
    handles = ["DE"]; revision++;
    await page.waitForSelector("#grid .cad-selected:has-text('Tray')");
    await page.waitForSelector("#tree .cad-selected > a:has-text('Item')");
    if (reads !== 1 || reverse || edits !== 1) throw Error("feedback or reload");
    await page.click('[data-page="designer"]');
    if (await page.locator(".cad-selected").count()) throw Error("inactive view");
    await page.click('[data-page="drawing"]');
    await page.waitForSelector("#grid .cad-selected:has-text('Tray')");
    await cell.click();
    await page.waitForSelector("#grid .cad-selected:has-text('Unsaved')");
    await page.click("#tree a:has-text('Item')");
    await page.waitForSelector("#grid .cad-selected:has-text('Tray')");
    if (reverse !== 2 || reads !== 1 || !await page.isEnabled("#write")) throw Error("reverse or pending");
    await page.click('[data-page="trays"]');
    await page.click("#tray-all");
    await page.waitForSelector("#tray-grid .cad-selected:has-text('Tray')");
    handles = ["AC"]; revision++;
    await page.waitForSelector("#tray-grid .cad-selected:has-text('Unsaved')");
    if (await page.locator("#drawing .cad-selected").count() || reads !== 2 || reverse !== 2)
      throw Error("tray subscription");
    unavailable = true;
    await page.waitForSelector("#cad-error:not(:empty)");
    await page.waitForSelector(".cad-selected",{state:"detached"});
    unavailable = false;
    await page.waitForSelector("#tray-grid .cad-selected");
    document = "other"; revision++;
    await page.waitForSelector(".cad-selected",{state:"detached"});
    await page.uncheck("#cad-sync");
    const stopped = polls;
    await page.waitForTimeout(650);
    if (stopped !== polls) throw Error("still polling");
    return {polls,reads,reverse,edits};
  } finally {
    await page.unroute("**/rpc", mock);
  }
}
