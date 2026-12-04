using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using MazeMindKids.Models;
namespace MazeMindKids.Repositories;

/// <summary>
/// Couche Données (Tier 1 côté serveur) : lit les fichiers JSON depuis Data/
/// et met les résultats en cache pour éviter les lectures disque répétées.
/// </summary>
public class JsonContentRepository : IContentRepository
{
    private readonly IWebHostEnvironment _env;
    private readonly ILogger<JsonContentRepository> _log;
    private readonly IConfiguration _config;
    private readonly object _lock = new();
    private readonly JsonSerializerOptions _opts = new() { PropertyNameCaseInsensitive = true };
    private readonly JsonSerializerOptions _writeOpts = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping   // garde l'arabe lisible dans le fichier
    };

    // Cache en mémoire (singleton)
    private List<Domain>? _domains;
    private List<Mission>? _missions;
    private List<Mission>? _allMissions;
    private List<OnboardingQuestion>? _onboarding;
    private List<Offer>? _offers;

    public JsonContentRepository(IWebHostEnvironment env, ILogger<JsonContentRepository> log, IConfiguration config)
    {
        _env = env;
        _log = log;
        _config = config;
    }

    public List<Domain> GetDomains() =>
        _domains ??= Load<List<Domain>>("domains.json");

    public List<Mission> GetAllMissions()
    {
        lock (_lock) { return _allMissions ??= Load<List<Mission>>("missions.json"); }
    }

    /// <summary>
    /// Missions servies aux enfants : approuvées, jamais rejetées par un enseignant,
    /// et — si Content:RequireTeacherValidation = true — uniquement celles validées par un enseignant.
    /// </summary>
    public List<Mission> GetMissions()
    {
        lock (_lock)
        {
            if (_missions != null) return _missions;
            bool strict = _config.GetValue<bool>("Content:RequireTeacherValidation");
            _missions = GetAllMissions()
                .Where(m => m.Status == "approved"
                         && m.TeacherStatus != "rejected"
                         && (!strict || m.TeacherStatus == "validated" || (m.Source == "ai" && m.TeacherStatus == "pending")))
                .ToList();
            return _missions;
        }
    }

    /// <summary>Enregistre la décision d'un enseignant sur une mission (écriture atomique + sauvegarde .bak).</summary>
    public Mission? UpdateReview(string id, string status, int gradeMin, int gradeMax,
                                 string? topic, string? note, string reviewer)
    {
        lock (_lock)
        {
            var all = GetAllMissions();
            var m = all.FirstOrDefault(x => x.Id == id);
            if (m == null) return null;

            m.TeacherStatus = status;
            m.GradeMin = Math.Clamp(gradeMin, 1, 9);
            m.GradeMax = Math.Clamp(gradeMax, m.GradeMin, 9);
            m.Topic = string.IsNullOrWhiteSpace(topic) ? null : topic;
            m.ReviewNote = string.IsNullOrWhiteSpace(note) ? null : note;
            m.ReviewedBy = reviewer;
            m.ReviewedAt = DateTime.UtcNow;

            var path = Path.Combine(_env.ContentRootPath, "Data", "missions.json");
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(all, _writeOpts), new UTF8Encoding(false));
            if (File.Exists(path)) File.Copy(path, path + ".bak", true);
            File.Move(tmp, path, true);

            _missions = null;   // le cache jouable sera recalculé
            return m;
        }
    }

    /// <summary>Ajoute des missions au fichier missions.json (écriture atomique + sauvegarde .bak).</summary>
    public int AddMissions(IEnumerable<Mission> items)
    {
        lock (_lock)
        {
            var all = GetAllMissions();
            var ids = new HashSet<string>(all.Select(x => x.Id));
            var toAdd = items.Where(x => ids.Add(x.Id)).ToList();
            if (toAdd.Count == 0) return 0;
            all.AddRange(toAdd);

            var path = Path.Combine(_env.ContentRootPath, "Data", "missions.json");
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(all, _writeOpts), new UTF8Encoding(false));
            if (File.Exists(path)) File.Copy(path, path + ".bak", true);
            File.Move(tmp, path, true);

            _missions = null;   // le cache jouable sera recalculé
            return toAdd.Count;
        }
    }

    public List<OnboardingQuestion> GetOnboardingQuestions() =>
        _onboarding ??= Load<List<OnboardingQuestion>>("onboarding.json");

    public List<Offer> GetOffers() =>
        _offers ??= Load<List<Offer>>("offers.json");

    // ── helpers ────────────────────────────────────────────────────────────

    private T Load<T>(string file) where T : new()
    {
        var path = Path.Combine(_env.ContentRootPath, "Data", file);
        if (!File.Exists(path))
        {
            _log.LogWarning("Fichier de contenu introuvable : {Path}", path);
            return new T();
        }
        try
        {
            var json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<T>(json, _opts) ?? new T();
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Erreur lecture {File}", file);
            return new T();
        }
    }
}
