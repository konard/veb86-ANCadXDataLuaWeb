using System;
using System.Collections.Generic;
using System.Linq;
using AcadPaletteSetXData.Core;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Newtonsoft.Json.Linq;
using Application = Autodesk.AutoCAD.ApplicationServices.Core.Application;

namespace ANcadXDataLuaWeb;

internal static class TraySolidBuilder
{
    private static Solid3d Extrude(TrayProfile profile)
    {
        using var curve = new Polyline();
        foreach (var point in profile.Points)
            curve.AddVertexAt(curve.NumberOfVertices, new Point2d(point.x, point.y), point.bulge, 0, 0);
        curve.Closed = true;
        using var curves = new DBObjectCollection { curve };
        using var regions = Region.CreateFromCurves(curves);
        if (regions.Count != 1)
        {
            foreach (DBObject region in regions) region.Dispose();
            throw new InvalidOperationException("Проверьте контур КНС.");
        }
        using var face = (Region)regions[0];
        var body = new Solid3d();
        try
        {
            body.Extrude(face, face.Normal.Z < 0 ? -profile.Depth : profile.Depth, 0);
            body.TransformBy(Matrix3d.Displacement(Vector3d.ZAxis * profile.Start));
            return body;
        }
        catch { body.Dispose(); throw; }
    }

    private static Solid3d Assemble(TrayPart part)
    {
        Solid3d result = null;
        try
        {
            foreach (var m in part.Members)
            {
                using var piece = m.Corners == null ? new Solid3d() : Extrude(new TrayProfile(m));
                if (m.Corners != null)
                    piece.TransformBy(Matrix3d.AlignCoordinateSystem(Point3d.Origin, Vector3d.XAxis, Vector3d.YAxis, Vector3d.ZAxis,
                        new Point3d(m.Start.Values), new Vector3d(m.X.Values), new Vector3d(m.Y.Values), new Vector3d(m.Z.Values)));
                else
                {
                    if (m.Round) piece.CreateFrustum(m.Length, m.Width/2, m.Height/2, m.Width/2);
                    else piece.CreateBox(m.Width, m.Height, m.Length);
                    var box = piece.GeometricExtents;
                    var mid = box.MinPoint + (box.MaxPoint - box.MinPoint)*0.5;
                    piece.TransformBy(Matrix3d.AlignCoordinateSystem(mid, Vector3d.XAxis, Vector3d.YAxis, Vector3d.ZAxis,
                        new Point3d(((m.Start + m.End)*0.5).Values), new Vector3d(m.Y.Values),
                        new Vector3d(m.Z.Values), new Vector3d(m.X.Values)));
                }
                if (result == null) result = (Solid3d)piece.Clone();
                else result.BooleanOperation(BooleanOperationType.BoolUnite, piece);
            }
            return result;
        }
        catch { result?.Dispose(); throw; }
    }

    public static Solid3d Create(TrayPart p)
    {
        Vector3d Vector(Axis a) => new(a.X,a.Y,a.Z);
        var body = p.Members.Count > 0 ? Assemble(p) : Extrude(new TrayProfile(p, false));
        try
        {
            if (p.Members.Count == 0 && p.Kind != "cover" && p.Kind != "console_wall")
            {
                using var cavity = Extrude(new TrayProfile(p, true));
                body.BooleanOperation(BooleanOperationType.BoolSubtract, cavity);
            }
            var frame = Matrix3d.AlignCoordinateSystem(Point3d.Origin, Vector3d.XAxis, Vector3d.YAxis, Vector3d.ZAxis,
                new Point3d(p.Origin.Values), Vector(p.Members.Count > 0 ? p.X : p.U), Vector(p.Members.Count > 0 ? p.Y : p.V),
                Vector(p.Members.Count > 0 ? p.Z : p.Normal));
            body.TransformBy(frame);
            return body;
        }
        catch { body.Dispose(); throw; }
    }
}

internal sealed partial class AutoCadDrawing
{
    public JArray Build(TrayPart[] parts)
    {
        if (!document.Editor.IsQuiescent) throw new InvalidOperationException("Завершите команду AutoCAD.");
        using var locked = document.LockDocument(DocumentLockMode.Write, "TRAYS_BUILD", "3D Трассы", false);
        using var tx = Db.TransactionManager.StartTransaction();
        var layers = (LayerTable)tx.GetObject(Db.LayerTableId, OpenMode.ForRead);
        var apps = (RegAppTable)tx.GetObject(Db.RegAppTableId, OpenMode.ForRead);
        if (!apps.Has(DrawingNames.RegApp))
        {
            apps.UpgradeOpen();
            using var app = new RegAppTableRecord { Name = DrawingNames.RegApp };
            apps.Add(app);
            tx.AddNewlyCreatedDBObject(app, true);
        }
        var blocks = (BlockTable)tx.GetObject(Db.BlockTableId, OpenMode.ForRead);
        var model = (BlockTableRecord)tx.GetObject(blocks[BlockTableRecord.ModelSpace], OpenMode.ForWrite);
        void Append(Entity entity, string layer)
        {
            if (!layers.Has(layer))
            {
                if (!layers.IsWriteEnabled) layers.UpgradeOpen();
                using var record = new LayerTableRecord { Name = layer };
                layers.Add(record);
                tx.AddNewlyCreatedDBObject(record, true);
            }
            entity.LayerId = layers[layer];
            model.AppendEntity(entity);
            tx.AddNewlyCreatedDBObject(entity, true);
        }
        var result = new JArray();
        var created = new Dictionary<string, TrayPart>();
        foreach (var p in parts)
        {
            using var solid = TraySolidBuilder.Create(p);
            Append(solid, p.Layer);
            var handle = solid.Handle.ToString();
            created.Add(handle, p);
            var box = solid.GeometricExtents;
            result.Add(JObject.FromObject(new { handle, extents = new { min = box.MinPoint.ToArray(),
                max = box.MaxPoint.ToArray() }, ports = p.Ports }));
            foreach (var port in p.Ports)
            {
                using var node = new DBPoint(new Point3d(port["origin"].ToObject<double[]>()));
                Append(node, "Defpoints");
            }
        }
        TrayWrites.Apply(created, snapshot =>
        {
            var entity = (Entity)tx.GetObject(Resolve(snapshot.Handle), OpenMode.ForWrite);
            using var buffer = new ResultBuffer(snapshot.XData.Select(d =>
                new TypedValue(d.TypeCode, d.TypeCode == 1011 ? new Point3d((double[])d.Value) : d.Value)).ToArray());
            entity.XData = buffer;
        });
        tx.Commit();
        return result;
    }

    public object PickPoint()
    {
        using var locked = document.LockDocument();
        var editor = document.Editor;
        Application.MainWindow.Focus();
        var old = Application.GetSystemVariable("OSMODE");
        try
        {
            Application.SetSystemVariable("OSMODE", (Convert.ToInt32(old) & 16383) | 8);
            var point = editor.GetPoint("\nТочка вставки КНС (узел торца): ");
            if (point.Status != PromptStatus.OK) throw new OperationCanceledException("Вставка отменена.");
            var angle = editor.GetAngle(new PromptAngleOptions("\nНаправление: ")
                { UseBasePoint = true, BasePoint = point.Value });
            if (angle.Status != PromptStatus.OK) throw new OperationCanceledException("Вставка отменена.");
            var ucs = editor.CurrentUserCoordinateSystem;
            var direction = new Vector3d(Math.Cos(angle.Value), Math.Sin(angle.Value), 0).TransformBy(ucs);
            return new { origin = point.Value.TransformBy(ucs).ToArray(), direction = direction.ToArray(),
                up = Vector3d.ZAxis.TransformBy(ucs).ToArray(), rotationDeg = angle.Value*180/Math.PI };
        }
        finally { Application.SetSystemVariable("OSMODE", old); }
    }

    public JArray PathVertices()
    {
        using var locked = document.LockDocument();
        using var tx = Db.TransactionManager.StartOpenCloseTransaction();
        var pick = document.Editor.SelectImplied();
        var points = new JArray();
        if (pick.Status == PromptStatus.OK && pick.Value.Count == 1)
        {
            var entity = tx.GetObject(pick.Value.GetObjectIds()[0], OpenMode.ForRead);
            if (entity is Polyline line && !line.Closed && !line.HasBulges)
                for (int i = 0; i < line.NumberOfVertices; i++) points.Add(new JArray(line.GetPoint3dAt(i).ToArray()));
            if (entity is Polyline3d path && !path.Closed && path.PolyType == Poly3dType.SimplePoly)
                foreach (ObjectId id in path)
                    points.Add(new JArray(((PolylineVertex3d)tx.GetObject(id, OpenMode.ForRead)).Position.ToArray()));
        }
        if (points.Count < 2) throw new ArgumentException("Выделите одну открытую Polyline / 3DPolyline из отрезков.");
        return points;
    }
}
