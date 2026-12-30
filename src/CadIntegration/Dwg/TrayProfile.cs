using System;
using System.Collections.Generic;
using System.Linq;
using AcadPaletteSetXData.Core;

namespace ANcadXDataLuaWeb;

internal sealed class TrayProfile
{
    public readonly List<(double x, double y, double bulge)> Points = new();
    public readonly double Start, Depth;
    public TrayProfile(TrayPart.Member panel)
    {
        Start = -panel.Height/2;
        Depth = panel.Height;
        foreach (int i in new[] { 0, 1, 3, 2 })
        {
            var offset = panel.Corners[i] + panel.Start*(-1);
            Points.Add((offset.Dot(panel.X), offset.Dot(panel.Y), 0));
        }
    }

    public TrayProfile(TrayPart p, bool cut)
    {
        double t = cut ? p.Wall : 0, b = p.W/2-t, reach = p.R+p.W/2;
        Start = t;
        Depth = p.H;
        void Add(double x, double y, double bulge = 0) => Points.Add((x,y,bulge));
        void Box(double x1, double y1, double x2, double y2)
        {
            Add(x1,y1); Add(x2,y1); Add(x2,y2); Add(x1,y2);
        }
        switch (p.Kind)
        {
            case "console_wall":
                Start = -p.H/2;
                Depth = p.H;
                double back = -b-p.Offset;
                Add(back,0); Add(back,-p.H); Add(back+p.Wall,-p.H);
                Add(back+p.Wall,-p.Wall); Add(b,-p.Wall); Add(b,0);
                break;
            case "cover":
                Start = p.H;
                Depth = p.Wall;
                Box(0,-b,p.L,b);
                break;
            case "straight": Box(0,-b,p.L,b); break;
            case "tee_h": case "cross":
                double q = Math.Tan(Math.PI/8);
                Add(0,b,q); Add(reach-b,reach); Add(reach+b,reach,q); Add(2*reach,b);
                if (p.Kind == "cross")
                {
                    Add(2*reach,-b,q); Add(reach+b,-reach); Add(reach-b,-reach,q);
                }
                else Add(2*reach,-b);
                Add(0,-b);
                break;
            default:
                // The two arcs share a centre. Vertical profiles are extruded across the width.
                double a = Math.Abs(p.Angle), k = Math.Tan(a/4);
                double sign = Math.Sign(p.Angle), inner = reach-b, outer = reach+b;
                if (p.Vertical)
                {
                    bool up = p.Kind == "elbow_v_up";
                    sign = up ? 1 : -1;
                    reach = up ? p.R+p.H : p.R;
                    inner = p.R+(up ? 0 : t);
                    outer = p.R+p.H-(up ? t : 0);
                    Start = -b;
                    Depth = 2*b;
                }
                Add(0,sign*(reach-outer),sign*k);
                Add(outer*Math.Sin(a),sign*(reach-outer*Math.Cos(a)));
                Add(inner*Math.Sin(a),sign*(reach-inner*Math.Cos(a)),-sign*k);
                Add(0,sign*(reach-inner));
                break;
        }
    }
}

// New entities belong to the caller's transaction, including registration and commit.
internal sealed class TrayWrites : IXDataWriteTransaction
{
    public IReadOnlyList<EntityDataSnapshot> Snapshots { get; }
    private readonly Action<EntityDataSnapshot> write;
    private TrayWrites(IReadOnlyList<string> handles, Action<EntityDataSnapshot> write)
    {
        this.write = write;
        Snapshots = handles.Select(h => new EntityDataSnapshot(h, "3dSolid",
            Array.Empty<DataValue>(), Array.Empty<DataRecord>())).ToArray();
    }
    public static void Apply(Dictionary<string, TrayPart> parts, Action<EntityDataSnapshot> write) =>
        new XDataWriter(ids => new TrayWrites(ids, write)).WriteEach(parts.Keys.ToArray(),
            before => parts[before.Handle].Snapshot(before.Handle));
    public void Write(EntityDataSnapshot snapshot) => write(snapshot);
    public void Commit() { }
    public void Dispose() { }
}
