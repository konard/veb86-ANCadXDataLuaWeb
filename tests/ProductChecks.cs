using System;
using System.IO;
using System.Linq;
using Microsoft.Data.Sqlite;
using ANcadXDataLuaWeb.Catalog;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

static class ProductChecks
{
    public static async Task Run(Func<string,object,string,Task<JToken>> rpc)
    {
        void Check(bool ok, string label)
        {
            if (!ok) throw new Exception(label);
            Console.WriteLine("OK " + label);
        }
        Task<JToken> Call(string name, object args) => rpc("catalog."+name,args,null);
        // Exercise calculation without shipping synthetic rules to users.
        var fixture=Directory.CreateTempSubdirectory("products-");
        try
        {
            var root=Directory.CreateDirectory(Path.Combine(fixture.FullName,"data"));
            Directory.CreateDirectory(Path.Combine(root.FullName,"manufacturers"));
            foreach (var file in new[] {"system.sqlite","manufacturers/dkc.sqlite"})
                File.Copy(Path.Combine("data",file),Path.Combine(root.FullName,file));
            var path=Path.Combine(root.FullName,"manufacturers/dkc.sqlite");
            using (var db=new SqliteConnection(new SqliteConnectionStringBuilder {DataSource=path,Pooling=false}.ToString()))
            {
                db.Open();
                using var cmd=db.CreateCommand();
                cmd.CommandText="""
                    INSERT INTO DeviceCompatibility(device,target,type,condition,source,verified)
                    SELECT a.id,'DKC:'||b.article,'OTHER','["width","height","profile"]','fixture',0
                    FROM Device a, Device b WHERE a.article='35262' AND b.article IN ('35022','35264')
                    """;
                cmd.ExecuteNonQuery();
            }
            // Register a second manufacturer only in the temporary registry.
            var sample=Path.Combine(root.FullName,"manufacturers/test.sqlite");
            using (var db=new SqliteConnection(new SqliteConnectionStringBuilder {DataSource=sample,Pooling=false}.ToString()))
            {
                db.Open();
                using var cmd=db.CreateCommand();
                cmd.CommandText=File.ReadAllText("catalog/schemas/products.sql");
                cmd.ExecuteNonQuery();
                cmd.CommandText="""
                    ATTACH DATABASE $registry AS registry;
                    INSERT INTO registry.Manufacturer(code,name,kind,catalogDatabase,version)
                    VALUES('TEST','Fixture','manufacturer','manufacturers/test.sqlite','1');
                    WITH kinds(kind,family) AS (VALUES ('marker','F5'), ('cable_bend_limiter','F5'),
                      ('support','L5'), ('hanger','L5'), ('elbow_v_inner','L5'), ('elbow_v_outer','L5'))
                    INSERT INTO Device(manufacturer,article,generator,family,width,height,length,radius,thickness,source,verified,updated)
                    SELECT 'TEST',kind,kind,family,100,50,200,150,1,'fixture',1,'test' FROM kinds;
                    INSERT INTO DeviceParameters(device,key,unit,type,value,verified,source)
                    SELECT id,'rungWidth','mm','number',20,1,'fixture' FROM Device WHERE family='L5';
                    """;
                cmd.Parameters.AddWithValue("$registry",Path.Combine(root.FullName,"system.sqlite"));
                cmd.ExecuteNonQuery();
            }
            var products=new Products(fixture.FullName);
            var lua=new ANcadXDataLuaWeb.LuaPipelineHost(null,products);
            foreach (string kind in new[] {"marker","cable_bend_limiter","support","hanger","elbow_v_inner","elbow_v_outer"})
            {
                var plan=lua.Plan(Path.GetFullPath("profiles/trays"),new JArray(),JObject.FromObject(new {
                    uid="TEST:"+kind,layer="KNS",point=new {origin=new[]{0,0,0}} }));
                var part=ANcadXDataLuaWeb.TrayPart.Parse(plan["items"]).Single();
                Check(part.Members.Count>0 && (string)part.Data["DEVICE_Manufacturer"]=="TEST","second manufacturer "+kind);
                if (kind.StartsWith("elbow_v_"))
                    Check(Math.Sign((double)plan["items"][0]["ports"][1]["direction"][2])==
                        (kind=="elbow_v_inner"?1:-1),"ladder outlet "+kind);
            }
            Check(products.Check("DKC:35262","DKC:35022","OTHER")=="calculated","calculated profile");
            Check(products.Check("DKC:35262","DKC:35264","OTHER")=="incompatible","incompatible profile");
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            fixture.Delete(true);
        }
        var list = await Call("catalogs",new {});
        Check(list["catalogs"].Count() >= 2 && !list.ToString().Contains(".sqlite"), "registry without paths");
        Check((await Call("filters",new {manufacturer="DKC"}))["family"].Count()==3,"families from database");
        var groups = (await Call("search",new {manufacturer="DKC",groups=true,family="S5",generator="straight"}))["devices"];
        var treeBranch = groups.First(g => (int)g["total"] > 20);
        var page = (await Call("search",new {manufacturer="DKC",branch=treeBranch,offset=20,generator="straight"}))["devices"];
        Check(page.Any() && page.All(d => (string)d["family"]=="S5" && (string)d["deviceType"]==(string)treeBranch["deviceType"]),
            "tree branch across search pages");
        var elbow = (await Call("accessories",new {uid="DKC:35262"}))["accessories"].First(a => (string)a["target"]=="DKC:36002");
        Check((string)elbow["generator"]=="elbow_h90" && (string)elbow["name"]!=null,"accessory caption");
        var search = await Call("search",new { manufacturer="DKC",family="S5",width=100,height=50,limit=2 });
        Check(search["devices"].Count()==2 && search["devices"].All(d => (int)d["width"]==100),"filter and limit");
        Check(!(await Call("search",new {manufacturer="EQUIPMENT"}))["devices"].Any(),"separate equipment file");
        Check((await Call("generators",new {}))["forming"].Count()==6,"forming operations");
        Check((int)(await Call("product",new {uid="DKC:36014"}))["width"]==150,"CPO article");
        Check((string)(await Call("compatibility",new {uid="DKC:35262",target="DKC:35522",type="TRAY_COVER"}))["status"]=="confirmed",
            "documented cover");
        Check((string)(await Call("compatibility",new {uid="DKC:35262",target="DKC:35022",type="TRAY_ACCESSORY"}))["status"]=="unknown",
            "size alone is insufficient");
        Check(!(await Call("bom",new {uid="DKC:36047"}))["bom"].Any(),"ambiguous packing table");
        Check((await Call("bom",new {uid="DKC:38042"}))["bom"].Count()==2,"cover kit");
        Check((await Call("search",new {manufacturer="DKC",parameters=new {wireDiameter=3.8}}))["devices"].Any(),
            "typed parameter search");
        var origin = JObject.Parse("{origin:[0,0,0],rotationDeg:0}");
        Task<JToken> Plan(string article, JToken start=null, string form=null, string error=null, string connection=null) =>
            rpc("trays.plan",new {uid="DKC:"+article,layer="KNS",point=start??origin,@continue=start!=null,
                connection,inlet=400,mountHeight=50,angle=45,radius=150,cut=form=="trim"?(int?)500:null,form},error);
        await Plan("FC15010",error:"Начните переход");
        var pending = await Plan("35262");
        var tooltip = await rpc("trays.plan",new {uid="DKC:FC15010",layer="KNS",point=origin,previewOnly=true},null);
        Check(tooltip["planId"]==null && tooltip["items"][0]["members"].Any(),"preview without build token");
        await rpc("trays.build_batch",pending,null);
        await Plan("LX8304K",error:"не проверены");
        foreach (var (article,count) in new[] { ("35262",2), ("36002",2), ("36122",3), ("36182",4),
            ("36308",2), ("37519",3), ("36014",2), ("LL5020",2), ("LT5302",3), ("LX5302",4), ("LE5002",2) })
        {
            var item=(await Plan(article))["items"][0];
            Check(item["ports"].Count()==count && item["members"].Count()>=3,"geometry "+article);
            if (article=="36308") Check((int)item["ports"][1]["width"]==50,"reducer outlet");
            if (article=="LL5020") Check(item["members"].Count()==14,"two spars and twelve rungs");
        }
        foreach (string code in new[] {"37378","36562","37532","37252","LK0230","LK0203","38002","LR5100",
            "CM170600","CM180600","FC37304","FC34247","FC37306","LC0532","LC5320"})
        {
            var item=(await Plan(code))["items"][0];
            Check(item["members"].Any(),"accessory "+code);
            if (code=="LR5100") Check((int)item["ports"][1]["width"]==300,"L5 reduction");
            if (code=="37532") Check((int)item["ports"][2]["direction"][2]==1,"upward branch");
        }
        foreach (string form in new[] {"trim","bend","turn_h","turn_v","branch","cross_wire"})
        {
            var item=(await Plan("FC5010",form:form))["items"][0];
            Check((string)item["xdata"]["DEVICE_Code"]=="FC5010" && item["members"].All(m=>(bool)m["round"]),
                "wire stock "+form);
        }
        var branch=await rpc("trays.build_batch",await Plan("FC5010",form:"branch"),null);
        var branchSpec=await rpc("SYNC_FROM_DWG",new {profile="trays",
            handles=new[]{(string)branch["items"][0]["handle"]}},null);
        var kit=branchSpec["ui"]["tables"][0]["rows"].Single(r=>(string)r["code"]=="CM000511");
        Check((int)kit["total"]==3,"wire branch kits");
        await Plan("35262600",error:"толщина стенки");
        var extension=(await rpc("trays.plan",new {uid="DKC:35262600",point=origin,layer="KNS",wallThickness=0.7},null))["items"][0];
        Check((int)extension["members"][2]["w"]==98 && (int)extension["members"][0]["h"]==41 &&
              (int)extension["ports"][1]["width"]==100 && (double)extension["xdata"]["TRAY_ProjectWall"]==0.7,
              "extension profile and project wall");
        foreach (var (start,adapter,end) in new[] {
            ("35262","FC15010","FC5010"), ("LL5020","FC15020","FC5020"),
            ("LL5030","LR5100","LL5020"), ("35262","36308","35260"), ("35301","37601","35302") })
        {
            var first=await Plan(start);
            await rpc("trays.build_batch",first,null);
            var middle=await Plan(adapter,first["items"][0]["ports"][1]);
            await rpc("trays.build_batch",middle,null);
            var last=await rpc("trays.plan",new {uid="DKC:"+end,layer="KNS",@continue=true,
                portIndex=adapter=="37601"?1:0},null);
            var outlet=middle["items"][0]["ports"].Last();
            Check(JToken.DeepEquals(last["items"][0]["origin"],outlet["origin"]),"route through "+adapter);
        }
        var straight=await Plan("35262");
        await rpc("trays.build_batch",new {items=straight["items"]},"Нет плана");
        await rpc("trays.build_batch",straight,null);
        await rpc("trays.build_batch",straight,"Обновите план");
        var port=straight["items"][0]["ports"][1];
        await Plan("35264",port,error:"порт");
        var fitting=await Plan("36002",port);
        var floors=fitting["items"][0]["members"].Where(m=>(double)m["w"]==100).ToArray();
        for (int i=1;i<floors.Length;i++)
            Check(JToken.DeepEquals(floors[i-1]["corners"][3],floors[i]["corners"][1]),"continuous outer edge");
        var batch=await rpc("trays.build_batch",fitting,null);
        var report=await rpc("SYNC_FROM_DWG",new {profile="trays",handles=new[]{(string)batch["items"][0]["handle"]}},null);
        var rows=report["ui"]["tables"][0]["rows"];
        var screws=rows.Single(r=>(string)r["code"]=="CM010610");
        Check(rows.Count()==5 && (int)screws["quantity"]==12 && (int)screws["total"]==0,"included screws excluded from purchase");
        foreach (var (stock,mode,component,n) in new[] {
            ("FC5010","CM000511","CM000511",3), ("FC5010","FC37304","FC37304",2),
            ("35262","male-female","CM010610",3) })
        {
            var first=await Plan(stock,connection:mode);
            var a=await rpc("trays.build_batch",first,null);
            var second=await Plan(stock,first["items"][0]["ports"][1],connection:mode);
            var b=await rpc("trays.build_batch",second,null);
            var handles=new[]{(string)a["items"][0]["handle"],(string)b["items"][0]["handle"]};
            var spec=await rpc("SYNC_FROM_DWG",new {profile="trays",handles},null);
            var line=spec["ui"]["tables"][0]["rows"].Single(r=>(string)r["code"]==component);
            Check((int)line["quantity"]==n,"joint "+mode);
        }
    }
}
