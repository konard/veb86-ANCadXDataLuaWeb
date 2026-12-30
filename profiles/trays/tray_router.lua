local function parameters(card)
    local p = {}
    for _,field in ipairs(card.parameters) do p[field.code] = field.value or field.effectiveValue end
    return p
end

local function family(code)
    local base = assert(catalog.get_device(code), "Нет изделия в каталоге")
    local p = parameters(base)
    local parts = {}
    for _,card in ipairs(catalog.find("KNS", {TRAY_SERIES=p.TRAY_SERIES, TRAY_TYPE=p.TRAY_TYPE,
        TRAY_COAT=p.TRAY_COAT, TRAY_W=p.TRAY_W, TRAY_H=p.TRAY_H})) do
        local f = parameters(card)
        local key = f.TRAY_GEN_TYPE
        if key == "elbow_h" and f.TRAY_ANGLE == 45 then key = "elbow_h45" end
        if card.manufacturer == base.manufacturer then parts[key] = {card=card, p=f} end
    end
    return function(key) return assert(parts[key], "В серии нет детали "..key) end
end

local function frame(x, edge, nextSpan)
    local y = math.abs(x[3]) > 0.999999999 and {0,1,0} or unit(cross({0,0,1},x))
    if nextSpan and math.abs(x[3]) == 1 and math.abs(nextSpan.x[3]) < 1 then
        y = unit(cross({0,0,1},nextSpan.x))
    end
    local z = unit(cross(x,y))
    return edge and cross(x,z) or z
end

-- Trim at the tangent points of the bottom centreline, using the fitting's own radius.
local function corners(spans, get, edge)
    spans[1].z = frame(spans[1].x,edge,spans[2])
    for i = 1,#spans-1 do
        local a,b = spans[i],spans[i+1]
        local c = dot(a.x,b.x)
        assert(c > -1+1e-9, "Разворот на 180°")
        local angle = math.acos(c)
        local y = cross(a.z,a.x)
        local side, rise = dot(y,b.x), dot(a.z,b.x)
        local radius
        if math.abs(rise) < 1e-7 then
            a.part = math.abs(angle-math.pi/4) < 1e-7 and "elbow_h45" or "elbow_h"
            local p = get(a.part).p
            radius = p.TRAY_R+p.TRAY_W/2
            a.angle = math.deg(angle)*(side < 0 and -1 or 1)
            b.z = a.z
        else
            assert(math.abs(side) < 1e-7, "Разделите пространственный поворот на два плоских")
            a.part = rise > 0 and "elbow_v_up" or "elbow_v_down"
            local p = get(a.part).p
            radius = p.TRAY_R+(rise > 0 and p.TRAY_H or 0)
            a.angle = math.deg(angle)
            b.z = unit(cross(b.x,y))
        end
        a.finish = radius*math.tan(angle/2)
        b.start = a.finish
    end
end

function plan(vertices, o)
    if o.uid then return product_plan(o) end
    local get, items, counts = family(o.code), {}, {}
    local function emit(key, origin, x, z, length, angle)
        local choice = get(key)
        local p, card = choice.p, choice.card
        local dims = {w=p.TRAY_W,h=p.TRAY_H,l=length or p.TRAY_L,r=p.TRAY_R,wall=p.TRAY_WALL,offset=o.offset or 50}
        local tags = {}
        for _,mapping in ipairs(card.templateParameters) do
            for _,field in ipairs(card.parameters) do
                if field.id == mapping.parameter_id then tags[mapping.codezcad] = p[field.code] end
            end
        end
        tags.DEVICE_Code, tags.DEVICE_Name, tags.DEVICE_Manufacturer = card.code, card.name, card.manufacturer
        tags.TRAY_Length, tags.TRAY_ANGLE = dims.l, angle or p.TRAY_ANGLE
        items[#items+1] = {genType=p.TRAY_GEN_TYPE, dims=dims, origin=origin, direction=x, up=z,
            rotationDeg=math.deg(math.atan2(x[2],x[1])), pitchDeg=math.deg(math.asin(x[3])),
            angleDeg=tags.TRAY_ANGLE, layer=o.layer, xdata=tags}
        counts[card.name] = (counts[card.name] or 0)+1
    end
    if o.part then
        local pt = o.point
        local yaw = math.rad(pt.rotationDeg or 0)
        local x = pt.direction or {math.cos(yaw),math.sin(yaw),0}
        local z = pt.up or {0,0,1}
        if o.edge and not o.continue then z = cross(x,z) end
        emit(o.part, pt.origin, x, z)
    else
        local spans = read_dwg(vertices)
        corners(spans,get,o.edge)
        local length, step = get("straight").p.TRAY_L, o.step
        assert(length > 0 and step > 0, "Проверьте длину секции и шаг консолей")
        for _,s in ipairs(spans) do
            local run = s.length-s.start-s.finish
            assert(run >= -1e-6, "Пролёт короче вылетов отводов")
            local function at(d) return shift(s.origin,s.x,s.start+d) end
            local pos = 0
            while run-pos > 1e-6 do
                local cut = math.min(length,run-pos)
                emit("straight",at(pos),s.x,s.z,cut)
                pos = pos+cut
            end
            if run > 1e-6 then
                local n = math.ceil(run/step)
                for i = 1,n do emit("console_wall",at((run-(n-1)*step)/2+(i-1)*step),s.x,s.z) end
            end
            if s.part then emit(s.part,at(run),s.x,s.z,0,s.angle) end
        end
    end
    return {items=items,counts=counts}
end
