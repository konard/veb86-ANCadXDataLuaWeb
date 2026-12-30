function main(entities, catalog, context)
    local rows = specification(entities, context.reserve or 0)
    local tree = {}
    for _,row in ipairs(rows) do tree[#tree+1] = {text=row.name, handles=row.handles} end
    return {entities=entities, context=context, updates={}, ui={tree=tree, diagnostics={}, tables={{
        id="trays", title="Спецификация КНС", rows=rows, columns={
            {field="code",title="Артикул"}, {field="name",title="Наименование"},
            {field="manufacturer",title="Изготовитель"}, {field="quantity",title="Установлено"},
            {field="total",title="С запасом, шт"}, {field="length",title="С запасом, м"},
            {field="series",title="Серия"}, {field="category",title="Категория"},
            {field="role",title="Комплектность"}, {field="source",title="Источник нормы"}
        }
    }}}}
end
