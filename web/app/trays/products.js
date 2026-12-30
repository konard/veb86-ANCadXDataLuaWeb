import {request} from "../core/rpc.js";

const rpc = (name, args) => request("catalog."+name,args);
const states = {confirmed:"Подтверждено", calculated:"По расчёту", unknown:"Не проверено", incompatible:"Несовместимо"};

function link(url, label) {
  if (!/^https:\/\//i.test(url)) return "";
  return $("<a>").attr({href:url,target:"_blank",rel:"noopener noreferrer"}).text(label);
}

const labels = {
  bodyWidth:"Ширина вставки",bodyHeight:"Высота вставки",reduction:"Сужение",shape:"Форма",straight:"Прямой лоток",cover:"Крышка",divider:"Перегородка",connector:"Соединитель",plate:"Пластина",
  extension:"Расширитель",end_cap:"Заглушка",elbow_h45:"Горизонтальный 45°",elbow_h90:"Горизонтальный 90°",
  elbow_v_inner:"Внутренний",elbow_v_outer:"Внешний",elbow_v_up:"Подъём",elbow_v_down:"Спуск",
  adjustable_elbow:"Изменяемый угол",hinge_elbow:"Шарнирный угол",tee_h:"Т-ответвитель",
  tee_v:"Вертикальный Т",cross:"Крестовина",reducer:"Редукция",transition:"Переходник",
  fitting_cover:"Фасонная крышка",support:"Опора",bracket:"Кронштейн",hanger:"Подвес",
  fastener:"Крепёж",cable_bend_limiter:"Ограничитель изгиба",holder:"Держатель",marker:"Маркировка",
  washer:"Шайба",screw:"Винт",angle:"Угол, °",radius:"Радиус, мм",thickness:"Толщина, мм",
  perforated:"Перфорация",connectionType:"Соединение",profile:"Профиль",tail:"Вылет",wireDiameter:"Диаметр",
  meshPitch:"Шаг сетки",meshWidth:"Ячейка",width2:"Ширина выхода",rungPitch:"Шаг траверс",
  rungWidth:"Ширина траверс",rungThickness:"Толщина траверс",maxAngle:"Предельный угол",roll:"Разворот"
};

// Project the member axes returned by Lua. Only the viewing transform lives here.
function preview(item) {
  const canvas = $("#product-view").prop("hidden",false)[0];
  const ctx = canvas.getContext("2d");
  const project = ([x,y,z]) => [x-y, (x+y)/2-z];
  const faces=[];
  for (const m of item.members) {
    const [x,y,z]=m.b.map((v,i)=>v-m.a[i]);
    const [u,v,w]=m.up;
    const side=[v*z-w*y,w*x-u*z,u*y-v*x];
    const half=side.map(n=>n*m.w/(2*Math.hypot(...side)));
    const points=[];
    const corners=m.corners || [m.a,m.b].flatMap(axis=>[-1,1].map(sign=>axis.map((n,i)=>n+sign*half[i])));
    for (const axis of corners)
      for (const top of [-1,1])
        points.push(axis.map((n,i)=>n+top*m.h*m.up[i]/2));
    for (const [idx,indices] of [[0,1,3,2],[4,5,7,6],[0,1,5,4],[2,3,7,6],[1,3,7,5],[0,2,6,4]].entries()) {
      const corners=indices.map(i=>points[i]);
      faces.push({points:corners.map(project),depth:corners.flat().reduce((a,b)=>a+b,0),
        fill:["#6496a7","#6496a7","#368198","#368198","#a6d6df","#a6d6df"][idx]});
    }
  }
  const points=faces.flatMap(f=>f.points);
  const xs=points.map(p=>p[0]), ys=points.map(p=>p[1]);
  const left=Math.min(...xs), top=Math.min(...ys);
  const dx=Math.max(...xs)-left, dy=Math.max(...ys)-top;
  const scale=Math.min(380/Math.max(1,dx),160/Math.max(1,dy));
  ctx.clearRect(0,0,canvas.width,canvas.height);
  ctx.strokeStyle="#145069";
  ctx.lineWidth=0.6;
  for (const face of faces.sort((a,b)=>a.depth-b.depth)) {
    ctx.beginPath();
    for (const [x,y] of face.points)
      ctx.lineTo(210+(x-left-dx/2)*scale,95+(y-top-dy/2)*scale);
    ctx.closePath();
    ctx.fillStyle=face.fill;
    ctx.fill();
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
      $("<p>").text("Ш × В × Д, мм · "+[d.width,d.height,d.length].map(n=>n??"не проверено").join(" × ")),
      link(d.source,"Источник ↗"));
    if (d.description) details.append($("<p>").text(d.description));
    if (/^https:\/\//i.test(d.image)) details.append($("<img>").attr({src:d.image,alt:d.article,referrerpolicy:"no-referrer"}));
    if (!d.verified) details.prepend('<strong class="unverified">Характеристики не проверены</strong>');
    const list=$("<dl>").appendTo(details);
    for (const key of ["angle","radius","thickness","perforated"])
      if (d[key]!=null) list.append($("<dt>").text(labels[key]),$("<dd>").text(key==="perforated"?(d[key]?"Да":"Нет"):d[key]));
    for (const p of d.parameters)
      list.append($("<dt>").text(labels[p.key] || p.key),$("<dd>").text(p.value+" "+p.unit+(p.verified?"":" · не проверено")).toggleClass("unverified",!p.verified));
    for (const rating of d.ratings || [])
      for (const key of ["current","voltage","poles","breakingCapacity","tripCurve","mounting"])
        if (rating[key]!=null) list.append($("<dt>").text(key),$("<dd>").text(rating[key]+(rating.verified?"":" · Не проверено")).toggleClass("unverified",!rating.verified));
    for (const g of d.geometry) details.append(link(g.filePath,"Модель "+g.format+(g.verified?"":" · не проверено")+" ↗"));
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
    const wire=d.family==="F5" || d.parameters.some(p=>p.key==="profile" && p.verified && p.value==="wire");
    $("#product-wire").prop("hidden",!wire || d.generator!=="straight");
    $("#product-wall").val("").closest("label").prop("hidden",d.generator!=="extension" || !!d.thickness);
    const modes=[...new Set(d.joints.filter(r=>r.verified).map(r=>r.connection))];
    $("#product-connection").empty().append(new Option("По карточке",""),
      ...modes.map(m=>new Option(m,m))).closest("label").prop("hidden",!modes.length);
    if (d.joints.length) {
      details.append("<h4>Расход на стык одинаковых секций</h4>");
      for (const r of d.joints)
        $("<div>").text(r.connection+" · "+r.quantity+" × "+r.component+(r.verified?" ":" · Не проверено "))
          .toggleClass("unverified",!r.verified).append(link(r.source,"↗")).appendTo(details);
    }
    if (d.forming.length) details.append("<h4>Расход при формировании</h4>");
    for (const r of d.forming) {
      const label=$("#product-form option").filter((_,option)=>option.value===r.form).text();
      $("<div>").text((label||r.form)+" · "+r.quantity+" × "+r.component+(r.verified?" ":" · Не проверено "))
        .toggleClass("unverified",!r.verified).append(link(r.source,"↗")).appendTo(details);
    }
    $("#product-form").val("");
    $("#product-angle").closest("label").prop("hidden",!["adjustable_elbow","hinge_elbow"].includes(d.generator) && !wire);
    $("#product-inlet").closest("label").prop("hidden",!d.parameters.some(p=>p.key==="reduction"));
    $("#mount-height").closest("label").prop("hidden",d.generator!=="fitting_cover" || !!d.height);
    $("#product-results").val(d.uid);
    const adapter=d.parameters.some(p=>p.key==="inletProfiles");
    if (adapter) details.append("<p>Для переходника сначала постройте подходящий входной лоток.</p>");
    $("#product-pick").prop("disabled",adapter);
    $("#product-preview").prop("disabled",adapter && !endpoint()?.point?.uid);
    $("#product-next").prop("disabled",!endpoint()?.point?.uid);
  }

  async function search(page=0) {
    offset=page;
    const args=Object.fromEntries(new FormData(filters[0]));
    args.ratings={};
    for (const key of ["current","voltage","poles"]) {
      if (args[key]) args.ratings[key]=Number(args[key]);
      delete args[key];
    }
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

  async function changeCatalog() {
    const fields=await rpc("filters",{manufacturer:manufacturer.val()});
    filters.find("input").val("");
    filters.find("datalist").remove();
    for (const [key,values] of Object.entries(fields)) {
      const id="options-"+key;
      filters.find("[name="+key+"]").attr("list",id);
      $("<datalist>").attr("id",id).append(values.map(v=>new Option(v,v))).appendTo(filters);
    }
    const electrical=manufacturer.find(":selected").data("kind")==="equipment";
    filters.find("[name=current],[name=voltage],[name=poles]").closest("label").prop("hidden",!electrical);
    $("#product-generator").val("").closest("label").prop("hidden",electrical);
    await search();
  }

  async function open() {
    if (panel.prop("hidden")) return;
    const {catalogs}=await rpc("catalogs");
    manufacturer.empty().append(catalogs.map(c=>$(new Option(c.name+" · "+c.version,c.code)).data("kind",c.kind)[0]));
    const groups=await rpc("generators");
    $("#product-generator").empty().append(new Option("Все",""),
      ...[...groups.linear,...groups.fittings,...groups.mounting].map(g=>new Option(labels[g]||g,g)));
    if (catalogs.length) await changeCatalog();
    else throw Error("Нет подключённых каталогов");
  }
  async function place(mode) {
    const continuation=mode==="next" || card.parameters.some(p=>p.key==="inletProfiles");
    const start=continuation ? endpoint() : mode==="preview" ? {point:{origin:[0,0,0]}} :
      await operation("pick_point",{});
    const form=$("#product-form").val();
    const batch=await request("trays.plan",{...start,uid:card.uid,layer:$("#tray-layer").val(),
      continue:continuation,connection:$("#product-connection").val()||undefined,angle:Number($("#product-angle").val()),form:form || undefined,
      radius:Number($("#product-radius").val()),cut:form==="trim"?Number($("#product-cut").val()):undefined,
      wallThickness:Number($("#product-wall").val()),inlet:Number($("#product-inlet").val()),mountHeight:Number($("#mount-height").val())});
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
  manufacturer.on("change",action(changeCatalog));
  $("#product-prev").on("click",action(()=>search(offset-limit)));
  $("#product-more").on("click",action(()=>search(offset+limit)));
  $("#product-results").on("change",action(()=>show($("#product-results").val())));
  for (const mode of ["preview","pick","next"])
    $("#product-"+mode).on("click",action(()=>place(mode)));
}
