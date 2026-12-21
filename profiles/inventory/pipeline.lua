function main(entities, CATALOG, context)
    local rows, tree = {}, {}
    for _, e in ipairs(entities) do
        local text = e.template or e.systemType
        rows[#rows + 1] = {id = e.handle, handles = {e.handle}, template = text,
            system = e.systemType, length = e.geomLength}
        tree[#tree + 1] = {text = text .. " · " .. e.handle, handles = {e.handle}}
    end
    return {entities = entities, context = context, updates = {}, ui = {
        tree = tree, diagnostics = {}, tables = {{
            id = "inventory", title = "Объекты", rows = rows, columns = {
                {field = "id", title = "Handle"}, {field = "template", title = "Шаблон"},
                {field = "system", title = "Система"}, {field = "length", title = "Длина"}
            }
        }}
    }}
end
