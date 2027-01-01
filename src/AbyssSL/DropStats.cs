using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace AbyssSL;

internal sealed class GainEvent
{
    public int ContentType;
    public long ContentId;
    public int Rarity;
    public int Amount;
    public bool IsRare;
}

internal sealed class DropStatsData
{
    public int Battles { get; set; }
    public int TargetBattles { get; set; }
    public int NoTargetBattles { get; set; }
    public int ResetBattles { get; set; }
    public int GainEvents { get; set; }
    public Dictionary<string, DropItemStat> Items { get; set; } = new();
}

internal sealed class DropItemStat
{
    public int ContentType { get; set; }
    public long ContentId { get; set; }
    public int? Rarity { get; set; }
    public int Events { get; set; }
    public long AmountTotal { get; set; }
    public bool Target { get; set; }
    public string LastSeen { get; set; } = "";
}

internal enum DropStatsKind
{
    New,
    Old,
}

internal static class DropStatsTracker
{
    private static readonly object StatsLock = new();
    private static Dictionary<long, int> _itemRarities = new();
    private static readonly Dictionary<string, List<GainEvent>> Buffers = new()
    {
        ["list"] = new List<GainEvent>(),
        ["tr4"] = new List<GainEvent>(),
        ["tr6"] = new List<GainEvent>(),
    };
    private static DropStatsData _statsNew = new();
    private static DropStatsData _statsOld = new();
    private static DropStatsKind _activeKind = DropStatsKind.New;
    private static string _pathNew;
    private static string _pathOld;
    private static string _resetNew;
    private static string _resetOld;
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    internal static DropStatsData Stats
    {
        get { lock (StatsLock) return ActiveStats(); }
    }

    internal static void Initialize(string dir)
    {
        _pathNew = Path.Combine(dir, "drop_stats_new.json");
        _pathOld = Path.Combine(dir, "drop_stats_old.json");
        _resetNew = Path.Combine(dir, "drop_stats_new_reset.txt");
        _resetOld = Path.Combine(dir, "drop_stats_old_reset.txt");

        // 旧的 drop_stats.json 是混合数据，不能按新老可靠拆分；只归档保留，不伪装成其中一边。
        string legacy = Path.Combine(dir, "drop_stats.json");
        string legacyArchive = Path.Combine(dir, "drop_stats_legacy.json");
        try
        {
            if (File.Exists(legacy) && !File.Exists(legacyArchive))
                File.Copy(legacy, legacyArchive, false);
        }
        catch (Exception e) { Plugin.Logger.LogWarning("drop_stats legacy archive: " + e.Message); }

        _statsNew = LoadStats(_pathNew);
        _statsOld = LoadStats(_pathOld);
        Plugin.Logger.LogInfo($"DROP_STATS loaded new_battles={_statsNew.Battles} new_items={_statsNew.Items.Count} old_battles={_statsOld.Battles} old_items={_statsOld.Items.Count} legacy={File.Exists(legacy)} path_new={_pathNew} path_old={_pathOld}");
        ProcessResetRequest();
    }

    private static DropStatsData LoadStats(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                var loaded = JsonSerializer.Deserialize<DropStatsData>(File.ReadAllText(path), JsonOptions);
                if (loaded != null)
                {
                    loaded.Items ??= new Dictionary<string, DropItemStat>();
                    return loaded;
                }
            }
        }
        catch (Exception e) { Plugin.Logger.LogWarning("drop_stats load: " + e.Message); }
        return new DropStatsData();
    }

    private static DropStatsData ActiveStats()
    {
        return _activeKind == DropStatsKind.New ? _statsNew : _statsOld;
    }

    internal static void SetActiveAbyss(Project.Master.NetherType type)
    {
        lock (StatsLock)
        {
            if (type == Project.Master.NetherType.Nether2) _activeKind = DropStatsKind.New;
            else if (type == Project.Master.NetherType.Nether1) _activeKind = DropStatsKind.Old;
        }
    }

    internal static void ResetBattle()
    {
        lock (StatsLock)
        {
            foreach (var list in Buffers.Values) list.Clear();
        }
    }

    internal static void SetItemRarities(Dictionary<long, int> itemRarities)
    {
        lock (StatsLock)
        {
            _itemRarities = itemRarities ?? new Dictionary<long, int>();
            bool changedNew = ApplyRarities(_statsNew);
            bool changedOld = ApplyRarities(_statsOld);
            if (changedNew) Save(_statsNew, _pathNew);
            if (changedOld) Save(_statsOld, _pathOld);
        }
    }

    private static bool ApplyRarities(DropStatsData stats)
    {
        bool changed = false;
        if (stats == null) return false;
        foreach (var item in stats.Items.Values)
        {
            int? rarity = null;
            if (item.ContentId > 0 && _itemRarities.TryGetValue(item.ContentId, out var masterRarity))
                rarity = masterRarity;
            if (item.Rarity != rarity)
            {
                item.Rarity = rarity;
                changed = true;
            }
        }
        return changed;
    }

    internal static void ProcessResetRequest()
    {
        try
        {
            lock (StatsLock)
            {
                if (!string.IsNullOrEmpty(_resetNew) && File.Exists(_resetNew))
                {
                    _statsNew = new DropStatsData();
                    foreach (var list in Buffers.Values) list.Clear();
                    Save(_statsNew, _pathNew);
                    try { File.Delete(_resetNew); } catch { }
                    Plugin.WriteLog("DROP_STATS_RESET kind=new");
                }
                if (!string.IsNullOrEmpty(_resetOld) && File.Exists(_resetOld))
                {
                    _statsOld = new DropStatsData();
                    foreach (var list in Buffers.Values) list.Clear();
                    Save(_statsOld, _pathOld);
                    try { File.Delete(_resetOld); } catch { }
                    Plugin.WriteLog("DROP_STATS_RESET kind=old");
                }
            }
        }
        catch (Exception e)
        {
            Plugin.Logger.LogWarning("drop_stats reset: " + e.Message);
        }
    }

    internal static void RecordGain(string source, int contentType, long contentId, int rarity, int amount, bool isRare)
    {
        try
        {
            lock (StatsLock)
            {
                if (!Buffers.TryGetValue(source, out var list))
                {
                    list = new List<GainEvent>();
                    Buffers[source] = list;
                }
                list.Add(new GainEvent
                {
                    ContentType = contentType,
                    ContentId = contentId,
                    Rarity = rarity,
                    Amount = amount,
                    IsRare = isRare,
                });
            }
        }
        catch (Exception e) { Plugin.Logger.LogWarning("drop_stats gain: " + e.Message); }
    }

    internal static void RecordBattleResult(bool hasTarget, bool willKill)
    {
        try
        {
            lock (StatsLock)
            {
                string source = null;
                List<GainEvent> events = null;
                foreach (var candidate in new[] { "list", "tr4", "tr6" })
                {
                    if (Buffers.TryGetValue(candidate, out var l) && l.Count > 0)
                    {
                        source = candidate;
                        events = l;
                        break;
                    }
                }

                var stats = ActiveStats();
                DropStatsKind kind = _activeKind;
                if (events != null)
                {
                    string now = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                    foreach (var e in events)
                    {
                        stats.GainEvents++;
                        string key = $"{e.ContentType}:{e.ContentId}";
                        if (!stats.Items.TryGetValue(key, out var item))
                        {
                            item = new DropItemStat { ContentType = e.ContentType, ContentId = e.ContentId };
                            stats.Items[key] = item;
                        }
                        item.Events++;
                        item.AmountTotal += e.Amount;
                        if (e.ContentId > 0 && _itemRarities.TryGetValue(e.ContentId, out var masterRarity))
                            item.Rarity = masterRarity;
                        item.Target = item.Target || Plugin.IsTargetContent(e.ContentId);
                        item.LastSeen = now;
                    }
                }

                stats.Battles++;
                if (hasTarget) stats.TargetBattles++;
                else stats.NoTargetBattles++;
                if (willKill) stats.ResetBattles++;

                string drops = events == null
                    ? ""
                    : string.Join(",", events.Take(40).Select(e => $"{e.ContentType}:{e.ContentId}x{e.Amount}"));
                int eventCount = events?.Count ?? 0;
                foreach (var list in Buffers.Values) list.Clear();

                Save(stats, kind == DropStatsKind.New ? _pathNew : _pathOld);
                Plugin.WriteLog($"DROP_RESULT kind={kind.ToString().ToLowerInvariant()} source={source ?? "none"} events={eventCount} battles={stats.Battles} targetBattles={stats.TargetBattles} resetBattles={stats.ResetBattles} noTargetBattles={stats.NoTargetBattles} target={hasTarget} drops=[{drops}]");
            }
        }
        catch (Exception e) { Plugin.Logger.LogWarning("drop_stats result: " + e.Message); }
        finally
        {
            Plugin.EventSpecialBattleActive = false;
            Plugin.EventDamageTestActive = false;
        }
    }

    private static void Save(DropStatsData stats, string path)
    {
        if (stats == null || string.IsNullOrEmpty(path)) return;
        File.WriteAllText(path, JsonSerializer.Serialize(stats, JsonOptions));
    }
}
