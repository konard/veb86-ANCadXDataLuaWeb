import {trays, followTrays} from "../trays/index.js";
import {followDrawing} from "../electrical/drawing.js";
import {catalog} from "../catalog/index.js";
import {designer} from "../panel-designer/index.js";

import {synchronize} from "./selection-manager.js";

const followers = {drawing: followDrawing, trays: followTrays};
let stop;
function activateSelection() {
  stop?.();
  const page = $("nav button[aria-pressed=true]").data("page");
  stop = $("#cad-sync").prop("checked") ? followers[page]?.() : null;
}

$("#cad-sync").on("change", function () {
  $("#cad-error").empty();
  activateSelection();
  synchronize(this.checked, message => $("#cad-error").text(message));
}).trigger("change");

designer();
$("nav button").on("click", function () {
  $("nav button").attr("aria-pressed", false);
  $(this).attr("aria-pressed", true);
  $("main").prop("hidden", true);
  $("#" + this.dataset.page).prop("hidden", false);
  activateSelection();
  $(".drawing-action").toggle(this.dataset.page === "drawing");
  if (this.dataset.page === "catalog") catalog();
  if (this.dataset.page === "trays") trays();
  if (this.dataset.page === "drawing") window.dispatchEvent(new Event("resize"));
});
