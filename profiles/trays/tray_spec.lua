local defaults = {plates=2, screws=4, nuts=4}
local series = {S5=defaults}

-- Quantise WCS coordinates to a micron so round-off at bends does not separate a joint.
local function key(point)
    local values = {}
    for _,n in ipairs(point) do
        values[#values+1] = math.floor(n*1000+0.5)
    end
    return table.concat(values,":")
end

function specification(entities, reserve)
    assert(reserve >= 0 and reserve <= 100, "Запас от 0 до 100%")
    local rows, groups, joints = {}, {}, {}
    local function add(code, name, make, amount, length, handle, straight, card, role, source)
        local id = table.concat({make or "",code,name,role or "",source or ""},"|")
        local row = groups[id]
        if not row then
            row = {id=id, code=code, name=name, manufacturer=make, quantity=0, length=0, handles={}, straight=straight,
                series=card and card.series, category=card and card.category, role=role, source=source}
            groups[id], rows[#rows+1] = row, row
        end
        row.quantity = row.quantity+amount
        row.length = row.length+length
        row.handles[#row.handles+1] = handle
    end
    -- A matching WCS endpoint is only a candidate. Count end-to-start joints
    -- between sections of the same stock, installation mode and orientation.
    local ends = {}
    local function axis(p)
        local v=shift(p.TRAY_Out0,p.TRAY_In,-1)
        if dot(v,v)>1e-9 then return unit(v) end
    end
    local function jointKey(p,point)
        return p.TRAY_UID.."|"..p.TRAY_Connection.."|"..key(point)
    end
    local function section(p)
        return p.TRAY_UID and p.TRAY_Connection and p.TRAY_GenType=="straight" and
            (not p.TRAY_Form or p.TRAY_Form=="trim") and type(p.TRAY_In)=="table" and type(p.TRAY_Out0)=="table"
    end
    for _,e in ipairs(entities) do
        local p=e.props
        if e.template=="CableTray3D" and section(p) then ends[jointKey(p,p.TRAY_Out0)]=axis(p) end
    end
    local real=false
    for _,e in ipairs(entities) do
        local p = e.props
        if e.template == "CableTray3D" then
            local kind = p.TRAY_GenType
            local card = p.TRAY_UID and catalog.product(p.TRAY_UID)
            add(p.DEVICE_Code,p.DEVICE_Name,p.DEVICE_Manufacturer,1,tonumber(p.TRAY_Length) or 0,
                e.handle,kind=="straight",card,p.TRAY_UID and "Изделие",card and card.source)
            if card then
                real=true
                if section(p) then
                    local id=jointKey(p,p.TRAY_In)
                    local previous,dir=ends[id],axis(p)
                    if previous and dir and dot(previous,dir)>0.999999 then
                        for _,rule in ipairs(card.joints) do
                            if rule.verified==1 and rule.connection==p.TRAY_Connection then
                                local part=catalog.product(rule.component)
                                local make,code=string.match(rule.component,"^([^:]+):(.+)$")
                                add(code or rule.component,part and part.name or rule.component,
                                    make or card.manufacturer,rule.quantity,0,e.handle,false,part,"Стык",rule.source)
                            end
                        end
                        ends[id]=nil
                    end
                end
                for _,rule in ipairs(card.forming) do
                    if rule.verified==1 and rule.form==p.TRAY_Form then
                        local part=catalog.product(rule.component)
                        local make,code=string.match(rule.component,"^([^:]+):(.+)$")
                        add(code or rule.component,part and part.name or rule.component,
                            make or card.manufacturer,rule.quantity,0,e.handle,false,part,"Формирование",rule.source)
                    end
                end
                local supplied = {}
                for _,line in ipairs(card.bom) do
                    if line.verified==1 and line.included==1 then supplied[line.component]=line.quantity end
                end
                for _,line in ipairs(card.bom) do
                    if line.verified==1 and line.source~="" then
                        local included=line.included==1
                        local count=line.quantity-(included and 0 or supplied[line.component] or 0)
                        if count>0 then
                            local component=catalog.product(line.component)
                            local make,code=string.match(line.component,"^([^:]+):(.+)$")
                            add(code or line.component,component and component.name or line.component,
                                make or card.manufacturer,count,0,e.handle,false,component,
                                included and "В комплекте" or "Дополнительно",line.source)
                        end
                    end
                end
            end
            if not p.TRAY_UID and string.sub(p.DEVICE_Code,1,5)=="DEMO-" and kind ~= "console_wall" and kind ~= "cover" then
                for _,field in ipairs({"TRAY_In","TRAY_Out0","TRAY_Out1","TRAY_Out2"}) do
                    if type(p[field]) == "table" then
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
        row.total = row.role=="В комплекте" and 0 or math.ceil(row.quantity*factor-1e-9)
        row.length = row.length*factor/1000
    end
    if real then
        table.sort(rows,function(a,b)
            local function key(r) return (r.manufacturer or "").."|"..(r.series or "").."|"..(r.category or "").."|"..r.id end
            return key(a)<key(b)
        end)
    end
    return rows
end
