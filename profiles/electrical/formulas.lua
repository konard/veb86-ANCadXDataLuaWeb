function number(value)
    return tonumber((tostring(value):gsub(",", ".")))
end

-- Sample catalog only. Choose the smallest matching rating independently of SQL row order.
function catalog_mark(catalog, amps)
    local best
    for _, item in ipairs(catalog.cables or {}) do
        if item.rating >= amps and (not best or item.rating < best.rating) then
            best = item
        end
    end
    return best and best.mark or "—"
end

function connections(entity)
    local rows = entity.repeats.conn or {}
    if #rows == 0 then
        local p = entity.props
        return {{SL = p.SL_Name, HeadDev = p.HeadDev, HeadGroup = p.HeadGroup}}
    end
    return rows
end

function add_handle(row, handle)
    row.handles[#row.handles + 1] = handle
end

function branch(nodes, text)
    for _, node in ipairs(nodes) do
        if node.text == text then return node end
    end
    local node = {text = text, handles = {}, children = {}}
    nodes[#nodes + 1] = node
    return node
end
