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
            var vertices = args["part"] == null && args["uid"] == null ? drawing.PathVertices() : new JArray();
            var plan = lua.Plan(Path.Combine(profiles, "trays"), vertices, args);
            plan["document"] = session.Id;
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
            return session.Result = command == "TRAYS.PICK_POINT"
                ? new { document = session.Id, point = drawing.PickPoint() }
                : new { document = session.Id, items = drawing.Build(TrayPart.Parse(args["items"])) };
        }
        catch (Exception error) { session.Error = error.Message; throw; }
    }
}
