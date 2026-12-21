using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ClosedXML.Excel;
using Microsoft.Data.Sqlite;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ANcadXDataLuaWeb;

internal sealed class CatalogProvider
{
    private readonly Dictionary<string, (DateTime Modified, JObject Data)> cache = new();
    public void Clear() => cache.Clear();

    public JObject Get(string directory)
    {
        string path = Path.Combine(directory, "catalog.sqlite");
        if (!File.Exists(path)) return new JObject();
        var modified = File.GetLastWriteTimeUtc(path);
        if (cache.TryGetValue(path, out var entry) && entry.Modified == modified) return entry.Data;

        var result = new JObject();
        using var connection = Open(path, SqliteOpenMode.ReadOnly);
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT name FROM sqlite_master WHERE type='table' AND name NOT GLOB 'sqlite_*'";
        var tables = new List<string>();
        using (var names = command.ExecuteReader())
            while (names.Read()) tables.Add(names.GetString(0));

        foreach (var table in tables)
        {
            command.CommandText = "SELECT * FROM \"" + table.Replace("\"", "\"\"") + "\"";
            using var rows = command.ExecuteReader();
            var data = new JArray();
            while (rows.Read())
            {
                var row = new JObject();
                for (int i = 0; i < rows.FieldCount; i++)
                {
                    if (rows.IsDBNull(i)) continue;
                    var value = rows.GetValue(i);
                    row[rows.GetName(i)] = value is byte[] bytes ? Convert.ToBase64String(bytes) : new JValue(value);
                }
                data.Add(row);
            }
            result[table] = data;
        }
        cache[path] = (modified, result);
        return result;
    }

    internal static SqliteConnection Open(string path, SqliteOpenMode mode)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
            { DataSource = path, Mode = mode, Pooling = false }.ToString());
        connection.Open();
        return connection;
    }
}

internal static class Storage
{
    private static string DirectoryFor(string root, string name)
    {
        if (string.IsNullOrEmpty(root)) throw new InvalidOperationException("Каталог не задан.");
        string path = Path.Combine(root, name);
        if ((Directory.CreateDirectory(root).Attributes & FileAttributes.ReparsePoint) != 0 ||
            (Directory.CreateDirectory(path).Attributes & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Ссылки на каталоги запрещены.");
        return path;
    }

    public static string Snapshot(string root, string name, string profile, JObject state)
    {
        var directory = DirectoryFor(root, "snapshots");
        if (string.IsNullOrEmpty(name)) name = FileName(profile, "sqlite");
        var path = Path.GetFullPath(Path.Combine(directory, name));
        if (!string.Equals(Path.GetDirectoryName(path), directory, StringComparison.OrdinalIgnoreCase) ||
            !Regex.IsMatch(Path.GetFileName(path), @"\A[\w -][\w .-]*\.sqlite\z"))
            throw new IOException("Укажите имя .sqlite в каталоге snapshots.");
        using (File.Open(path, FileMode.CreateNew, FileAccess.Write)) { }
        try
        {
            using var db = CatalogProvider.Open(path, SqliteOpenMode.ReadWrite);
            using var command = db.CreateCommand();
            command.CommandText = "CREATE TABLE snapshot(profile TEXT, created_utc TEXT, state TEXT);" +
                "INSERT INTO snapshot VALUES ($profile, datetime('now'), $state);";
            command.Parameters.AddWithValue("$profile", profile);
            command.Parameters.AddWithValue("$state", state.ToString(Formatting.None));
            command.ExecuteNonQuery();
        }
        catch { File.Delete(path); throw; }
        return Path.GetFileName(path);
    }

    private static string FileName(string profile, string suffix) =>
        $"{profile}_{DateTime.UtcNow:yyyyMMdd_HHmmss}_{Guid.NewGuid():N}.{suffix}";

    public static string Export(string widgets, Profile profile, JObject state, string sheet)
    {
        var table = state["ui"]["tables"].SingleOrDefault(t => (string)t["id"] == sheet)
            ?? throw new InvalidDataException("Неизвестная таблица.");
        var file = FileName(profile.Id, "xlsx");
        var path = Path.Combine(DirectoryFor(widgets, "_exports"), file);
        using var book = new XLWorkbook(Path.Combine(profile.Directory, "template.xlsx"));
        var worksheet = book.Worksheet(sheet);
        var columns = table["columns"].ToArray();
        for (int i = 0; i < columns.Length; i++)
            worksheet.Cell(1, i + 1).Value = (string)columns[i]["title"];
        int row = 2;
        foreach (var item in table["rows"])
        {
            for (int i = 0; i < columns.Length; i++)
            {
                var value = item[(string)columns[i]["field"]];
                if (value is JValue scalar) worksheet.Cell(row, i + 1).Value = XLCellValue.FromObject(scalar.Value);
            }
            row++;
        }
        var output = File.Open(path, FileMode.CreateNew, FileAccess.ReadWrite);
        try
        {
            using (output)
            {
                book.SaveAs(output);
                if (output.Length > 8 * 1024 * 1024)
                    throw new IOException("Файл превышает лимит AcadHttpServer (8 МБ).");
            }
        }
        catch { File.Delete(path); throw; }
        return "/widgets/_exports/" + file;
    }
}
