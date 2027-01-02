import {getSelectionState} from "./cad-bridge.js";

const listeners = new Set();
let current = null;
let timer, polling = false, generation = 0;

export function selection() {
  return current;
}

export function subscribe(listener) {
  listeners.add(listener);
  listener(current);
  return () => listeners.delete(listener);
}

function publish(state) {
  current = state;
  for (const listener of listeners) listener(state);
}

export function synchronize(enabled, reportError) {
  clearInterval(timer);
  const run = ++generation;
  if (!enabled) {
    publish(null);
    return;
  }

  async function poll() {
    if (polling) return;
    polling = true;
    try {
      const state = await getSelectionState(current?.revision);
      if (run !== generation) return;
      reportError("");
      if (state.revision !== current?.revision) {
        publish(Object.freeze({...state, handles: Object.freeze(state.handles)}));
      }
    } catch (error) {
      if (run !== generation) return;
      // The last document may have closed. Fetch a full snapshot on recovery.
      if (current) publish(null);
      reportError(error.message);
    } finally {
      polling = false;
    }
  }
  poll();
  timer = setInterval(poll, 300);
}
