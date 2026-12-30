function shift(a, b, k)
    return {a[1]+k*b[1], a[2]+k*b[2], a[3]+k*b[3]}
end

function dot(a, b)
    return a[1]*b[1]+a[2]*b[2]+a[3]*b[3]
end

function cross(a, b)
    return {a[2]*b[3]-a[3]*b[2], a[3]*b[1]-a[1]*b[3], a[1]*b[2]-a[2]*b[1]}
end

function unit(a)
    local n = math.sqrt(dot(a,a))
    assert(n > 0.000001, "Нулевой сегмент")
    return {a[1]/n,a[2]/n,a[3]/n}, n
end

function read_dwg(vertices)
    local spans = {}
    for i = 2,#vertices do
        local x, length = unit(shift(vertices[i],vertices[i-1],-1))
        local prev = spans[#spans]
        if prev and dot(prev.x,x) > 1-1e-12 then
            prev.length = prev.length + length
        else
            spans[#spans+1] = {origin=vertices[i-1], x=x, length=length, start=0, finish=0}
        end
    end
    return spans
end
