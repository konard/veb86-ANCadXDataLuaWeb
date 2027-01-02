import {subscribe} from "../core/selection-manager.js";

// Match the handles exposed by a view without selecting rows or firing widget events.
export function followSelection(view, paint) {
  let state;
  function refresh() {
    const missing = new Set(state?.handles.map(h => h.toUpperCase()));
    const selected = state?.document === view()?.document ? new Set(missing) : new Set();
    function matches(handles) {
      let found = false;
      for (const handle of handles || []) {
        const key = handle.toUpperCase();
        if (selected.has(key)) {
          missing.delete(key);
          found = true;
        }
      }
      return found;
    }
    paint(matches, state);
    $("#cad-missing").text(missing.size ? "Не отображается в текущем разделе · " + missing.size : "");
  }
  const unsubscribe = subscribe(next => {
    state = next;
    refresh();
  });
  return {refresh, stop() {
    unsubscribe();
    state = null;
    refresh();
  }};
}

// Avoid materializing off-screen Tabulator elements for unmatched rows.
const highlighted = new WeakMap();
export function highlightRows(grid, matches) {
  if (!grid) return;
  const previous = highlighted.get(grid) || [];
  for (const row of previous) row.getElement().classList.remove("cad-selected");
  const rows = grid.getRows().filter(row => matches(row.getData().handles));
  for (const row of rows) row.getElement().classList.add("cad-selected");
  highlighted.set(grid, rows);
}
