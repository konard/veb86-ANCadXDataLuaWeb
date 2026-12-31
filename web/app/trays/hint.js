import {request} from "../core/rpc.js";

const hint = $("#product-hint");
let timer, current;

export function dismiss() {
  clearTimeout(timer);
  current = null;
  hint.prop("hidden",true).empty();
}

function position(button) {
  const box = button.getBoundingClientRect();
  const width = hint.outerWidth(), height = hint.outerHeight();
  const left = box.right + width + 16 < innerWidth ? box.right + 8 : box.left - width - 8;
  const top = left >= 8 ? box.top : box.bottom + 8;
  hint.css({left:Math.max(8,left),top:Math.max(8,Math.min(top,innerHeight-height-8))});
}

export function attachHint(button, row, caption, preview, tray) {
  button.on("mouseenter focus", () => {
    dismiss();
    const token = current = {};
    timer = setTimeout(async () => {
      if (!button[0].matches(":hover, :focus") || !button.is(":visible")) return;
      const canvas = $('<canvas width="420" height="190" hidden>');
      const note = $("<small>").text("Подготовка схемы…");
      hint.append($("<strong>").text(caption),canvas,note).prop("hidden",false);
      position(button[0]);
      try {
        if (!row.verified || !row.active || !row.generator) throw Error();
        const {items} = await request("trays.plan",{
          uid:row.target, previewOnly:true, point:{origin:[0,0,0]}, layer:$("#tray-layer").val(),
          angle:45, inlet:tray.width, mountHeight:tray.height, wallThickness:tray.thickness
        });
        if (current !== token) return;
        preview(items[0],canvas[0]);
        note.text("Расчётная модель · геометрия не проверена");
        if (items[0].xdata?.TRAY_ProjectWall)
          note.append(" · Для примера взята толщина лотка "+tray.thickness+" мм");
      } catch {
        if (current !== token) return;
        if (/^https:\/\//i.test(row.image)) {
          canvas.replaceWith($("<img>").attr({src:row.image,alt:caption,referrerpolicy:"no-referrer"}));
          note.text("Изображение из каталога");
        } else {
          note.text(row.generator && row.verified ? "Для схемы откройте карточку и задайте параметры." : "Схема недоступна");
        }
      }
      position(button[0]);
    },250);
  }).on("mouseleave blur click",dismiss);
}

document.addEventListener("scroll",() => { if (!hint.prop("hidden")) dismiss(); },true);
window.addEventListener("resize",dismiss);
document.addEventListener("keydown",e => { if (e.key === "Escape") dismiss(); });
