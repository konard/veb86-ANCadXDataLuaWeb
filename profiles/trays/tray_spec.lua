local defaults = {plates=2, screws=4, nuts=4}
local series = {S5=defaults}

-- Quantise WCS coordinates to a micron so round-off at bends does not separate a joint.
local function key(point)
    local values = {}
    for n in string.gmatch(point, "[^%[%],]+") do
        values[#values+1] = math.floor(tonumber(n)*1000+0.5)
    end
    return table.concat(values,":")
end

function specification(entities, reserve)
    assert(reserve >= 0 and reserve <= 100, "Запас от 0 до 100%")
    local rows, groups, joints = {}, {}, {}
    local function add(code, name, make, amount, length, handle, straight)
        local id = code.."|"..name
        local row = groups[id]
        if not row then
            row = {id=id, code=code, name=name, manufacturer=make, quantity=0, length=0, handles={}, straight=straight}
            groups[id], rows[#rows+1] = row, row
        end
        row.quantity = row.quantity+amount
        row.length = row.length+length
        row.handles[#row.handles+1] = handle
    end
    for _,e in ipairs(entities) do
        local p = e.props
        if e.template == "CableTray3D" then
            local kind = p.TRAY_GenType
            add(p.DEVICE_Code,p.DEVICE_Name,p.DEVICE_Manufacturer,1,tonumber(p.TRAY_Length) or 0,e.handle,kind=="straight")
            if kind ~= "console_wall" and kind ~= "cover" then
                for _,field in ipairs({"TRAY_In","TRAY_Out0","TRAY_Out1","TRAY_Out2"}) do
                    if p[field] then
                        local id = key(p[field])
                        if joints[id] then
                            local family = p.TRAY_SERIES or "КНС"
                            local rule = series[family] or defaults
                            add(family.."-P","Пластина соединительная",p.DEVICE_Manufacturer,rule.plates,0,e.handle)
                            add(family.."-S","Винт",p.DEVICE_Manufacturer,rule.screws,0,e.handle)
                            add(family.."-N","Гайка",p.DEVICE_Manufacturer,rule.nuts,0,e.handle)
                            joints[id] = nil
                        else joints[id] = true end
                    end
                end
            end
        end
    end
    for _,row in ipairs(rows) do
        local factor = row.straight and 1+reserve/100 or 1
        row.total = math.ceil(row.quantity*factor-1e-9)
        row.length = row.length*factor/1000
    end
    return rows
end
