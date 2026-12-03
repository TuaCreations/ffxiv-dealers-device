using DealersDevice.Core.Roulette;
using Newtonsoft.Json;

namespace DealersDevice;

/// <summary>Keeps the dealer's table (seats, bets, tabs, history) in its own file, so a reload or crash loses nothing.</summary>
internal static class TableStore
{
    private static string FilePath => Path.Combine(Services.PluginInterface.GetPluginConfigDirectory(), "roulette-table.json");

    private static readonly JsonSerializerSettings Settings = new()
    {
        Formatting = Formatting.Indented,
        ObjectCreationHandling = ObjectCreationHandling.Replace,
    };

    public static RouletteTable Load(HouseRules rules)
    {
        RouletteTable table;
        try
        {
            table = File.Exists(FilePath)
                ? JsonConvert.DeserializeObject<RouletteTable>(File.ReadAllText(FilePath), Settings) ?? new RouletteTable()
                : new RouletteTable();
        }
        catch (Exception e)
        {
            Services.Log.Error(e, "Couldn't read the saved table. Starting a fresh one and keeping the old file.");
            if (File.Exists(FilePath))
                File.Copy(FilePath, FilePath + $".broken-{DateTime.UtcNow:yyyyMMddHHmmss}", true);
            table = new RouletteTable();
        }
        // Tabs must match names case-insensitively, whatever the file did.
        table.Ledger.Tabs = new Dictionary<string, long>(table.Ledger.Tabs, StringComparer.OrdinalIgnoreCase);
        table.Rules = rules;
        return table;
    }

    public static void Save(RouletteTable table)
    {
        try
        {
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonConvert.SerializeObject(table, Settings));
            File.Move(tmp, FilePath, true);
        }
        catch (Exception e)
        {
            Services.Log.Error(e, "Couldn't save the table.");
        }
    }

    public static string ExportLedger(RouletteTable table)
    {
        var path = Path.Combine(Services.PluginInterface.GetPluginConfigDirectory(), $"ledger-{DateTime.Now:yyyy-MM-dd-HHmm}.csv");
        File.WriteAllText(path, table.Ledger.ToCsv());
        return path;
    }
}
