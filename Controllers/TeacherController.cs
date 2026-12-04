using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using MazeMindKids.Models;
using MazeMindKids.Repositories;
using MazeMindKids.Services;

namespace MazeMindKids.Controllers;

/// <summary>
/// Espace enseignant : l'enseignant se connecte avec un code d'accès (appsettings : Teacher:AccessCode),
/// relit chaque question, règle son niveau (classe 1 à 9) et sa compétence du programme,
/// puis la VALIDE ou la REJETTE. Chaque décision est enregistrée avec le nom et la date.
/// </summary>
public class TeacherController : Controller
{
    private const string CookieName = "mmk_teacher";
    private static readonly ConcurrentDictionary<string, (int Count, DateTime Since)> Attempts = new();

    private readonly IContentRepository _repo;
    private readonly IConfiguration _cfg;
    private readonly ILogger<TeacherController> _log;
    private readonly IDataProtector _protector;
    private readonly IQuestionGenerator _gen;

    public TeacherController(IContentRepository repo, IConfiguration cfg,
                             IDataProtectionProvider dp, ILogger<TeacherController> log, IQuestionGenerator gen)
    {
        _repo = repo; _cfg = cfg; _log = log; _gen = gen;
        _protector = dp.CreateProtector("MazeMindKids.Teacher.v1");
    }

    private string AccessCode => _cfg["Teacher:AccessCode"] ?? "";

    /// <summary>Nom de l'enseignant connecté (cookie chiffré et signé), sinon null.</summary>
    private string? CurrentTeacher()
    {
        if (!Request.Cookies.TryGetValue(CookieName, out var raw) || string.IsNullOrEmpty(raw)) return null;
        try
        {
            var parts = _protector.Unprotect(raw).Split('|', 2);
            if (parts.Length != 2 || !long.TryParse(parts[0], out var expiry)) return null;
            return DateTime.UtcNow.Ticks > expiry ? null : parts[1];
        }
        catch { return null; }
    }

    // ── Pages ──────────────────────────────────────────────────────────────

    [HttpGet("/Teacher")]
    public IActionResult Index(string? e)
    {
        ViewBag.Configured = AccessCode.Length >= 6;
        ViewBag.Name = CurrentTeacher();
        ViewBag.Error = e == "1" ? 1 : e == "2" ? 2 : 0;
        return View();
    }

    [HttpPost("/Teacher/Login")]
    public IActionResult Login([FromForm] string? code, [FromForm] string? name)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "?";
        var attempt = Attempts.GetOrAdd(ip, _ => (0, DateTime.UtcNow));
        if (DateTime.UtcNow - attempt.Since > TimeSpan.FromMinutes(15)) attempt = (0, DateTime.UtcNow);
        if (attempt.Count >= 5) return Redirect("/Teacher?e=2");   // trop d'essais

        var configured = AccessCode;
        var ok = configured.Length >= 6
                 && !string.IsNullOrWhiteSpace(name)
                 && CryptographicOperations.FixedTimeEquals(
                        Encoding.UTF8.GetBytes(code ?? ""), Encoding.UTF8.GetBytes(configured));
        if (!ok)
        {
            Attempts[ip] = (attempt.Count + 1, attempt.Since);
            _log.LogWarning("Connexion enseignant refusée depuis {Ip}", ip);
            return Redirect("/Teacher?e=1");
        }

        Attempts.TryRemove(ip, out _);
        var cleanName = name!.Trim();
        if (cleanName.Length > 60) cleanName = cleanName[..60];
        var expires = DateTime.UtcNow.AddHours(8);
        Response.Cookies.Append(CookieName, _protector.Protect($"{expires.Ticks}|{cleanName}"), new CookieOptions
        {
            HttpOnly = true,
            SameSite = SameSiteMode.Strict,
            Secure = Request.IsHttps,
            Expires = expires
        });
        _log.LogInformation("Enseignant connecté : {Name}", cleanName);
        return Redirect("/Teacher");
    }

    [HttpPost("/Teacher/Logout")]
    public IActionResult Logout()
    {
        Response.Cookies.Delete(CookieName);
        return Redirect("/Teacher");
    }

    // ── API (réservée aux enseignants connectés) ───────────────────────────

    [HttpGet("/Teacher/Api/Stats")]
    public IActionResult Stats()
    {
        if (CurrentTeacher() == null) return Unauthorized();
        var all = _repo.GetAllMissions();
        return Json(new
        {
            total = all.Count,
            validated = all.Count(m => m.TeacherStatus == "validated"),
            rejected = all.Count(m => m.TeacherStatus == "rejected"),
            pending = all.Count(m => m.TeacherStatus != "validated" && m.TeacherStatus != "rejected"),
            domains = all.Select(m => m.Domain).Distinct().OrderBy(x => x).ToList(),
            coverage = Enumerable.Range(1, 9).Select(g => new
            {
                grade = g,
                total = all.Count(m => m.GradeMin <= g && g <= m.GradeMax),
                validated = all.Count(m => m.TeacherStatus == "validated" && m.GradeMin <= g && g <= m.GradeMax)
            })
        });
    }

    [HttpGet("/Teacher/Api/Missions")]
    public IActionResult Missions(string? lang, string? domain, string? status, int? grade, string? q, int page = 1)
    {
        if (CurrentTeacher() == null) return Unauthorized();

        var query = _repo.GetAllMissions().AsEnumerable();
        if (!string.IsNullOrEmpty(lang)) query = query.Where(m => m.Language == lang);
        if (!string.IsNullOrEmpty(domain)) query = query.Where(m => m.Domain == domain);
        if (!string.IsNullOrEmpty(status)) query = query.Where(m => m.TeacherStatus == status);
        if (grade is int g) query = query.Where(m => m.GradeMin <= g && g <= m.GradeMax);
        if (!string.IsNullOrWhiteSpace(q))
            query = query.Where(m => m.Prompt.Contains(q, StringComparison.OrdinalIgnoreCase)
                                  || m.Id.Contains(q, StringComparison.OrdinalIgnoreCase));

        var list = query.OrderBy(m => m.Domain).ThenBy(m => m.Id).ToList();
        const int size = 15;
        page = Math.Max(1, page);

        var items = list.Skip((page - 1) * size).Take(size).Select(m => new
        {
            id = m.Id,
            language = m.Language,
            domain = m.Domain,
            difficulty = m.Difficulty,
            gradeMin = m.GradeMin,
            gradeMax = m.GradeMax,
            prompt = m.Prompt,
            media = m.Media,
            choices = m.Choices.Select(c => new { id = c.Id, label = c.Label, emoji = c.Emoji }).ToList(),
            correct = m.Correct,
            hint = m.Hint,
            explanation = m.Explanation,
            topic = m.Topic,
            source = m.Source,
            teacherStatus = m.TeacherStatus,
            reviewedBy = m.ReviewedBy,
            reviewedAt = m.ReviewedAt,
            reviewNote = m.ReviewNote
        }).ToList();

        return Json(new { total = list.Count, page, pages = (int)Math.Ceiling(list.Count / (double)size), items });
    }

    [HttpPost("/Teacher/Api/Review/{id}")]
    public IActionResult Review(string id, [FromBody] MissionReviewRequest req)
    {
        var teacher = CurrentTeacher();
        if (teacher == null) return Unauthorized();
        // En-tête personnalisé : un autre site ne peut pas l'ajouter (protection CSRF)
        if (Request.Headers["X-Requested-With"] != "fetch") return BadRequest(new { message = "Requête refusée." });

        if (req.Status is not ("validated" or "rejected" or "pending"))
            return BadRequest(new { message = "Statut invalide." });

        var topic = req.Topic?.Trim();
        if (topic is { Length: > 120 }) topic = topic[..120];
        var note = req.Note?.Trim();
        if (note is { Length: > 300 }) note = note[..300];
        if (req.Status == "rejected" && string.IsNullOrWhiteSpace(note))
            return BadRequest(new { message = "Indique le motif du rejet." });

        var m = _repo.UpdateReview(id, req.Status, req.GradeMin, req.GradeMax, topic, note, teacher);
        if (m == null) return NotFound();

        _log.LogInformation("Mission {Id} → {Status} par {Teacher}", m.Id, m.TeacherStatus, teacher);
        return Json(new
        {
            success = true,
            teacherStatus = m.TeacherStatus,
            reviewedBy = m.ReviewedBy,
            reviewedAt = m.ReviewedAt,
            gradeMin = m.GradeMin,
            gradeMax = m.GradeMax,
            topic = m.Topic,
            reviewNote = m.ReviewNote
        });
    }

    /// <summary>
    /// Génère des questions avec l'IA. Elles entrent dans le jeu immédiatement, marquées « à valider » :
    /// l'enseignant les vérifie ensuite (valider ou rejeter).
    /// </summary>
    [HttpPost("/Teacher/Api/Generate")]
    public async Task<IActionResult> Generate([FromBody] GenerateRequest req)
    {
        var teacher = CurrentTeacher();
        if (teacher == null) return Unauthorized();
        if (Request.Headers["X-Requested-With"] != "fetch") return BadRequest(new { message = "Requête refusée." });
        try
        {
            var made = await _gen.GenerateAsync(req, teacher, HttpContext.RequestAborted);
            var added = _repo.AddMissions(made);
            _log.LogInformation("{Teacher} a généré {N} questions IA ({Domain}/{Lang})", teacher, added, req.Domain, req.Language);
            return Json(new { success = true, added });
        }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
        catch (Exception ex)
        {
            _log.LogError(ex, "Erreur génération IA");
            return StatusCode(502, new { message = "Génération impossible pour le moment. Vérifie la clé API et la connexion." });
        }
    }

    /// <summary>Export CSV (Excel) pour relire les questions hors ligne.</summary>
    [HttpGet("/Teacher/Export")]
    public IActionResult Export(string? lang)
    {
        if (CurrentTeacher() == null) return Unauthorized();

        var sb = new StringBuilder();
        sb.AppendLine("Id;Langue;Domaine;ClasseMin;ClasseMax;Question;Reponse1;Reponse2;Reponse3;Reponse4;BonneReponse;Indice;Explication;Statut");
        foreach (var m in _repo.GetAllMissions()
                     .Where(x => string.IsNullOrEmpty(lang) || x.Language == lang)
                     .OrderBy(x => x.Language).ThenBy(x => x.Domain).ThenBy(x => x.Id))
        {
            var labels = Enumerable.Range(0, 4).Select(i => i < m.Choices.Count ? m.Choices[i].Label : "");
            var correct = m.Choices.FirstOrDefault(c => c.Id == m.Correct)?.Label ?? m.Correct;
            var cells = new List<string>
            {
                m.Id, m.Language, m.Domain, m.GradeMin.ToString(), m.GradeMax.ToString(), m.Prompt
            };
            cells.AddRange(labels);
            cells.AddRange(new[] { correct, m.Hint, m.Explanation, m.TeacherStatus });
            sb.AppendLine(string.Join(";", cells.Select(Csv)));
        }

        var bytes = new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
        return File(bytes, "text/csv; charset=utf-8", "questions-a-valider.csv");
    }

    private static string Csv(string? v)
    {
        v ??= "";
        if (v.Length > 0 && "=+-@".IndexOf(v[0]) >= 0) v = "'" + v;   // évite l'injection de formules Excel
        return "\"" + v.Replace("\"", "\"\"") + "\"";
    }

    // ── Public : sert au badge de confiance sur la page d'accueil ──────────

    /// <summary>Nombre de questions validées par des enseignants, par langue (aucune donnée personnelle).</summary>
    [HttpGet("/Content/Stats")]
    public IActionResult PublicStats()
    {
        var result = _repo.GetAllMissions()
            .Where(m => m.TeacherStatus != "rejected")
            .GroupBy(m => m.Language)
            .ToDictionary(g => g.Key, g => new
            {
                total = g.Count(),
                validated = g.Count(m => m.TeacherStatus == "validated")
            });
        return Json(result);
    }
}
