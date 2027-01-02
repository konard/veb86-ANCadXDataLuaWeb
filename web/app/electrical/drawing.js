import {request, pending} from "../core/rpc.js";
import {selectInDrawing} from "../core/cad-bridge.js";
import {followSelection, highlightRows} from "../shared/selection.js";

let follower;
export function followDrawing() {
  follower = followSelection(current, (matches, state) => {
    if (state && grid?.getSelectedRows().length) grid.deselectRow();
    highlightRows(grid, matches);
    const tree = $("#tree").jstree(true);
    if (!tree) return;
    if (state && tree.get_selected().length) tree.deselect_all(true);
    $("#tree .jstree-node").each(function () {
      this.classList.toggle("cad-selected", !this.closest(".jstree-hidden") && matches(tree.get_node(this).data));
    });
  });
  return () => {
    clearTimeout(selectionTimer);
    follower.stop();
    follower = null;
  };
}

const views = pending;
let busy = false;
let grid;
let selectionTimer;
let scope = "modelspace";
const current = () => views.get($("#profile").val());

function controls() {
  const view = current();
  const pending = view?.pendingUpdatesCount || 0;
  $("#pending").text(pending);
  $("#write").prop("disabled", busy || !pending);
  $("#save").prop("disabled", busy || !view);
  $("#export").prop("disabled", busy || !view?.sheet);
  $("#profile, #sync, button[data-scope]").prop("disabled", busy || !$("#profile").val());
  $("button[data-scope]").each(function () { $(this).attr("aria-pressed", this.dataset.scope === scope); });
  $("#grid, #tree, #tabs").toggleClass("busy", busy);
}

function rpc(name, parameters, apply) {
  return run(() => request("XDW_" + name, parameters), apply, name === "UPDATE_STATE");
}

async function run(send, apply, restoreGrid = false) {
  if (busy) return;
  busy = true;
  controls();
  const status = $("#status").removeClass("error").text("Выполняется…");
  try {
    status.text(apply(await send()));
  } catch (error) {
    if (error instanceof TypeError) $("#connection").removeClass("live").text("Проверьте сервер");
    status.addClass("error").text(error.message);
    if (restoreGrid) renderGrid();
  } finally {
    busy = false;
    controls();
  }
}

function session() {
  return {profile: $("#profile").val(), session: current().session};
}

function select(handles) {
  if (handles?.length) run(() => selectInDrawing(handles, {...session(), zoom: true}),
    result => "Выделено в DWG · " + result.selected);
}

function show(result) {
  result.sheet = current()?.sheet;
  result.scope = current()?.scope;
  views.set($("#profile").val(), result);
  render();
  return result.pendingUpdatesCount ? "Изменений в памяти · " + result.pendingUpdatesCount : "Данные прочитаны";
}

function renderGrid() {
  clearTimeout(selectionTimer);
  const view = current();
  if (grid) grid.destroy();
  grid = null;
  $("#grid, #tabs, #hint").empty();
  if (!view?.ui.tables.length) {
    follower?.refresh();
    $("<p>").text(view ? "Нет таблиц" : "Выберите профиль и нажмите «Прочитать DWG».").appendTo("#grid");
    return;
  }
  const sheet = view.ui.tables.find(t => t.id === view.sheet) || view.ui.tables[0];
  view.sheet = sheet.id;
  for (const t of view.ui.tables) {
    $("<button>").text(t.title).append($("<span>").text(t.rows.length)).appendTo("#tabs")
      .attr("aria-pressed", t === sheet).on("click", () => { view.sheet = t.id; renderGrid(); });
  }
  const columns = sheet.columns.map(c => {
    const editable = ["input", "number", "tickCross"].includes(c.editor);
    return {
      field: c.field, title: $("<span>").text(c.title).html(), minWidth: 105,
      editor: editable ? c.editor : false, cssClass: editable ? "editable" : "",
      formatter: "plaintext", headerSort: true
    };
  });
  // Keep the last server response unchanged if Lua rejects the edit.
  grid = new Tabulator("#grid", {
    data: structuredClone(sheet.rows), columns, layout: "fitColumns", height: "100%",
    placeholder: "Нет объектов", nestedFieldSeparator: false, editTriggerEvent: "dblclick"
  });
  grid.on("tableBuilt", () => follower?.refresh());
  // Let a double-click start editing before dispatching a selection request.
  grid.on("cellEditing", () => clearTimeout(selectionTimer));
  grid.on("rowClick", (event, row) => {
    clearTimeout(selectionTimer);
    if (event.detail > 1 || row.getElement().querySelector(".tabulator-editing")) return;
    if (!follower) {
      grid.deselectRow();
      row.select();
    }
    selectionTimer = setTimeout(() => select(row.getData().handles), 320);
  });
  grid.on("cellEdited", cell => rpc("UPDATE_STATE", {...session(), entityId: cell.getRow().getData().id,
    field: cell.getField(), value: cell.getValue()}, show));
  $("#hint").text("Щелчок по строке выделяет объекты в DWG" +
    (columns.some(c => c.editor) ? " · Двойной щелчок по ячейке с карандашом открывает редактор" : ""));
}

function render() {
  const view = current();
  const tree = $("#tree");
  if (tree.jstree(true)) tree.jstree("destroy");
  $("#search").val("");
  const nodes = (items, depth = 0) => items.map((node, i) => ({
    text: node.text, data: node.handles, state: {opened: depth === 0 || (depth === 1 && i === 0)},
    children: nodes(node.children || [], depth + 1)
  }));
  tree.on("ready.jstree after_open.jstree after_close.jstree search.jstree clear_search.jstree", () => follower?.refresh());
  tree.off("select_node.jstree").one("ready.jstree", () => {
    if ($("#search").val()) $("#search").trigger("input");
  }).jstree({core: {data: nodes(view?.ui.tree || []), force_text: true, multiple: false,
    themes: {dots: false}}, plugins: ["search", "wholerow"], search: {show_only_matches: true}})
    .on("select_node.jstree", (_, info) => {
      select(info.node.data);
      if (follower) info.instance.deselect_all(true);
    });
  const diagnostics = view?.ui.diagnostics || [];
  $("#count").text(diagnostics.length);
  $(".diagnostics").toggleClass("warn", !!diagnostics.length);
  $("#messages").empty().text(view ? (diagnostics.length ? "" : "Замечаний нет") : "Нет данных");
  diagnostics.forEach(text => $("<div>").text(text).appendTo("#messages"));
  renderGrid();
  controls();
}

$("#search").on("input", function () { $("#tree").jstree(true)?.search(this.value); });
$("button[data-scope]").on("click", function () { scope = this.dataset.scope; controls(); });
$("#profile").on("change", function () {
  const custom = this.selectedOptions[0]?.dataset.widget === "true";
  $("#custom").prop("hidden", !custom).attr("href", "profiles/" + this.value + "/index.html");
  $("#status").empty();
  scope = current()?.scope || "modelspace";
  render();
});
$("#sync").on("click", () => {
  if (current()?.pendingUpdatesCount && !confirm("Заменить изменения в памяти данными чертежа?")) return;
  rpc("SYNC_FROM_DWG", {profile: $("#profile").val(), scope}, result => {
    const message = show(result);
    result.scope = scope;
    return message;
  });
});
$("#write").on("click", () => rpc("WRITE_TO_DWG", session(), result => {
  current().pendingUpdatesCount = 0;
  return "Записано объектов · " + result.updatedEntities;
}));
$("#save").on("click", () => rpc("SAVE_SNAPSHOT", session(), result => "Сохранён снимок " + result.path));
$("#export").on("click", () => rpc("EXPORT_XLSX", {...session(), sheet: current().sheet}, result => {
  const link = document.createElement("a");
  link.download = "";
  link.href = result.downloadUrl;
  link.click();
  return "Отчёт сформирован";
}));
rpc("GET_PROFILES", {}, result => {
  result.profiles.forEach(p => $("<option>").val(p.id).text(p.title).attr("data-widget", p.widget).appendTo("#profile"));
  $("#profile").trigger("change");
  return result.profiles.length ? "" : "Профили не найдены";
});
