using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Caching.Memory;
using MazeMindKids.Models;
using MazeMindKids.Repositories;
using MazeMindKids.Services;
using System.Security.Claims;

namespace MazeMindKids.Controllers;

/// <summary>
/// Couche Présentation – Contrôleur principal.
/// Expose les routes HTML (vues Razor) et les endpoints AJAX utilisés par game.js.
/// </summary>
public class HomeController : Controller
{
    private readonly IGameService _game;
    private readonly ILogger<HomeController> _log;
    private readonly IMemoryCache _cache;
    private readonly ISubscriptionService _subs;
    private readonly ParentAccountStore _parents;
    private readonly IQuestionGenerator _questionGenerator;
    private readonly IContentRepository _content;

    // Un seul HttpClient partagé pour toute l'application (bonne pratique .NET)
    private static readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(10) };

    public HomeController(IGameService game, ILogger<HomeController> log, IMemoryCache cache, ISubscriptionService subs, ParentAccountStore parents,
        IQuestionGenerator questionGenerator, IContentRepository content)
    {
        _game = game; _log = log; _cache = cache; _subs = subs; _parents = parents;
        _questionGenerator = questionGenerator; _content = content;
    }

    // ── Vues ───────────────────────────────────────────────────────────────

    /// <summary>Page d'accueil : charge les domaines pour la grille de logos.</summary>
    public IActionResult Index() => View(_game.GetDomains());

    // ── API AJAX ───────────────────────────────────────────────────────────

    /// <summary>Retourne les questions d'onboarding (uniquement si âge >= 10).</summary>
    [HttpGet("/Home/Onboarding")]
    public IActionResult Onboarding(int age, string lang = "fr")
    {
        if (age < 10) return Json(new List<object>());
        var questions = _game.GetOnboardingQuestions(age, lang);
        return Json(questions.Select(q => new
        {
            id      = q.Id,
            text    = lang switch { "en" => q.TextEn, "ar" => q.TextAr, _ => q.TextFr },
            choices = q.Choices.Select(c => new
            {
                id    = c.Id,
                label = lang switch { "en" => c.LabelEn, "ar" => c.LabelAr, _ => c.LabelFr },
                emoji = c.Emoji
            })
        }));
    }

    /// <summary>Démarre une partie, retourne sessionId + première mission + données labyrinthe.</summary>
    [HttpPost("/Home/Start")]
    public async Task<IActionResult> Start([FromBody] StartGameRequest request)
    {
        // Pack scolaire Premium : réservé à l'essai gratuit ou à l'abonnement actif (vérifié côté serveur)
        if (request.SchoolPack && !_subs.GetStatus(PremiumController.DeviceId(HttpContext)).IsActive)
            return StatusCode(402, new { success = false, code = "premium_required", message = "Pack scolaire Premium requis." });

        // L'association familiale est établie côté serveur : les enfants gardent leur pseudo
        // et n'ont ni email ni mot de passe. Le parent doit être connecté sur cet appareil.
        request.ParentId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        request.ParentChildId = request.ParentId == null ? null
            : _parents.FindChild(request.ParentId, request.PlayerName, request.Age)?.Id;

        try
        {
            // Le jeu n'utilise que des exercices IA associés à une classe et à une matière scolaire.
            // Si le stock de cette classe n'est pas encore prêt, aucun contenu générique n'est substitué.
            var selectedDomains = (request.Domains ?? new List<string>())
                .Where(d => !string.IsNullOrWhiteSpace(d))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (selectedDomains.Count == 0)
                throw new ArgumentException("Choisis au moins un domaine pour commencer.");

            var response = _game.StartGame(request);
            var mazeData = _game.GetMazeData(response.SessionId);
            return Json(new { response.Success, response.SessionId, response.Total,
                              response.FirstMission, response.Offer, maze = mazeData });
        }
        catch (ArgumentException ex)
        {
            _log.LogWarning("Validation StartGame : {Msg}", ex.Message);
            return BadRequest(new { success = false, message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            _log.LogWarning(ex, "Démarrage du jeu impossible : aucune question disponible pour ce profil");
            return StatusCode(503, new { success = false, code = "ai_generation_unavailable", message = ex.Message });
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Erreur StartGame");
            return StatusCode(500, new { success = false, message = "Erreur interne." });
        }
    }

    /// <summary>Retourne la mission en cours (sans la bonne réponse !).</summary>
    [HttpGet("/Home/Mission")]
    public IActionResult Mission(string id)
    {
        var m = _game.GetCurrentMission(id);
        return m == null ? NotFound() : Json(m);
    }

    /// <summary>Soumet une réponse et retourne le résultat + mission suivante.</summary>
    [HttpPost("/Home/Answer")]
    public IActionResult Answer(string id, [FromBody] AnswerRequest request)
    {
        try
        {
            var result = _game.Answer(id, request.Answer);
            if (result.Finished) _parents.SaveGame(_game.GetSession(id));
            return Json(result);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { success = false, message = ex.Message });
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Erreur Answer");
            return StatusCode(500, new { success = false, message = "Erreur interne." });
        }
    }

    /// <summary>Valide la fin du parcours uniquement après les missions et l'arrivée à la sortie.</summary>
    [HttpPost("/Home/CompleteMaze")]
    public IActionResult CompleteMaze(string id)
    {
        try
        {
            var result = _game.CompleteMaze(id);
            _parents.SaveGame(_game.GetSession(id));
            return Json(new { success = true, results = result.Results, score = result.Score, maxScore = result.MaxScore });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { success = false, message = ex.Message });
        }
    }

    /// <summary>Retourne l'indice de la mission courante (pénalise les étoiles côté serveur).</summary>
    [HttpGet("/Home/Hint")]
    public IActionResult Hint(string id) =>
        Json(new { hint = _game.GetHint(id) });

    /// <summary>Génère un bon d'achat signé si le seuil d'offre est atteint.</summary>
    [HttpGet("/Home/Voucher")]
    public IActionResult Voucher(string id)
    {
        var v = _game.GenerateVoucher(id);
        return v == null
            ? BadRequest(new { success = false, message = "Seuil non atteint ou session invalide." })
            : Json(new { success = true, voucher = v });
    }

    /// <summary>
    /// Synthèse vocale côté serveur (arabe, français, anglais).
    /// Le navigateur n'a donc besoin d'AUCUNE voix installée : il reçoit un MP3.
    /// Les résultats sont mis en cache pour ne pas rappeler le service à chaque lecture.
    /// </summary>
    [HttpGet("/Home/Tts")]
    public async Task<IActionResult> Tts(string text, string lang = "ar")
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > 200) return BadRequest();
        if (lang is not ("ar" or "fr" or "en")) return BadRequest();

        var key = $"tts|{lang}|{text}";
        if (!_cache.TryGetValue(key, out byte[]? bytes) || bytes is null)
        {
            try
            {
                var url = "https://translate.google.com/translate_tts?ie=UTF-8&client=tw-ob"
                        + $"&tl={lang}&q={Uri.EscapeDataString(text)}";
                using var req = new HttpRequestMessage(HttpMethod.Get, url);
                req.Headers.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120 Safari/537.36");
                req.Headers.Referrer = new Uri("https://translate.google.com/");
                using var res = await _http.SendAsync(req);
                if (!res.IsSuccessStatusCode)
                {
                    _log.LogWarning("TTS : le service a répondu {Code}", (int)res.StatusCode);
                    return StatusCode(502);
                }
                bytes = await res.Content.ReadAsByteArrayAsync();
                _cache.Set(key, bytes, TimeSpan.FromHours(12));
            }
            catch (Exception ex)
            {
                _log.LogWarning(ex, "TTS indisponible (pas d'accès internet ?)");
                return StatusCode(502);
            }
        }
        return File(bytes, "audio/mpeg");
    }

    /// <summary>Données complètes du labyrinthe (murs, missions, chemin).</summary>
    [HttpGet("/Home/Maze")]
    public IActionResult Maze(string id) =>
        Json(_game.GetMazeData(id));
}
