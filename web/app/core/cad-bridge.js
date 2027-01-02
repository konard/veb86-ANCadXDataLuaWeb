import {request} from "./rpc.js";

export function getSelectionState(revision) {
  return request("XDW_GET_SELECTION_STATE", {revision});
}

export function selectInDrawing(handles, options = {}) {
  return request("XDW_SELECT_IN_DWG", {...options, handles});
}
