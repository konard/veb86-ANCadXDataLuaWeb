using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using ClosedXML.Excel;
using AcadPaletteSetXData.Core;
using Newtonsoft.Json.Linq;

static class TrayChecks
{
    public static async Task Run(Func<string,object,string,Task<JToken>> rpc, SampleDrawing drawing, HttpClient client)
    {
        void Check(bool ok, string label)
        {
            if (!ok) throw new Exception(label);
            Console.WriteLine("OK " + label);
        }
        var code = "DEMO-S5-1";
        var layer = "ЭО_Лотки_3D";
        var plan = await rpc("trays.plan", new { code, layer, step = 1500, offset = 50 }, null);
        var items = (JArray)plan["items"];
        var straight = items.Where(i => (string)i["genType"] == "straight").ToArray();
        Check(straight.Length == 6 && (double)straight[2]["dims"]["l"] == 300 &&
            items.Count(i => (string)i["genType"] == "console_wall") == 10, "stock lengths, trim and supports");
        int commits = drawing.Commits;
        var bad = items.DeepClone();
        bad.Last["xdata"]["DEVICE_Name"] = new string('x', 256);
        await rpc("trays.build_batch", new { items = bad }, "255");
        bad.Last["dims"]["wall"] = 100;
        await rpc("trays.build_batch", new { items = bad }, "размеры");
        Check(drawing.Commits == commits, "atomic rejection");
        var result = await rpc("trays.build_batch", new { items, operation = "test" }, null);
        Check(JToken.DeepEquals(result, await rpc("trays.result", new { operation = "test" }, null))
            && drawing.Commits == commits+1, "one batch, recoverable response");
        JToken port = null;
        for (int i = 0; i < items.Count; i++)
        {
            if ((string)items[i]["genType"] == "console_wall") continue;
            if (port != null)
                Check(port["origin"].Values<double>().Zip(items[i]["origin"].Values<double>())
                    .All(v => Math.Abs(v.First-v.Second)<1e-7), "port continuity");
            port = result["items"][i]["ports"][0];
        }
        var report = await rpc("SYNC_FROM_DWG", new { profile="trays", reserve=10 }, null);
        var rows = report["ui"]["tables"][0]["rows"];
        Check((int)rows.Single(r => (string)r["code"] == "S5-P")["total"] == 14 &&
            (int)rows.Single(r => (string)r["code"] == code)["total"] == 7, "seven joints and stock reserve");
        var export = await rpc("EXPORT_XLSX", new { profile="trays", sheet="trays", session=report["session"] }, null);
        using var stream = new MemoryStream(await client.GetByteArrayAsync((string)export["downloadUrl"]));
        using var book = new XLWorkbook(stream);
        Check(book.Worksheet("trays").Cell("E2").GetDouble() == 7, "tray workbook");
        // Simulate AutoCAD transforming the first section's WCS XData on MOVE.
        var first = drawing.Objects[(string)result["items"][0]["handle"]];
        var moved = first.XData.Select(v => v.TypeCode == 1011
            ? new DataValue(1011, ((double[])v.Value).Select(n => n+10).ToArray()) : v).ToArray();
        drawing.Objects[first.Handle] = new EntityDataSnapshot(first.Handle, first.EntityType, moved, first.Records);
        var disconnected = await rpc("SYNC_FROM_DWG", new { profile="trays" }, null);
        Check((int)disconnected["ui"]["tables"][0]["rows"].Single(r => (string)r["code"] == "S5-P")["total"] == 12,
            "one disconnected joint after MOVE");
        drawing.Objects[first.Handle] = first;
        var tee = new {
            genType="tee_h", dims=new { w=200, h=80, r=100, wall=1, l=0 },
            origin=new[] { 1500,200,2000 }, rotationDeg=90, pitchDeg=0, layer,
            xdata=new { DEVICE_Name="Ответвитель DPT 200x80", DEVICE_Code="36144KHDZ" }
        };
        var rotated = (await rpc("trays.build_batch", new { items=new[] { tee } }, null))["items"][0];
        Check(rotated["ports"][1]["origin"].Values<double>().SequenceEqual(new double[] {1300,400,2000}) &&
            (double)rotated["extents"]["max"][2] == 2080, "rotated DPT branch and extents");
        var path = drawing.Vertices;
        drawing.Vertices = JArray.Parse("[[0,0,0],[100,0,0],[100,2000,0]]");
        await rpc("trays.plan", new { code, layer, step=1500 }, "короче");
        drawing.Vertices = JArray.Parse("[[0,0,0],[4000,0,0],[6500,-2500,0]]");
        var angled = await rpc("trays.plan", new { code, layer, step=1000 }, null);
        var bend = angled["items"].Single(i => (string)i["genType"] == "elbow_h");
        Check((string)bend["xdata"]["DEVICE_Code"] == "DEMO-S5-3" &&
            Math.Abs((double)bend["angleDeg"]+45)<1e-7, "clockwise 45 degree catalog fitting");
        drawing.Vertices = JArray.Parse("[[0,0,0],[0,0,4000],[2000,2000,4000]]");
        var rise = await rpc("trays.plan", new { code, layer, step=1500 }, null);
        Check(rise["items"].Any(i => (string)i["genType"] == "elbow_v_down"), "vertical first span");
        drawing.Vertices = path;
        var pick = await rpc("trays.pick_point", new {}, null);
        foreach (var part in new[] { "tee_h", "cross", "elbow_h45", "elbow_v_down", "cover" })
        {
            var single = await rpc("trays.plan", new { code, layer, part, point=pick["point"] }, null);
            var batch = await rpc("trays.build_batch", single, null);
            Check(batch["items"][0]["ports"].Count() == (part=="tee_h" ? 2 : part=="cross" ? 3 : 1), part);
        }
    }
}
