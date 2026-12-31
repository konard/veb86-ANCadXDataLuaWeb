using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;

namespace ANcadXDataLuaWeb;

internal sealed partial class CatalogModule
{
    private sealed class TraySession
    {
        public readonly string Id = Guid.NewGuid().ToString("N");
        public string Operation, Error;
        public object Result;
        public string PlanId;
        public JArray Plan, Outputs;
    }
    private readonly Dictionary<object, TraySession> traySessions = new();

    private object Trays(string command, JObject args)
    {
        var drawing = active();
        if (!traySessions.TryGetValue(drawing.Document, out var session))
            traySessions[drawing.Document] = session = new TraySession();
        if (args["document"] != null && (string)args["document"] != session.Id)
            throw new InvalidOperationException("Изменился активный чертёж.");
        if (command == "TRAYS.PLAN")
        {
            if (args["uid"] != null && (bool?)args["continue"] == true)
            {
                int index = (int?)args["portIndex"] ?? 0;
                if (index < 0 || session.Outputs == null || index >= session.Outputs.Count)
                    throw new InvalidOperationException("Нет выходного порта изделия");
                args["point"] = session.Outputs[index];
            }
            var vertices = args["part"] == null && args["uid"] == null ? drawing.PathVertices() : new JArray();
            var plan = lua.Plan(Path.Combine(profiles, "trays"), vertices, args);
            plan["document"] = session.Id;
            if (args["uid"] != null && (bool?)args["previewOnly"] != true)
            {
                session.Plan = (JArray)plan["items"].DeepClone();
                session.PlanId = Guid.NewGuid().ToString("N");
                plan["planId"] = session.PlanId;
            }
            return plan;
        }
        // A prompt or ACIS operation can outlast the HTTP deadline. Retrieve its
        // result on the next Idle dispatch without replaying a drawing mutation.
        string operation = (string)args["operation"];
        if (command == "TRAYS.RESULT")
        {
            if (operation == null || operation != session.Operation)
                throw new InvalidOperationException("Нет результата операции в этом чертеже.");
            if (session.Error != null) throw new InvalidOperationException(session.Error);
            return session.Result;
        }
        session.Operation = operation;
        session.Error = null;
        try
        {
            if (command == "TRAYS.PICK_POINT")
                return session.Result = new { document = session.Id, point = drawing.PickPoint() };
            var items = args["items"];
            if (args["planId"] != null)
            {
                if (session.Plan == null || (string)args["planId"] != session.PlanId)
                    throw new InvalidOperationException("Обновите план изделия");
                items = session.Plan;
            }
            else if (items is JArray array)
                foreach (var item in array)
                    if (item["members"] != null || item["xdata"]?["TRAY_UID"] != null)
                        throw new InvalidOperationException("Нет плана изделия");
            var parts = TrayPart.Parse(items);
            var result = drawing.Build(parts);
            session.Outputs = session.Plan == items ? new JArray(parts[0].Ports) : null;
            session.Plan = null;
            return session.Result = new { document = session.Id, items = result };
        }
        catch (Exception error) { session.Error = error.Message; throw; }
    }
}
