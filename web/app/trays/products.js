import {request} from "../core/rpc.js";

const rpc = (name, args) => request("catalog."+name,args);
const states = {confirmed:"Подтверждено", calculated:"По расчёту", unknown:"Не проверено", incompatible:"Несовместимо"};

function link(url, label) {
  if (!/^https:\/\//i.test(url)) return "";
  return $("<a>").attr({href:url,target:"_blank",rel:"noopener noreferrer"}).text(label);
}

function preview(item) {
  const canvas = $("#product-view").prop("hidden",false)[0];
  const ctx = canvas.getContext("2d");
  const project = ([x,y,z]) => [x-y, (x+y)/2-z];
  const points = item.members.flatMap(m => [project(m.a),project(m.b)]);
  const xs = points.map(p => p[0]), ys = points.map(p => p[1]);
  const left = Math.min(...xs), top = Math.min(...ys);
  const dx = Math.max(...xs)-left, dy = Math.max(...ys)-top;
  const scale = Math.min(350/Math.max(1,dx),150/Math.max(1,dy));
  ctx.clearRect(0,0,canvas.width,canvas.height);
  ctx.strokeStyle="#126a81";
  for (const m of item.members) {
    ctx.lineWidth = Math.max(1,Math.min(12,Math.min(m.h,m.w)*scale));
    ctx.beginPath();
    for (const p of [m.a,m.b]) {
      const [x,y] = project(p);
      ctx.lineTo(210+(x-left-dx/2)*scale,95+(y-top-dy/2)*scale);
    }
    ctx.stroke();
  }
}

export function products(action, operation, build, endpoint) {
  let offset=0, card;
  const filters=$("#product-search");
  const details=$("#product-detail");
  const manufacturer=$("#manufacturer");
  const panel=$("#product-panel");
  const limit=20;

  async function show(uid) {
    const d=await rpc("product",{uid});
    const {accessories}=await rpc("accessories",{uid});
    card=d;
    details.empty().append($("<h3>").text(d.uid+" · "+(d.name || "Наименование не проверено")),
      $("<p>").text([d.series,d.category,d.deviceType,d.material,d.coating].filter(Boolean).join(" · ")),
      $("<p>").text("Ш × В × Д, мм · "+[d.width,d.height,d.length].map(n=>n??"—").join(" × ")),
      link(d.source,"Источник ↗"));
    if (d.description) details.append($("<p>").text(d.description));
    if (/^https:\/\//i.test(d.image)) details.append($("<img>").attr({src:d.image,alt:d.article,referrerpolicy:"no-referrer"}));
    if (!d.verified) details.prepend('<strong class="unverified">Характеристики не проверены</strong>');
    const list=$("<dl>").appendTo(details);
    for (const key of ["angle","radius","thickness","perforated"])
      if (d[key]!=null) list.append($("<dt>").text(key),$("<dd>").text(d[key]));
    for (const p of d.parameters)
      list.append($("<dt>").text(p.key),$("<dd>").text(p.value+" "+p.unit+(p.verified?"":" · не проверено")).toggleClass("unverified",!p.verified));
    for (const rating of d.ratings || [])
      for (const key of ["current","voltage","poles","breakingCapacity","tripCurve","mounting"])
        if (rating[key]!=null) list.append($("<dt>").text(key),$("<dd>").text(rating[key]).toggleClass("unverified",!rating.verified));
    for (const g of d.geometry) details.append(link(g.filePath,"Модель "+g.format+" ↗"));
    for (const [title,lines] of [["Аксессуары",accessories],["Комплектность",d.bom]]) {
      details.append($("<h4>").text(title));
      if (!lines.length) details.append("Нет подтверждённых сведений");
      for (const row of lines) {
        const target=row.target || row.component;
        const note=row.target ? states[row.status] :
          row.quantity+" × "+(row.included?"в комплекте":"для монтажа")+(row.verified?"":" · не проверено");
        $("<div>").append($("<button>").text(target).on("click",action(()=>show(target))),
          $("<span>").text(" "+note+" ").toggleClass("unverified",row.target?row.status!=="confirmed":!row.verified),
          link(row.source,"↗")).appendTo(details);
      }
    }
    $("#product-view").prop("hidden",true);
    $("#product-tools").prop("hidden",!d.active || !d.verified || !d.generator);
    $("#product-wire").prop("hidden",d.family!=="F5" || d.generator!=="straight");
    $("#product-form").val("");
    $("#product-next").prop("disabled",!endpoint()?.point?.uid);
  }

  async function search(page=0) {
    offset=page;
    const args=Object.fromEntries(new FormData(filters[0]));
    const {devices}=await rpc("search",{...args,limit,offset});
    const results=$("#product-results").empty();
    for (const d of devices)
      results.append(new Option(d.article+" · "+(d.name||"Не проверено"),d.uid));
    $("#product-prev").prop("disabled",offset===0);
    $("#product-more").prop("disabled",devices.length<limit);
    $("#product-range").text(devices.length ? (offset+1)+"–"+(offset+devices.length) : "Нет изделий");
    details.empty();
    $("#product-tools,#product-view").prop("hidden",true);
    if (devices.length) await show(devices[0].uid);
  }

  async function open() {
    if (panel.prop("hidden")) return;
    const {catalogs}=await rpc("catalogs");
    manufacturer.empty().append(catalogs.map(c=>new Option(c.name+" · "+c.version,c.code)));
    const groups=await rpc("generators");
    $("#product-generator").empty().append(new Option("Все",""),
      ...[...groups.linear,...groups.fittings,...groups.mounting].map(g=>new Option(g,g)));
    if (catalogs.length) await search();
  }
  async function place(mode) {
    const start=mode==="preview" ? {point:{origin:[0,0,0]}} :
      mode==="next" ? endpoint() : await operation("pick_point",{});
    const form=$("#product-form").val();
    const batch=await request("trays.plan",{...start,uid:card.uid,layer:$("#tray-layer").val(),
      continue:mode==="next",angle:Number($("#product-angle").val()),form:form || undefined,
      radius:Number($("#product-radius").val()),cut:form==="trim"?Number($("#product-cut").val()):undefined,
      mountHeight:Number($("#mount-height").val())});
    preview(batch.items[0]);
    if (mode==="preview") return "Портов · "+batch.items[0].ports.length;
    return build(batch,mode==="next");
  }

  $("#product-toggle").on("click",action(async()=>{
    panel.prop("hidden",!panel.prop("hidden"));
    $("#product-toggle").attr("aria-expanded",!panel.prop("hidden"));
    await open();
  }));
  filters.on("submit",e=>{e.preventDefault();action(()=>search())();});
  manufacturer.on("change",action(()=>search()));
  $("#product-prev").on("click",action(()=>search(offset-limit)));
  $("#product-more").on("click",action(()=>search(offset+limit)));
  $("#product-results").on("change",action(()=>show($("#product-results").val())));
  for (const mode of ["preview","pick","next"])
    $("#product-"+mode).on("click",action(()=>place(mode)));
}
