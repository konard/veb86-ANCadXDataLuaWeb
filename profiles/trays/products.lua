local groups = {
    linear={"straight","cover","divider","connector","plate","extension","end_cap"},
    fittings={"elbow_h45","elbow_h90","elbow_v_inner","elbow_v_outer","elbow_v_up","elbow_v_down",
        "adjustable_elbow","hinge_elbow","tee_h","tee_v","cross","reducer","transition","fitting_cover"},
    mounting={"support","bracket","hanger","fastener","cable_bend_limiter","holder","marker","washer","screw"},
    forming={"trim","bend","turn_h","turn_v","branch","cross_wire"}
}

function generators() return groups end

local function has(list, key)
    for _,v in ipairs(list) do if key == v then return true end end
end

local function positive(n, key)
    assert(type(n)=="number" and n>0, "Не задан параметр "..key)
    return n
end

local function joint(a,b)
    assert(dot(a.direction,b.direction)<-0.999999 and dot(a.up,b.up)>0.999999,"Направление порта")
    for _,k in ipairs({"width","height","profile","family","connectionType","material","coating"}) do
        assert(a[k] and a[k]==b[k],"Не совпадает порт: "..k)
    end
    if a.uid~=b.uid then
        local status = catalog.compatible(a.uid,b.uid,"TRAY_CONNECTOR")
        if status=="unknown" then status=catalog.compatible(b.uid,a.uid,"TRAY_CONNECTOR") end
        assert(status=="confirmed" or status=="calculated","Совместимость не установлена")
    end
end

function product_plan(o)
    local d = assert(catalog.product(o.uid),"Нет изделия")
    assert(d.active==1 and d.verified==1,"Характеристики не проверены")
    local p = {}
    for k,v in pairs(d) do p[k]=v end
    for _,g in ipairs(d.geometry) do
        if g.kind=="parametric" and g.verified==1 then
            for k,v in pairs(g.parameters) do p[k]=v end
            p.generator=g.generator or p.generator
        end
    end
    for _,v in ipairs(d.parameters) do if v.verified==1 then p[v.key]=v.value end end
    if o.connection then
        local found=false
        for _,rule in ipairs(d.joints) do
            if rule.verified==1 and rule.connection==o.connection then found=true end
        end
        assert(found,"Нет правила соединения")
        p.connectionType=o.connection
    end
    local kind = assert(p.generator,"Нет генератора")
    local cover = kind=="cover" or kind=="fitting_cover"
    if cover then kind = p.shape or "straight" end
    if o.form then
        assert((p.profile=="wire" or d.family=="F5") and d.generator=="straight" and has(groups.forming,o.form),"Формирование только для сетки")
        kind=({trim="straight",bend="adjustable_elbow",turn_h="elbow_h90",turn_v="elbow_v_down",
            branch="tee_h",cross_wire="cross"})[o.form]
    end
    if p.reduction then
        p.width=o.continue and o.point.width or o.inlet
        assert(p.width and p.width-p.reduction>=200 and p.width<=600 and p.width%100==0,"Ширина входа редукции L5")
    end
    local w,h = positive(p.width1 or p.width or ((kind=="divider" or kind=="connector") and p.thickness),"width"),
        positive(p.height1 or p.height or (cover and o.mountHeight),"height")
    local l = p.length or 0
    if o.cut then
        assert(o.cut>0 and o.cut<=l and kind=="straight","Длина заготовки")
        l=o.cut
    end
    local projectWall
    if kind=="extension" and not (p.wallThickness or p.thickness) then
        projectWall=positive(o.wallThickness,"толщина стенки по проекту")
        assert(projectWall*2<math.min(p.bodyWidth or w,p.bodyHeight or h),"Толщина стенки")
    end
    local wire = (p.profile=="wire" or d.family=="F5") and not cover and d.generator=="straight"
    local ladder = (p.profile=="ladder" or d.family=="L5") and not cover
    local t = positive(wire and p.wireDiameter or p.wallThickness or p.thickness or projectWall or
        ((kind=="screw" or kind=="holder") and w) or (kind=="washer" and h),"thickness")
    local r = o.form and o.radius or p.radius
    local tail = p.tail or 0
    if kind=="adjustable_elbow" and p.maxAngle then
        assert(o.angle and o.angle>=0 and o.angle<=p.maxAngle,"Проверьте угол")
        -- Developed outer edge length determines the radius of the formed bend.
        if o.angle==0 then kind="straight" else r=l/math.rad(o.angle)-w end
    end
    local pt = o.point
    local yaw = math.rad(pt.rotationDeg or 0)
    local x,z = pt.direction or {math.cos(yaw),math.sin(yaw),0},pt.up or {0,0,1}
    local y = cross(z,x)
    local function vector(a)
        return shift(shift(shift({0,0,0},x,a[1]),y,a[2]),z,a[3])
    end
    local ports, members = {}, {}
    local function port(pos,dir,up,width,height)
        local out = #ports>0
        ports[#ports+1]={origin=shift(pt.origin,vector(pos),1),direction=vector(dir),up=vector(up),
            width=width,height=height,family=p.family,profile=p.profile,material=p.material,
            coating=p.coating,connectionType=out and p.connectionOut or p.connectionType,uid=d.uid}
    end
    local X,Y,Z,O={1,0,0},{0,1,0},{0,0,1},{0,0,0}
    local function beam(a,b,width,height,up,round)
        assert(#members<2048,"Слишком много элементов")
        members[#members+1]={a=a,b=b,w=width,h=height,up=up,round=round or false}
    end
    -- Corner order matches the preview. The CAD profile walks 1,2,4,3.
    local function panel(a,b,width,height,up,corners)
        beam(a,b,width,height,up)
        members[#members].corners=corners
    end
    -- A station is a transverse section on the centre line, in local millimetres.
    local function station(pos,dir,up,width,height)
        local side=cross(up,dir)
        return {pos=pos,dir=dir,up=up,side=side,w=width or w,h=height or h,
            at=function(u,v) return shift(shift(pos,side,u),up,v) end}
    end
    local function span(a,b,opening)
        local width,height=(a.w+b.w)/2,(a.h+b.h)/2
        local flat=dot(a.up,b.up)>0.999999
        local function floorPanel()
            local corners=flat and {a.at(-a.w/2,t/2),a.at(a.w/2,t/2),b.at(-b.w/2,t/2),b.at(b.w/2,t/2)} or nil
            panel(a.at(0,t/2),b.at(0,t/2),width,t,a.up,corners)
        end
        if cover then
            floorPanel()
            return
        end
        for _,sign in ipairs({-1,1}) do
            local u,v=sign*(a.w-t)/2,sign*(b.w-t)/2
            if opening=="cross" or (sign==1 and opening=="tee_h") then
                -- Leave a clear passage to each horizontal branch.
            elseif wire then
                for level=t/2,h-t/2-0.001,positive(p.meshWidth,"meshWidth") do
                    beam(a.at(u,level),b.at(v,level),t,t,a.up,true)
                end
                beam(a.at(u,h-t/2),b.at(v,h-t/2),t,t,a.up,true)
            elseif flat and a.h==b.h then
                panel(a.at(u,a.h/2),b.at(v,b.h/2),t,height,a.up,
                    {a.at(u-t/2,a.h/2),a.at(u+t/2,a.h/2),b.at(v-t/2,b.h/2),b.at(v+t/2,b.h/2)})
            elseif dot(a.side,b.side)>0.999999 then
                panel(a.at(u,a.h/2),b.at(v,b.h/2),height,t,a.side,
                    {a.at(u,a.h),a.at(u,0),b.at(v,b.h),b.at(v,0)})
            else
                beam(a.at(u,a.h/2),b.at(v,b.h/2),t,height,a.up)
            end
        end
        if wire then
            for u=p.meshWidth-(w-t)/2,(w-t)/2-0.001,p.meshWidth do
                beam(a.at(u,t/2),b.at(u,t/2),t,t,a.up,true)
            end
        elseif not ladder and opening~="tee_v" then
            floorPanel()
        end
    end
    local function rung(a)
        if cover or not (wire or ladder) then return end
        local u=(a.w-t)/2
        beam(a.at(-u,t/2),a.at(u,t/2),wire and t or positive(p.rungWidth,"rungWidth"),p.rungThickness or t,a.up,wire)
        if wire then
            for _,v in ipairs({-u,u}) do beam(a.at(v,t/2),a.at(v,h-t/2),t,t,a.dir,true) end
        end
    end
    local function run(start,dir,up,length,w2,h2)
        positive(length,"length")
        local pitch = wire and p.meshPitch or ladder and p.rungPitch
        if (wire or ladder) and not cover then positive(pitch,"pitch") end
        local n=math.max(w2 and 12 or 1, pitch and math.ceil(length/pitch) or 1)
        assert(n<=2048,"Слишком много поперечин")
        local a=station(start,dir,up)
        if not w2 then span(a,station(shift(start,dir,length),dir,up)) end
        for i=1,n do
            local f=i/n
            local b=station(shift(start,dir,length*f),dir,up,w+((w2 or w)-w)*f,h+((h2 or h)-h)*f)
            if w2 then span(a,b) end
            if pitch then rung(station(shift(start,dir,length*(i-0.5)/n),dir,up,b.w,b.h)) end
            a=b
        end
        port(a.pos,dir,up,a.w,a.h)
    end
    port(O,{-1,0,0},Z,w,h)
    -- A standalone illustration has no joint. Only a plan with an inlet can be built.
    if kind=="transition" and p.inletProfiles and (o.continue or o.previewOnly~=true) then
        assert(o.continue,"Начните переход с лотка")
        assert(pt.profile and string.find(" "..p.inletProfiles.." "," "..pt.profile.." ",1,true),"Профиль входа")
        local input=catalog.product(pt.uid)
        assert(input and input.generator=="straight","Вход переходника")
        local incoming=ports[1]
        incoming.profile,incoming.family=pt.profile,pt.family
        incoming.coating,incoming.connectionType=pt.coating,pt.connectionType
    end
    if o.continue then joint(pt,ports[1]) end
    if kind=="extension" then
        local finish={positive(l,"length"),0,0}
        span(station(O,X,Z,p.bodyWidth,p.bodyHeight),station(finish,X,Z,p.bodyWidth,p.bodyHeight))
        port(finish,X,Z,w,h)
    elseif kind=="straight" then
        run(O,X,Z,l)
    elseif p.reduction then
        -- One folded side and an opposing GTO L connector (L5 pp. 13, 37).
        local leg=(l-p.reduction)/2
        local side=(w-t)/2
        local out=side-p.reduction
        beam({0,side,h/2},{leg,side,h/2},t,h,Z)
        beam({leg,side,h/2},{leg,out,h/2},t,h,Z)
        beam({leg,out,h/2},{leg*2,out,h/2},t,h,Z)
        port({leg*2,-p.reduction/2,0},X,Z,w-p.reduction,h)
    elseif kind=="transition" and p.inletProfiles then
        local side=positive(p.sideLength,"sideLength")
        beam({0,0,t/2},{l,0,t/2},w,t,Z)
        for _,sign in ipairs({-1,1}) do
            local u=sign*(w-t)/2
            beam({0,u,h/2},{side,u,h/2},t,h,Z)
        end
        port({l,0,0},X,Z,w,h)
    elseif kind=="reducer" or kind=="transition" then
        run(O,X,Z,l,positive(p.width2,"width2"),p.height2 or h)
    elseif kind=="tee_h" or kind=="cross" or kind=="tee_v" then
        local branchWidth=p.width2 or w
        local vertical=kind=="tee_v"
        local upBranch=p.deviceType=="TS" or p.deviceType=="TSS"
        local side=p.deviceType~="TD" and p.deviceType~="TS"
        local gap=vertical and not side and h or branchWidth
        local reach=p.reach or (r and r+tail+w/2)
        if vertical then reach=130+gap/2 end
        if p.deviceType=="DDS" or p.deviceType=="DDT" then reach=branchWidth/2+32.5 end
        positive(reach,"reach")
        if wire then
            assert((kind=="cross" and reach*4 or reach*3)<=l,"Недостаточно длины заготовки")
        end
        local center={reach,0,0}
        local a,b=station(shift(center,X,-gap/2),X,Z),station(shift(center,X,gap/2),X,Z)
        span(station(O,X,Z),a)
        span(a,b,kind)
        span(b,station({reach*2,0,0},X,Z))
        if wire or ladder then
            local pitch=positive(wire and p.meshPitch or p.rungPitch,"pitch")
            for i=pitch/2,reach-gap/2,pitch do
                rung(station({i,0,0},X,Z))
                rung(station({2*reach-i,0,0},X,Z))
            end
        end
        port({reach*2,0,0},X,Z,w,h)
        if vertical then
            local dir=upBranch and Z or {0,0,-1}
            local up=side and Y or (upBranch and X or {-1,0,0})
            local length=({TS=168,TSS=198,DDS=133})[p.deviceType] or (side and 160 or 129)
            local finish=shift(center,dir,length)
            span(station(center,dir,up,branchWidth),station(finish,dir,up,branchWidth))
            port(finish,dir,up,branchWidth,h)
        elseif p.deviceType=="DDT" then
            local finish=shift(center,Y,w/2+97)
            span(station(center,Y,Z,branchWidth),station(finish,Y,Z,branchWidth))
            port(finish,Y,Z,branchWidth,h)
        else
            run(shift(center,Y,w/2),Y,Z,reach-w/2)
            if kind=="cross" then run(shift(center,Y,-w/2),{0,-1,0},Z,reach-w/2) end
        end
    elseif kind=="hinge_elbow" then
        local angle=math.rad(o.angle or 0)
        assert(math.abs(angle)<math.pi,"Угол шарнира")
        local mid={positive(l,"length")/2,0,0}
        local dir,up={math.cos(angle),0,math.sin(angle)},{-math.sin(angle),0,math.cos(angle)}
        local finish=shift(mid,dir,l/2)
        span(station(O,X,Z),station(mid,X,Z))
        span(station(mid,dir,up),station(finish,dir,up))
        rung(station(shift(O,X,l/4),X,Z))
        rung(station(shift(mid,dir,l/4),dir,up))
        port(finish,dir,up,w,h)
    elseif string.find(kind,"elbow",1,true) or kind=="cable_bend_limiter" then
        assert(has(groups.fittings,kind) or kind=="cable_bend_limiter","Тип отвода")
        local vertical=string.find(kind,"elbow_v",1,true) or kind=="hinge_elbow"
        local sign=(kind=="elbow_v_outer" or kind=="elbow_v_down") and -1 or 1
        local degrees=(kind=="adjustable_elbow" or kind=="hinge_elbow") and o.angle or p.angle
        local angle=math.rad(positive(degrees or (kind=="elbow_h45" and 45 or 90),"angle"))
        assert(angle<math.pi,"Угол отвода")
        local radius=positive(r,"radius")+(vertical and (sign>0 and h or 0) or w/2)
        if wire then
            assert(angle*(radius+(vertical and h or w/2))<=l,"Недостаточно длины заготовки")
        end
        local start={tail,0,0}
        local a=station(start,X,Z)
        if tail>0 then span(station(O,X,Z),a) end
        local n=math.ceil(angle*12/math.pi)
        for i=1,n do
            local s,c=math.sin(angle*i/n),math.cos(angle*i/n)
            local side=vertical and Z or Y
            local up=vertical and {-sign*s,0,c} or Z
            if p.roll then
                local roll=math.rad(p.roll*i/n)
                up=shift({0,math.sin(roll),0},up,math.cos(roll))
            end
            local b=station(shift({tail+radius*s,0,0},side,sign*radius*(1-c)),shift({c,0,0},side,sign*s),up)
            span(a,b)
            if i%2==1 then rung(b) end
            a=b
        end
        if tail>0 then
            local finish=station(shift(a.pos,a.dir,tail),a.dir,a.up)
            span(a,finish)
            a=finish
        end
        port(a.pos,a.dir,a.up,w,h)
    elseif kind=="divider" or kind=="connector" then
        beam({0,0,h/2},{positive(l,"length"),0,h/2},t,h,Z)
    elseif kind=="end_cap" then
        beam({0,-w/2,h/2},{0,w/2,h/2},t,h,Z)
    elseif kind=="support" or kind=="bracket" or kind=="hanger" then
        beam({0,-w/2,-t/2},{0,w/2,-t/2},positive(l,"length"),t,Z)
        beam({0,-w/2,0},{0,-w/2,-h},l,t,Y)
    elseif kind=="plate" then
        beam({0,0,t/2},{positive(l,"length"),0,t/2},w,t,Z)
        beam({0,0,h/2},{t,0,h/2},w,h,Z)
    elseif kind=="washer" and (p.squareHole or p.bore) then
        local hole=positive(p.squareHole or p.bore,"hole")
        assert(hole<math.min(w,l),"Отверстие шайбы")
        local depth=p.arm or l
        for _,sign in ipairs({-1,1}) do
            local v=sign*(w+hole)/4
            beam({(l-depth)/2,v,h/2},{(l+depth)/2,v,h/2},(w-hole)/2,h,Z)
        end
        local n=p.bore and 12 or 1
        for i=1,n do
            local u=hole*((i-0.5)/n-0.5)
            local half=p.bore and math.sqrt(hole*hole/4-u*u) or hole/2
            beam({0,u,h/2},{l/2-half,u,h/2},hole/n,h,Z)
            beam({l/2+half,u,h/2},{l,u,h/2},hole/n,h,Z)
        end
    elseif has(groups.mounting,kind) then
        beam(O,{positive(l,"length"),0,0},w,h,Z,kind=="screw" or kind=="washer" or kind=="fastener")
    else error("Нет генератора "..kind) end
    local item={genType=d.generator or p.generator,origin=pt.origin,direction=x,up=z,layer=o.layer,
        dims={w=w,h=h,wall=t,l=l,r=r or 0},members=members,ports=ports,
        xdata={DEVICE_Code=d.article,DEVICE_Name=d.name or d.article,DEVICE_Manufacturer=d.manufacturer,
            TRAY_UID=d.uid,TRAY_ProjectWall=projectWall,TRAY_SERIES=d.series,TRAY_Category=d.category,TRAY_Form=o.form,TRAY_Connection=p.connectionType}}
    return {items={item},counts={[d.name or d.article]=1}}
end
