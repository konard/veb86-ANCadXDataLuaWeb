// The server counts all matching articles. Only the selected branch needs a page of cards.
export async function tree(args, rpc, action, show) {
  const {devices:groups} = await rpc("search",{...args,groups:true});
  const root = $("#product-results").empty();
  const limit = 20;
  let selected;

  async function page(branch, node, offset = 0) {
    const {devices} = await rpc("search",{...args,branch,offset,limit});
    selected?.remove();
    root.find(".branch").attr("aria-pressed",false);
    node.attr("aria-pressed",true);
    selected = $("<div class='articles'>").insertAfter(node);
    for (const d of devices) {
      $("<button>").attr("aria-pressed",false).data("uid",d.uid)
        .append($("<strong>").text(d.article),$("<span>").text(d.name || "Не проверено"))
        .on("click",action(()=>show(d.uid))).appendTo(selected);
    }
    if (branch.total > limit) {
      const step = (title,delta,disabled) => $("<button>").text(title).prop("disabled",disabled)
        .on("click",action(()=>page(branch,node,offset+delta)));
      $("<div class='paging'>").append(step("Назад",-limit,!offset),
        (offset+1)+"–"+(offset+devices.length)+" из "+branch.total,
        step("Далее",limit,offset+devices.length>=branch.total)).appendTo(selected);
    }
    if (node[0].getBoundingClientRect().top < root[0].getBoundingClientRect().top ||
        node[0].getBoundingClientRect().bottom > root[0].getBoundingClientRect().bottom - 64)
      root.scrollTop += node[0].getBoundingClientRect().top - root[0].getBoundingClientRect().top - 8;
    if (devices.length) await show(devices[0].uid);
  }

  function folder(parent,title,open) {
    return $("<details>").prop("open",open).append($("<summary>").text(title)).appendTo(parent);
  }
  let family, category, previous, first;
  for (const group of groups) {
    if (!previous || previous.family !== group.family)
      family = folder(root,group.family || "Без семейства",!first);
    if (!previous || previous.family !== group.family || previous.category !== group.category)
      category = folder(family,group.category || "Без категории",!first);
    const node = $("<button class='branch'>").attr("aria-pressed",false)
      .append($("<span>").text(group.deviceType || "Без типа"),$("<small>").text(group.total))
      .on("click",action(()=>page(group,node))).appendTo(category);
    first ??= node;
    previous = group;
  }
  if (first) await page(groups[0],first);
  else root.text("Нет изделий");
}
