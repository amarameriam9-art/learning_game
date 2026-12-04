using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using MazeMindKids.Models;
using MazeMindKids.Repositories;
using QRCoder;

namespace MazeMindKids.Services;

/// <summary>
/// Couche Logique Métier – Service de jeu principal.
/// Orchestre la sélection des missions (règles if/else + fallback),
/// la gestion des cœurs, le calcul des étoiles, les offres et les bons.
/// </summary>
public class GameService : IGameService
{
    private readonly IContentRepository _repo;
    private readonly ILogger<GameService> _log;
    private readonly IConfiguration _config;
    private readonly QuestionUsageStore _usage;

    // Sessions en mémoire (ConcurrentDictionary = thread-safe)
    private static readonly ConcurrentDictionary<string, GameSession> Sessions = new();
    private static readonly ConcurrentDictionary<string, MazeInfo> Mazes = new();

    private static readonly string EphemeralHmacKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
    private string HmacKey => _config["Security:HmacKey"] ?? EphemeralHmacKey;

    public GameService(IContentRepository repo, QuestionUsageStore usage, ILogger<GameService> log, IConfiguration config)
    {
        _repo = repo; _usage = usage; _log = log; _config = config;
    }

    // ── Données de référence ───────────────────────────────────────────────

    public List<Domain> GetDomains() => _repo.GetDomains()
        .Where(d => new[] { "math", "science", "language", "reading", "geo", "history", "eco" }
            .Contains(d.Id, StringComparer.OrdinalIgnoreCase)).ToList();

    public List<OnboardingQuestion> GetOnboardingQuestions(int age, string language)
        => _repo.GetOnboardingQuestions()
                .Where(q => age >= q.AgeMin)
                .Take(4)
                .ToList();

    public List<Offer> GetActiveOffers()
        => _repo.GetOffers()
                .Where(o => o.ExpiresAt == null || o.ExpiresAt > DateTime.UtcNow)
                .ToList();

    // ── Démarrage de la partie ─────────────────────────────────────────────

    public StartGameResponse StartGame(StartGameRequest request)
    {
        ValidateRequest(request);

        var (minD, maxD) = MazeEngine.GetDomainLimits(request.Age);
        var domains = request.Domains.Distinct().Take(maxD).ToList();

        int perDomain = MazeEngine.GetMissionsPerDomain(request.Age);

        // Poids des domaines issus du dialogue (onboarding >= 10 ans)
        var domainWeights = ComputeDomainWeights(request.OnboardingAnswers);
        int difficultyDelta = ComputeDifficultyDelta(request.OnboardingAnswers);

        // Sélection des missions (règles if/else + RAG simplifié)
        var inLanguage = _repo.GetMissions().Where(m => m.Language == request.Language).ToList();

        // La classe est obligatoire : aucune sélection par âge seule et aucun repli vers
        // une banque générique ne sont autorisés.
        var ageMissions = inLanguage
            .Where(m => m.AgeMin <= request.Age && m.AgeMax >= request.Age)
            .ToList();

        var allMissions = ageMissions;
        if (request.Grade is int grade)
        {
            // Toujours respecter simultanément l'âge ET la classe, en mode normal
            // comme dans le pack scolaire. Une question d'une autre tranche d'âge
            // ne doit jamais être proposée simplement parce que sa classe correspond.
            allMissions = ageMissions
                .Where(m => m.GradeMin <= grade && m.GradeMax >= grade)
                .ToList();

            // Aucun retour vers une banque par âge : une classe sélectionnée doit
            // recevoir exclusivement des exercices de cette classe.
        }

        var selected = SelectMissions(allMissions,
                                      new List<Mission>(),
                                      domains, perDomain,
                                      domainWeights, difficultyDelta, request.Language, request.Age);

        if (selected.Count == 0)
            throw new InvalidOperationException("Aucune mission disponible pour ce profil.");

        // Génération du labyrinthe (DFS)
        int size = MazeEngine.GetSize(request.Age);
        int seed = Random.Shared.Next(100000, 999999);
        var maze = MazeEngine.Generate(size, selected.Count, seed);

        // Session
        var session = new GameSession
        {
            PlayerName = string.IsNullOrWhiteSpace(request.PlayerName) ? "Explorateur" : request.PlayerName.Trim()[..Math.Min(request.PlayerName.Trim().Length, 20)],
            Age = request.Age,
            ParentId = request.ParentId,
            ParentChildId = request.ParentChildId,
            Language = request.Language,
            Domains = domains,
            Results = selected.Select(m => new MissionResult { Mission = m }).ToList(),
            CurrentDifficulty = 1 + difficultyDelta
        };

        // Première offre active
        var offer = GetActiveOffers().FirstOrDefault();
        session.ActiveOfferId = offer?.Id;

        Sessions[session.Id] = session;
        Mazes[session.Id] = maze;

        _log.LogInformation("Session {Id} démarrée : âge={Age} lang={Lang} missions={Count}",
            session.Id, request.Age, request.Language, selected.Count);

        return new StartGameResponse
        {
            Success = true,
            SessionId = session.Id,
            Total = session.Results.Count,
            FirstMission = ToDto(session, 0),
            Offer = offer == null ? null : new OfferDto
            {
                Id = offer.Id,
                Title = GetLocalized(offer.TitleFr, offer.TitleEn, offer.TitleAr, request.Language),
                ThresholdPercent = offer.ThresholdPercent,
                Value = offer.Value
            }
        };
    }

    // ── Mission courante ───────────────────────────────────────────────────

    public MissionDto? GetCurrentMission(string sessionId)
    {
        var s = GetSession(sessionId);
        if (s == null || s.Finished || s.CurrentIndex >= s.Results.Count) return null;
        return ToDto(s, s.CurrentIndex);
    }

    // ── Réponse ────────────────────────────────────────────────────────────

    public AnswerResponse Answer(string sessionId, string answer)
    {
        var s = GetSession(sessionId)
            ?? throw new ArgumentException("Partie introuvable.");

        if (s.Finished || s.CurrentIndex >= s.Results.Count)
            return BuildAnswerResponse(s, false, 0, true, "Partie déjà terminée.");

        var r = s.Results[s.CurrentIndex];

        // ── Passer ──────────────────────────────────────────────────────
        if (answer == "__pass__")
        {
            r.Completed = true; r.Stars = 0;
            s.ConsecutiveFails++;
            s.ConsecutiveWins = 0;
            MoveNext(s);
            return BuildAnswerResponse(s, false, 0, s.Finished,
                Msg(s.Language, "Mission passée. Continue ton aventure !",
                    "Mission skipped. Keep going!", "لقد تخطيت المهمة. استمر!"));
        }

        // ── Réponse réelle ──────────────────────────────────────────────
        r.Attempts++;
        bool correct = string.Equals(answer, r.Mission.Correct, StringComparison.OrdinalIgnoreCase);

        if (correct)
        {
            // Calcul des étoiles (3 = premier coup sans indice)
            r.Stars = r.Attempts == 1 && !r.HintUsed ? 3
                    : r.Attempts <= 2 ? 2
                                                    : 1;
            r.Completed = true;
            s.ConsecutiveFails = 0;
            s.ConsecutiveWins++;

            // Adaptation de la difficulté
            if (s.ConsecutiveWins >= 3 && s.CurrentDifficulty < 3)
            { s.CurrentDifficulty++; s.ConsecutiveWins = 0; }

            MoveNext(s);
            return BuildAnswerResponse(s, true, r.Stars, s.Finished,
                StarMessage(r.Stars, s.Language));
        }
        else
        {
            s.Hearts--;
            s.ConsecutiveFails++;
            s.ConsecutiveWins = 0;

            // Adaptation à la baisse si 2 échecs consécutifs
            if (s.ConsecutiveFails >= 2 && s.CurrentDifficulty > 1)
            { s.CurrentDifficulty--; s.ConsecutiveFails = 0; }

            if (s.Hearts <= 0)
            {
                s.Finished = true;
                return BuildAnswerResponse(s, false, 0, true,
                    Msg(s.Language, "Plus de cœurs ! Recommence ton aventure.",
                        "No more hearts! Try again.", "لا مزيد من القلوب! حاول مجدداً."));
            }

            return BuildAnswerResponse(s, false, 0, false,
                Msg(s.Language, "Essaie encore, tu peux le faire !",
                    "Try again, you can do it!", "حاول مجدداً، يمكنك ذلك!"));
        }
    }

    // ── Fin du parcours : les missions seules ne suffisent pas, il faut atteindre la sortie ──

    public AnswerResponse CompleteMaze(string sessionId)
    {
        var s = GetSession(sessionId) ?? throw new ArgumentException("Partie introuvable.");
        if (s.Hearts <= 0)
            throw new ArgumentException("La partie est terminée : tous les cœurs ont été perdus.");
        if (s.CurrentIndex < s.Results.Count)
            throw new ArgumentException("Il reste des missions à accomplir avant d'ouvrir la sortie.");
        s.Finished = true;
        return BuildAnswerResponse(s, true, 0, true,
            Msg(s.Language, "Bravo ! Tu as trouvé la sortie du labyrinthe !", "Great! You found the maze exit!", "أحسنت! لقد وجدت مخرج المتاهة!"));
    }

    // ── Indice ─────────────────────────────────────────────────────────────

    public string GetHint(string sessionId)
    {
        var s = GetSession(sessionId);
        if (s == null || s.Finished || s.CurrentIndex >= s.Results.Count) return "";
        var r = s.Results[s.CurrentIndex];
        r.HintUsed = true;
        return r.Mission.Hint;
    }

    // ── Session ────────────────────────────────────────────────────────────

    public GameSession? GetSession(string sessionId) =>
        Sessions.TryGetValue(sessionId, out var s) ? s : null;

    // ── Labyrinthe ─────────────────────────────────────────────────────────

    public object GetMazeData(string sessionId)
    {
        if (!Mazes.TryGetValue(sessionId, out var maze)) return new { };
        return new
        {
            size = maze.Size,
            hWalls = MazeEngine.SerializeWalls(maze.HorizontalWalls),
            vWalls = MazeEngine.SerializeWalls(maze.VerticalWalls),
            missionCells = maze.MissionCells,
            goalCell = maze.GoalCell,
            startCell = maze.StartCell
        };
    }

    // ── Bon d'achat ────────────────────────────────────────────────────────

    public VoucherDto? GenerateVoucher(string sessionId)
    {
        var s = GetSession(sessionId);
        if (s == null) return null;

        var offers = GetActiveOffers();
        var offer = s.ActiveOfferId != null
            ? offers.FirstOrDefault(o => o.Id == s.ActiveOfferId) ?? offers.FirstOrDefault()
            : offers.FirstOrDefault();

        if (offer == null) return null;
        if (s.ScorePercent < offer.ThresholdPercent) return null;

        var exp = offer.ExpiresAt ?? DateTime.UtcNow.AddDays(30);
        string payload = $"{offer.Id}|{sessionId}|{exp:yyyyMMdd}";
        string sig = ComputeHmac(payload);
        string code = $"MMK-{sig[..8].ToUpper()}-{exp:MMdd}";

        // QR code
        string qrData = "";
        try
        {
            using var qrGen = new QRCodeGenerator();
            using var qrCodeData = qrGen.CreateQrCode(code, QRCodeGenerator.ECCLevel.M);
            using var qrCode = new PngByteQRCode(qrCodeData);
            var pngBytes = qrCode.GetGraphic(4);
            qrData = "data:image/png;base64," + Convert.ToBase64String(pngBytes);
        }
        catch { /* QRCoder optionnel */ }

        return new VoucherDto
        {
            Code = code,
            QrDataUrl = qrData,
            OfferId = offer.Id,
            Value = offer.Value,
            ExpiresAt = exp
        };
    }

    // ── Sélection des missions (Tier Logique) ──────────────────────────────

    private List<Mission> SelectMissions(
        List<Mission> pool, List<Mission> unusedFallbackPool, List<string> domains, int perDomain,
        Dictionary<string, int> weights, int diffDelta,
        string language, int age)
    {
        var selected = new List<Mission>();
        int targetDifficulty = Math.Clamp(1 + diffDelta, 1, 3);

        foreach (var domain in domains)
        {
            // Les missions jouables sont exclusivement des exercices IA scolaires validés.
            var schoolDomains = new HashSet<string>(new[] { "math", "science", "language", "reading", "geo", "history", "eco" }, StringComparer.OrdinalIgnoreCase);
            if (!schoolDomains.Contains(domain)) continue;
            var candidates = pool
                .Where(m => string.Equals(m.Domain, domain, StringComparison.OrdinalIgnoreCase)
                         && string.Equals(m.Source, "manual", StringComparison.OrdinalIgnoreCase)   // banque fixe : jamais de question générée par l'IA
                         && m.GradeMin == m.GradeMax
                         && !string.IsNullOrWhiteSpace(m.Topic))
                .ToList();

            // Aucun stock fixe, aucune devinette de secours : uniquement des exercices IA
            // associés à une classe précise et à une compétence scolaire.
            if (candidates.Count == 0)
            {
                _log.LogWarning("Aucune question en cache pour {Domain}/{Language}; domaine ignoré.", domain, language);
                continue;
            }
            int takeCount = Math.Min(perDomain, candidates.Count);

            // Les questions jamais présentées sont prioritaires. Aucune question fixe,
            // devinette ou question d'une autre classe n'est utilisée en secours.
            var usedIds = _usage.GetUsedIds(domain, language);
            var unseen = candidates.Where(m => !usedIds.Contains(m.Id)).ToList();
            var selectionPool = unseen.Count >= takeCount
                ? unseen
                : unseen.Concat(candidates.Where(m => usedIds.Contains(m.Id))).ToList();

            // Priorité à la difficulté demandée, puis mélange aléatoire.
            var byDifficulty = selectionPool
                .Where(m => m.Difficulty == targetDifficulty)
                .ToList();
            var source = byDifficulty.Count >= takeCount ? byDifficulty : selectionPool;

            var picked = source
                .OrderBy(_ => Random.Shared.Next())
                .Take(takeCount)
                .ToList();

            _usage.MarkUsed(domain, language, picked.Select(m => m.Id));
            selected.AddRange(picked);

            _log.LogDebug("Domaine {Domain} : {Count}/{PerDomain} missions sélectionnées (diff={Dif})",
                domain, picked.Count, perDomain, targetDifficulty);
        }

        // Conserver l'ordre des domaines choisis par l'enfant :
        // chaque domaine forme un bloc de questions consécutives.
        // Le choix aléatoire et la difficulté sont gérés à l'intérieur de chaque bloc.
        return selected;
    }

    // ── Onboarding weights ─────────────────────────────────────────────────

    private Dictionary<string, int> ComputeDomainWeights(List<OnboardingAnswer> answers)
    {
        var weights = new Dictionary<string, int>();
        var questions = _repo.GetOnboardingQuestions();
        foreach (var ans in answers)
        {
            var q = questions.FirstOrDefault(x => x.Id == ans.QuestionId);
            var c = q?.Choices.FirstOrDefault(x => x.Id == ans.ChoiceId);
            if (c == null) continue;
            foreach (var kv in c.DomainWeights)
            {
                weights.TryGetValue(kv.Key, out int cur);
                weights[kv.Key] = cur + kv.Value;
            }
        }
        return weights;
    }

    private int ComputeDifficultyDelta(List<OnboardingAnswer> answers)
    {
        var questions = _repo.GetOnboardingQuestions();
        int delta = 0;
        foreach (var ans in answers)
        {
            var q = questions.FirstOrDefault(x => x.Id == ans.QuestionId);
            var c = q?.Choices.FirstOrDefault(x => x.Id == ans.ChoiceId);
            if (c != null) delta += c.DifficultyDelta;
        }
        return Math.Clamp(delta, -1, 1);
    }

    // ── Helpers ────────────────────────────────────────────────────────────

    private static void MoveNext(GameSession s)
    {
        // La partie ne se termine pas à la dernière question : le joueur doit encore
        // traverser le labyrinthe et atteindre physiquement la porte de sortie.
        s.CurrentIndex++;
    }

    private AnswerResponse BuildAnswerResponse(
        GameSession s, bool correct, int stars, bool finished, string message)
    {
        bool offerUnlocked = false;
        if (s.ActiveOfferId != null)
        {
            var offer = GetActiveOffers().FirstOrDefault(o => o.Id == s.ActiveOfferId);
            if (offer != null) offerUnlocked = s.ScorePercent >= offer.ThresholdPercent;
        }

        return new AnswerResponse
        {
            Success = true,
            Correct = correct,
            Hearts = s.Hearts,
            Stars = stars,
            Finished = finished,
            Message = message,
            Index = s.CurrentIndex,
            Total = s.Results.Count,
            Score = s.Score,
            MaxScore = s.MaxScore,
            OfferProgress = s.ScorePercent,
            OfferUnlocked = offerUnlocked,
            NextMission = !finished ? ToDto(s, s.CurrentIndex) : null,
            Results = finished
                ? s.Results.Select(r => new ResultSummary
                {
                    Prompt = r.Mission.Prompt,
                    Domain = r.Mission.Domain,
                    Stars = r.Stars,
                    Explanation = r.Mission.Explanation,
                    Media = r.Mission.Media
                }).ToList()
                : new()
        };
    }

    private static MissionDto? ToDto(GameSession s, int index)
    {
        if (index >= s.Results.Count) return null;
        var m = s.Results[index].Mission;
        return new MissionDto
        {
            Index = index,
            Total = s.Results.Count,
            Id = m.Id,
            Domain = m.Domain,
            Type = m.Type,
            Prompt = m.Prompt,
            PromptAudio = m.PromptAudio,
            Media = m.Media,
            Choices = m.Choices,
            Difficulty = m.Difficulty,
            HasHint = !string.IsNullOrEmpty(m.Hint),
            TeacherValidated = m.TeacherStatus == "validated"
        };
    }

    private static string Msg(string lang, string fr, string en, string ar) => lang switch
    {
        "en" => en,
        "ar" => ar,
        _ => fr
    };

    private static string StarMessage(int stars, string lang) => stars switch
    {
        3 => Msg(lang, "Parfait ! 3 étoiles !", "Perfect! 3 stars!", "رائع! 3 نجوم!"),
        2 => Msg(lang, "Bien joué ! 2 étoiles.", "Well done! 2 stars.", "أحسنت! نجمتان."),
        _ => Msg(lang, "Continue, 1 étoile.", "Keep going, 1 star.", "استمر، نجمة واحدة.")
    };

    private static string GetLocalized(string fr, string en, string ar, string lang) => lang switch
    {
        "en" => en,
        "ar" => ar,
        _ => fr
    };

    private static void ValidateRequest(StartGameRequest req)
    {
        if (req.Age < 6 || req.Age > 14) throw new ArgumentException("Âge invalide (6-14).");
        req.PlayerName = (req.PlayerName ?? "").Trim();
        if (req.PlayerName.Length < 2) throw new ArgumentException("Choisis un pseudo de 2 caractères minimum.");
        if (req.PlayerName.Length > 20) req.PlayerName = req.PlayerName[..20];
        req.Domains ??= new List<string>();
        req.OnboardingAnswers ??= new List<OnboardingAnswer>();
        var (min, max) = MazeEngine.GetDomainLimits(req.Age);
        var domains = req.Domains.Distinct().ToList();
        if (domains.Count < min) throw new ArgumentException($"Choisis au moins {min} domaines.");
        if (domains.Count > max) req.Domains = domains.Take(max).ToList();
        if (req.Language is not ("fr" or "en" or "ar")) req.Language = "fr";
        var knownDomains = new HashSet<string>(new[] { "math", "coding", "general", "science", "animals", "space", "geo", "logic", "history", "language", "reading", "arts", "sport", "food", "eco", "internet", "inventions", "music" }, StringComparer.OrdinalIgnoreCase);
        req.Domains = req.Domains.Where(d => knownDomains.Contains(d)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (req.SchoolPack && req.Grade is null) req.SchoolPack = false;   // le pack nécessite une classe
        // Abqarino scolaire n'accepte que les matières avec progression pédagogique définie.
        var schoolDomains = new HashSet<string>(new[] { "math", "science", "language", "reading", "eco", "geo", "history" }, StringComparer.OrdinalIgnoreCase);
        req.Domains = req.Domains.Where(d => schoolDomains.Contains(d)).ToList();
        if (req.Domains.Count < min) throw new ArgumentException($"Choisis au moins {min} domaines valides.");
        if (req.Grade is < 1 or > 9) throw new ArgumentException("Choisis une classe scolaire valide, de la 1ère à la 9ème année.");
        if (req.Grade is null) throw new ArgumentException("Choisis ta classe scolaire avant de commencer.");
    }

    private string ComputeHmac(string data)
    {
        var key = Encoding.UTF8.GetBytes(HmacKey);
        using var hmac = new HMACSHA256(key);
        var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(data));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
