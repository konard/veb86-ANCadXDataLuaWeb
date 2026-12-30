using System;
using System.Collections.Generic;
using System.Linq;
using ANcadXDataLuaWeb;
using Newtonsoft.Json.Linq;

sealed partial class SampleDrawing
{
    public object PickPoint() => new { origin = new[] { 0, 0, 0 }, rotationDeg = 0 };
    public JArray PathVertices() => Vertices;
    public JArray Vertices = JArray.Parse("[[0,0,0],[6500,0,0],[6500,3500,0],[6500,3500,2400]]");

    public JArray Build(TrayPart[] parts)
    {
        var created = new Dictionary<string, TrayPart>();
        var results = new JArray();
        foreach (var p in parts)
        {
            var handle = (0x1A4F + Objects.Count + created.Count).ToString("X");
            created.Add(handle, p);
            var profile = new TrayProfile(p, false);
            var points = (from point in profile.Points
                          from z in new[] { profile.Start, profile.Start + profile.Depth }
                          select (p.Origin + p.U*point.x + p.V*point.y + p.Normal*z).Values).ToArray();
            var axes = Enumerable.Range(0,3);
            results.Add(JObject.FromObject(new { handle, ports = p.Ports, extents = new {
                min = axes.Select(i => points.Min(v => v[i])), max = axes.Select(i => points.Max(v => v[i])) } }));
        }
        TrayWrites.Apply(created, snapshot => Objects.Add(snapshot.Handle, snapshot));
        Commits++;
        return results;
    }
}
