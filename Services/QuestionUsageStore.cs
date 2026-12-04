using System.Text.Json;

namespace MazeMindKids.Services;

/// <summary>
/// Persists the questions already shown to players, by domain and language.
/// This lets the game prefer unseen questions and lets the background worker
/// replenish a domain only when its unused stock becomes low.
/// </summary>
public sealed class QuestionUsageStore
{
    private readonly object _lock = new();
    private readonly string _path;
    private readonly ILogger<QuestionUsageStore> _log;
    private readonly Dictionary<string, HashSet<string>> _used = new(StringComparer.OrdinalIgnoreCase);
    private static readonly JsonSerializerOptions ReadOptions = new() { PropertyNameCaseInsensitive = true };
    private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true };

    public QuestionUsageStore(IWebHostEnvironment env, ILogger<QuestionUsageStore> log)
    {
        _log = log;
        var dataDir = Path.Combine(env.ContentRootPath, "Data");
        Directory.CreateDirectory(dataDir);
        _path = Path.Combine(dataDir, "mission-usage.json");
        try
        {
            if (!File.Exists(_path)) return;
            var loaded = JsonSerializer.Deserialize<Dictionary<string, List<string>>>(File.ReadAllText(_path), ReadOptions);
            if (loaded == null) return;
            foreach (var item in loaded)
                _used[item.Key] = new HashSet<string>(item.Value ?? new List<string>(), StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "Impossible de lire le suivi des questions utilisées; un suivi neuf sera créé.");
        }
    }

    public HashSet<string> GetUsedIds(string domain, string language)
    {
        lock (_lock)
        {
            var key = Key(domain, language);
            return _used.TryGetValue(key, out var ids)
                ? new HashSet<string>(ids, StringComparer.OrdinalIgnoreCase)
                : new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }
    }

    public void MarkUsed(string domain, string language, IEnumerable<string> ids)
    {
        lock (_lock)
        {
            var key = Key(domain, language);
            if (!_used.TryGetValue(key, out var set))
                _used[key] = set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var id in ids.Where(x => !string.IsNullOrWhiteSpace(x))) set.Add(id);
            Persist();
        }
    }

    private static string Key(string domain, string language) => $"{domain}|{language}";

    private void Persist()
    {
        try
        {
            var snapshot = _used.ToDictionary(x => x.Key, x => x.Value.OrderBy(v => v).ToList(), StringComparer.OrdinalIgnoreCase);
            var temp = _path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(snapshot, WriteOptions));
            File.Move(temp, _path, true);
        }
        catch (Exception ex)
        {
            // Le suivi est utile, mais une erreur d'écriture ne doit jamais empêcher une partie.
            _log.LogWarning(ex, "Impossible d'enregistrer le suivi des questions utilisées.");
        }
    }
}
