using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace MazeMindKids.Services;

/// <summary>État d'abonnement d'un appareil : none | trial | active | expired.</summary>
public record PremiumStatus(string Status, int DaysLeft, DateTime? EndsAt)
{
    public bool IsActive => Status is "trial" or "active";
}

public interface ISubscriptionService
{
    PremiumStatus GetStatus(string deviceId);
    PremiumStatus StartTrial(string deviceId);                 // 1 seul essai par appareil
    (bool Ok, string Message, PremiumStatus Status) Redeem(string deviceId, string code);
    string GenerateCode(int days);                              // renvoie le code en clair (une seule fois)
}

/// <summary>
/// Abonnement Pack scolaire Premium, vérifié CÔTÉ SERVEUR (impossible à contourner via localStorage).
/// Stockage : Data/subscriptions.json (appareils) et Data/premium-codes.json (codes, stockés hachés).
/// </summary>
public class SubscriptionService : ISubscriptionService
{
    private class Sub { public DateTime? TrialStart { get; set; } public DateTime? PaidUntil { get; set; } }
    private class CodeEntry { public string Hash { get; set; } = ""; public int Days { get; set; } = 30; public DateTime? UsedAt { get; set; } public string? UsedBy { get; set; } }

    private readonly object _lock = new();
    private readonly string _subsPath, _codesPath;
    private readonly int _trialDays;
    private readonly JsonSerializerOptions _json = new() { WriteIndented = true };
    private Dictionary<string, Sub> _subs;
    private List<CodeEntry> _codes;

    public SubscriptionService(IWebHostEnvironment env, IConfiguration cfg)
    {
        var dir = Path.Combine(env.ContentRootPath, "Data");
        _subsPath = Path.Combine(dir, "subscriptions.json");
        _codesPath = Path.Combine(dir, "premium-codes.json");
        _trialDays = Math.Clamp(cfg.GetValue<int?>("Premium:TrialDays") ?? 7, 1, 60);
        _subs = Read<Dictionary<string, Sub>>(_subsPath) ?? new();
        _codes = Read<List<CodeEntry>>(_codesPath) ?? new();
    }

    public PremiumStatus GetStatus(string id) { lock (_lock) return Compute(Get(id)); }

    public PremiumStatus StartTrial(string id)
    {
        lock (_lock)
        {
            var s = Get(id);
            if (s.TrialStart == null && s.PaidUntil == null) { s.TrialStart = DateTime.UtcNow; _subs[id] = s; Save(_subsPath, _subs); }
            return Compute(s);
        }
    }

    public (bool, string, PremiumStatus) Redeem(string id, string code)
    {
        lock (_lock)
        {
            var h = Hash(Normalize(code));
            var entry = _codes.FirstOrDefault(c => c.Hash == h);
            var s = Get(id);
            if (entry == null) return (false, "invalid", Compute(s));
            if (entry.UsedAt != null) return (false, "used", Compute(s));
            var start = s.PaidUntil > DateTime.UtcNow ? s.PaidUntil.Value : DateTime.UtcNow;   // les jours s'additionnent
            s.PaidUntil = start.AddDays(entry.Days);
            entry.UsedAt = DateTime.UtcNow; entry.UsedBy = id;
            _subs[id] = s; Save(_subsPath, _subs); Save(_codesPath, _codes);
            return (true, "ok", Compute(s));
        }
    }

    public string GenerateCode(int days)
    {
        lock (_lock)
        {
            var raw = Convert.ToHexString(RandomNumberGenerator.GetBytes(5));          // 10 caractères hex
            var code = $"ABQ-{raw[..5]}-{raw[5..]}";
            _codes.Add(new CodeEntry { Hash = Hash(Normalize(code)), Days = Math.Clamp(days, 1, 366) });
            Save(_codesPath, _codes);
            return code;
        }
    }

    // ── helpers ────────────────────────────────────────────────────────────
    private Sub Get(string id) => _subs.TryGetValue(id, out var s) ? s : new Sub();

    private PremiumStatus Compute(Sub s)
    {
        var now = DateTime.UtcNow;
        if (s.PaidUntil > now) return new PremiumStatus("active", (int)Math.Ceiling((s.PaidUntil.Value - now).TotalDays), s.PaidUntil);
        if (s.TrialStart is DateTime t)
        {
            var end = t.AddDays(_trialDays);
            if (end > now) return new PremiumStatus("trial", (int)Math.Ceiling((end - now).TotalDays), end);
            return new PremiumStatus("expired", 0, s.PaidUntil ?? end);
        }
        return s.PaidUntil != null ? new PremiumStatus("expired", 0, s.PaidUntil) : new PremiumStatus("none", 0, null);
    }

    private static string Normalize(string c) => new string((c ?? "").Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
    private static string Hash(string c) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(c)));

    private T? Read<T>(string path) { try { return File.Exists(path) ? JsonSerializer.Deserialize<T>(File.ReadAllText(path)) : default; } catch { return default; } }
    private void Save<T>(string path, T data)
    {
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(data, _json), new UTF8Encoding(false));
        File.Move(tmp, path, true);
    }
}
