using System;
using System.Collections.Generic;
using System.Linq;
using AcadPaletteSetXData.Core;
using Newtonsoft.Json.Linq;

namespace ANcadXDataLuaWeb;

internal readonly struct Axis
{
    public readonly double X, Y, Z;
    public Axis(double x, double y, double z) => (X,Y,Z) = (x,y,z);
    public static Axis operator +(Axis a, Axis b) => new(a.X+b.X, a.Y+b.Y, a.Z+b.Z);
    public static Axis operator *(Axis a, double k) => new(a.X*k, a.Y*k, a.Z*k);
    public double Dot(Axis b) => X*b.X + Y*b.Y + Z*b.Z;
    public Axis Cross(Axis b) => new(Y*b.Z-Z*b.Y, Z*b.X-X*b.Z, X*b.Y-Y*b.X);
    public double[] Values => new[] { X, Y, Z };
}

// Local X follows the tray. Y spans its width and Z points out of the open top.
internal sealed class TrayPart
{
    public readonly string Kind, Layer;
    public readonly Axis Origin, X, Y, Z;
    public readonly double W, H, R, Wall, L, Angle, Offset;
    public readonly JObject Data;
    public readonly List<Member> Members = new();

    public sealed class Member
    {
        public readonly Axis Start, End, X, Y, Z;
        public readonly double Width, Height, Length;
        public readonly bool Round;
        public readonly Axis[] Corners;

        public Member(JToken member)
        {
            Start = Vector(member["a"]);
            End = Vector(member["b"]);
            Width = Number(member["w"]);
            Height = Number(member["h"]);
            Round = (bool)member["round"];
            var delta = End + Start*(-1);
            Length = Math.Sqrt(delta.Dot(delta));
            if (Length < 1e-6 || Width <= 0 || Height <= 0) throw new ArgumentException("Размер детали");
            X = delta*(1/Length);
            var side = Vector(member["up"]).Cross(X);
            double scale = Math.Sqrt(side.Dot(side));
            if (scale < 1e-6) throw new ArgumentException("Ось детали");
            Y = side*(1/scale);
            Z = X.Cross(Y);
            if (member["corners"] is JArray corners)
            {
                Corners = corners.Select(Vector).ToArray();
                if (Corners.Length != 4 || Corners.Any(c => Math.Abs((c+Start*(-1)).Dot(Z)) > 1e-6))
                    throw new ArgumentException("Контур панели");
            }
        }
    }

    public readonly List<JObject> Ports = new();
    public bool Vertical => Kind == "elbow_v_up" || Kind == "elbow_v_down";
    // Cyclic permutation for the bracket; the vertical profile lies in XZ.
    public Axis U => Kind == "console_wall" ? Y : X;
    public Axis V => Kind == "console_wall" || Vertical ? Z : Y;
    public Axis Normal => U.Cross(V);
    public Axis World(double x, double y, double z) => Origin + X*x + Y*y + Z*z;

    private static double Number(JToken value)
    {
        if ((value?.Type != JTokenType.Float && value?.Type != JTokenType.Integer) ||
            !(Math.Abs((double)value) <= 1e10)) throw new ArgumentException("Некорректное число КНС.");
        return (double)value;
    }

    private static Axis Vector(JToken value) => value is JArray a && a.Count == 3
        ? new(Number(a[0]), Number(a[1]), Number(a[2])) : throw new ArgumentException("Ожидаются три координаты.");

    public TrayPart(JToken item)
    {
        Kind = (string)item["genType"];
        Layer = (string)item["layer"];
        var d = item["dims"] as JObject ?? throw new ArgumentException("Нет dims.");
        W = Number(d["w"]); H = Number(d["h"]); R = Number(d["r"]);
        Wall = Number(d["wall"]); L = Number(d["l"]);
        Offset = Number(d["offset"] ?? 50);
        Angle = Number(item["angleDeg"] ?? 90) * Math.PI / 180;
        if (item["members"] is JArray members)
        {
            if (members.Count is < 1 or > 2048 || item["ports"] is not JArray ports || ports.Count is < 1 or > 4)
                throw new ArgumentException("Состав изделия");
            Members.AddRange(members.Select(m => new Member(m)));
            foreach (JObject port in ports)
            {
                Vector(port["origin"]);
                Vector(port["direction"]);
                Vector(port["up"]);
                if (port != ports.First) Ports.Add(port);
            }
        }
        if (string.IsNullOrWhiteSpace(Layer) || Layer.IndexOfAny("<>/\\\":;?*|,=".ToCharArray()) >= 0 ||
            Wall <= 0 || W <= 0 || H <= 0 || R < 0 || L < 0 || Offset < 0 ||
            Members.Count == 0 && (W <= 2*Wall || H <= Wall || (Kind == "tee_h" || Kind == "cross") && R <= 0 ||
            (Vertical || Kind == "elbow_h") && (R <= 0 || Math.Abs(Angle) >= Math.PI || Angle == 0)))
            throw new ArgumentException("Проверьте слой и размеры КНС.");
        Origin = Vector(item["origin"]);
        double yaw = Number(item["rotationDeg"] ?? 0) * Math.PI / 180;
        double pitch = Number(item["pitchDeg"] ?? 0) * Math.PI / 180;
        double roll = Number(item["rollDeg"] ?? 0) * Math.PI / 180;
        X = new(Math.Cos(yaw)*Math.Cos(pitch), Math.Sin(yaw)*Math.Cos(pitch), Math.Sin(pitch));
        var side = new Axis(-Math.Sin(yaw), Math.Cos(yaw), 0);
        Y = side*Math.Cos(roll) + X.Cross(side)*Math.Sin(roll);
        Z = X.Cross(Y);
        if (item["direction"] != null)
        {
            X = Vector(item["direction"]);
            Z = Vector(item["up"]);
            if (Math.Abs(X.Dot(X)-1) + Math.Abs(Z.Dot(Z)-1) + Math.Abs(X.Dot(Z)) > 1e-7)
                throw new ArgumentException("Проверьте оси КНС.");
            Y = Z.Cross(X);
        }
        void Port(Axis point, Axis direction, Axis up) => Ports.Add(JObject.FromObject(new {
            origin = point.Values, direction = direction.Values, up = up.Values
        }));
        double reach = R+W/2;
        double a = Math.Abs(Angle), c = Math.Cos(a), s = Math.Sin(a);
        if (Members.Count == 0) switch (Kind)
        {
            case "straight": case "cover":
                if (L <= 0) throw new ArgumentException("Нулевая длина.");
                Port(World(L,0,0), X, Z);
                break;
            case "tee_h": case "cross":
                Port(World(2*reach,0,0), X, Z);
                Port(World(reach,reach,0), Y, Z);
                if (Kind == "cross") Port(World(reach,-reach,0), Y*(-1), Z);
                break;
            case "elbow_h":
                var sign = Math.Sign(Angle);
                Port(World(reach*s,sign*reach*(1-c),0), X*c+Y*(sign*s), Z);
                break;
            case "elbow_v_up": case "elbow_v_down":
                var v = Kind == "elbow_v_up" ? 1 : -1;
                var radius = v > 0 ? R+H : R;
                Port(World(radius*s,0,v*radius*(1-c)), X*c+Z*(v*s), Z*c+X*(-v*s));
                break;
            case "console_wall": break;
            default: throw new ArgumentException("Неизвестный genType.");
        }
        Data = item["xdata"]?.DeepClone() as JObject ?? throw new ArgumentException("Нет XData.");
        foreach (var key in new[] { "DEVICE_Code", "DEVICE_Name" })
            if (Data[key]?.Type != JTokenType.String || string.IsNullOrWhiteSpace((string)Data[key]))
                throw new ArgumentException("Нет XData " + key);
        foreach (var pair in Data.Properties())
        {
            if (string.IsNullOrWhiteSpace(pair.Name) || new[] { XDataV2.DeviceIdKey, XDataV2.FormatKey,
                XDataV2.TemplateKey }.Contains(pair.Name, StringComparer.OrdinalIgnoreCase))
                throw new ArgumentException("Некорректный ключ XData.");
            if (pair.Value.Type != JTokenType.String) Number(pair.Value);
        }
        Data[XDataV2.DeviceIdKey] = XDataV2.NewDeviceId(Guid.NewGuid());
        Data["TRAY_GenType"] = Kind;
        Data["TRAY_Size"] = FormattableString.Invariant($"{W}×{H}");
        Data["TRAY_Length"] = L;
        Data["TRAY_W"] = W;
        Data["TRAY_H"] = H;
        Data["TRAY_R"] = R;
        Data["TRAY_WALL"] = Wall;
        Data["DEVICE_Manufacturer"] ??= "";
        Data["TRAY_In"] = new JArray(Origin.Values);
        for (int i = 0; i < Ports.Count; i++)
            Data["TRAY_Out"+i] = Ports[i]["origin"];
    }

    public EntityDataSnapshot Snapshot(string handle)
    {
        var values = new List<DataValue> { new(1001, DrawingNames.RegApp), new(1070, (short)2),
            new(1000, "TEMPLATE"), new(1000, "CableTray3D") };
        foreach (var pair in Data)
        {
            values.Add(new(1000, pair.Key));
            // DXF 1011 positions follow the owning solid through MOVE, COPY and ROTATE.
            values.Add(pair.Value.Type switch
            {
                JTokenType.Array => new DataValue(1011, pair.Value.ToObject<double[]>()),
                JTokenType.String => new DataValue(1000, (string)pair.Value),
                _ => new DataValue(1040, (double)pair.Value)
            });
        }
        return new(handle, "3dSolid", values, Array.Empty<DataRecord>());
    }

    public static TrayPart[] Parse(JToken items) => items is JArray a && a.Count > 0
        ? a.Select(i => new TrayPart(i)).ToArray() : throw new ArgumentException("Ожидается массив items.");
}
