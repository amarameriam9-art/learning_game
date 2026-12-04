using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using MazeMindKids.Models;
using MazeMindKids.Repositories;

namespace MazeMindKids.Services;

public class GenerateRequest
{
    public string Domain { get; set; } = "";
    public string Language { get; set; } = "fr";
    public int GradeMin { get; set; } = 1;
    public int GradeMax { get; set; } = 1;
    public int Difficulty { get; set; } = 1;
    public int Count { get; set; } = 5;
    public string? Topic { get; set; }
}

public interface IQuestionGenerator
{
    Task<List<Mission>> GenerateAsync(GenerateRequest req, string teacher, CancellationToken ct = default);
}

/// <summary>
/// Génère des questions avec l'IA (API Anthropic). Les questions sont JOUABLES tout de suite
/// (Status = "approved", Source = "ai") et marquées « à valider » : l'enseignant les vérifie ensuite
/// dans son espace (valider ou rejeter ; une question rejetée disparaît du jeu).
/// La clé API reste côté serveur (Anthropic:ApiKey).
/// </summary>
public class QuestionGenerator : IQuestionGenerator
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(60) };
    private static readonly object Gate = new();
    private static DateOnly _day;
    private static int _calls;
    private static readonly string[] Emojis = { "🌟", "🔹", "🔸" };

    private readonly IContentRepository _repo;
    private readonly IConfiguration _cfg;
    private readonly ILogger<QuestionGenerator> _log;

    public QuestionGenerator(IContentRepository repo, IConfiguration cfg, ILogger<QuestionGenerator> log)
    { _repo = repo; _cfg = cfg; _log = log; }

    public async Task<List<Mission>> GenerateAsync(GenerateRequest req, string teacher, CancellationToken ct = default)
    {
        var (provider, apiKey) = ResolveProvider();

        // ── Validation de la demande ──
        var schoolDomains = new HashSet<string>(new[] { "math", "science", "language", "reading", "geo", "history", "eco" }, StringComparer.OrdinalIgnoreCase);
        if (!schoolDomains.Contains(req.Domain))
            throw new InvalidOperationException("Cette catégorie n'appartient pas aux matières scolaires d'Abqarino.");
        var domain = _repo.GetDomains().FirstOrDefault(d => d.Id == req.Domain)
                     ?? throw new InvalidOperationException("Matière inconnue.");
        var lang = req.Language is "fr" or "en" or "ar" ? req.Language : "fr";
        int gMin = Math.Clamp(req.GradeMin, 1, 9), gMax = Math.Clamp(req.GradeMax, gMin, 9);
        int diff = Math.Clamp(req.Difficulty, 1, 3), count = Math.Clamp(req.Count, 1, 10);
        var topic = req.Topic?.Trim();
        int targetAgeMin = gMin <= 3 ? 6 : gMin <= 6 ? 9 : 12;
        int targetAgeMax = gMax <= 3 ? 8 : gMax <= 6 ? 11 : 14;
        if (topic is { Length: > 120 }) topic = topic[..120];

        // ── Limite quotidienne (maîtrise du coût) ──
        int limit = _cfg.GetValue<int?>("Ai:DailyLimit") ?? 30;
        lock (Gate)
        {
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            if (_day != today) { _day = today; _calls = 0; }
            if (_calls >= limit) throw new InvalidOperationException($"Limite de {limit} générations par jour atteinte.");
            _calls++;
        }

        var langName = lang switch { "ar" => "arabe standard moderne (العربية الفصحى المبسّطة)", "en" => "anglais", _ => "français" };
        var curriculum = CurriculumGuidance(domain.Id, gMin, gMax);
        var user = $$"""
            Génère {{count}} véritables exercices scolaires à choix multiple pour un jeu éducatif tunisien.
            - Langue des questions, réponses, indice et explication : {{langName}}
            - Matière : {{domain.NameFr}} ({{domain.Id}})
            - Classes autorisées : {{gMin}} à {{gMax}} de l'enseignement de base tunisien.
            - Âges indicatifs : {{targetAgeMin}} à {{targetAgeMax}} ans.
            - Difficulté : {{diff}} sur 3. La difficulté doit porter sur le raisonnement, pas sur des formulations inutilement compliquées.
            - Référentiel pédagogique de progression par classe :
            {{curriculum}}
            - Chapitre / thème demandé par l'enseignant : {{(string.IsNullOrWhiteSpace(topic) ? "choisir une compétence pertinente dans le référentiel ci-dessus" : topic)}}

            EXIGENCES PÉDAGOGIQUES OBLIGATOIRES :
            - Chaque question doit évaluer une compétence scolaire précise du niveau indiqué : compréhension, application d'une règle, résolution d'un problème, interprétation ou raisonnement.
            - Interdiction des devinettes, questions de culture générale, faits anecdotiques et questions du type « combien de… » sans compétence scolaire identifiable.
            - Utiliser des situations concrètes, des consignes scolaires naturelles et des données suffisantes pour résoudre l'exercice.
            - Respecter strictement la progression de la classe attribuée à chaque question. Ne pas mélanger les notions de plusieurs classes dans un même exercice.
            - Chaque question a UNE seule bonne réponse vérifiable et deux distracteurs plausibles mais faux.
            - Question claire, concise (moins de 200 caractères), vocabulaire adapté à la classe.
            - Pas de question dépendant d'une image ou d'un son ; pas de doublon.
            - "hint" : un indice progressif qui aide à démarrer sans donner la réponse.
            - "explanation" : expliquer la démarche ou la règle, pas seulement répéter la bonne réponse.
            - "emoji" : un seul emoji lié à l'exercice.
            - "grade" : numéro exact de la classe évaluée, obligatoirement compris entre {{gMin}} et {{gMax}}.
            - Si plusieurs classes sont demandées, répartir les questions entre les classes autorisées et indiquer le niveau exact de chacune.
            - Rédiger entièrement dans la langue demandée, avec une formulation naturelle et adaptée au contexte scolaire.

            Réponds UNIQUEMENT avec un tableau JSON valide, sans texte autour ni balises, de cette forme :
            [{"grade":1,"prompt":"...","correct":"bonne réponse","wrong":["mauvaise 1","mauvaise 2"],"hint":"...","explanation":"...","emoji":"🍎"}]
            """;

        var text = await CallModelAsync(provider, apiKey, SystemPrompt, user, ct);
        int a = text.IndexOf('['), b2 = text.LastIndexOf(']');
        if (a < 0 || b2 <= a) throw new InvalidOperationException("Réponse de l'IA illisible, réessaie.");

        var existing = _repo.GetAllMissions().Where(m => m.Language == lang).Select(m => Norm(m.Prompt)).ToHashSet();
        var existingIds = _repo.GetAllMissions().Select(m => m.Id).ToHashSet();
        var stamp = DateTime.UtcNow.ToString("yyMMddHHmmss");
        var result = new List<Mission>();

        using (var items = JsonDocument.Parse(text[a..(b2 + 1)]))
        {
            foreach (var it in items.RootElement.EnumerateArray())
            {
                if (result.Count >= count) break;
                string prompt = S(it, "prompt"), correct = S(it, "correct");
                if (!it.TryGetProperty("grade", out var gradeValue) || !gradeValue.TryGetInt32(out var itemGrade)) continue;
                if (itemGrade < gMin || itemGrade > gMax) continue;
                int itemAgeMin = itemGrade <= 3 ? 6 : itemGrade <= 6 ? 9 : 12;
                int itemAgeMax = itemGrade <= 3 ? 8 : itemGrade <= 6 ? 11 : 14;
                var wrong = it.TryGetProperty("wrong", out var w) && w.ValueKind == JsonValueKind.Array
                    ? w.EnumerateArray().Select(x => (x.GetString() ?? "").Trim()).Where(x => x.Length > 0).ToList() : new();
                if (prompt.Length is < 12 or > 200 || correct.Length is < 1 or > 60 || wrong.Count < 2) continue;
                var normalizedPrompt = prompt.ToLowerInvariant();
                string[] bannedPatterns = { "combien de lettres", "how many letters", "كم عدد حروف", "mystery", "devinette", "riddle", "culture générale", "general knowledge" };
                if (bannedPatterns.Any(x => normalizedPrompt.Contains(x, StringComparison.OrdinalIgnoreCase))) continue;
                if (S(it, "hint").Length < 8 || S(it, "explanation").Length < 20) continue;
                wrong = wrong.Take(2).ToList();
                var labels = new[] { correct, wrong[0], wrong[1] };
                if (labels.Any(x => x.Length > 60) || labels.Select(x => x.ToLowerInvariant()).Distinct().Count() != 3) continue;
                bool hasArabic = Regex.IsMatch(prompt, @"[\u0600-\u06FF]");
                if ((lang == "ar") != hasArabic) continue;                       // langue incohérente
                var key = Norm(prompt);
                if (!existing.Add(key)) continue;                                  // doublon

                // la bonne réponse n'est pas toujours en première position
                var order = Enumerable.Range(0, 3).OrderBy(_ => Random.Shared.Next()).ToList();
                var choices = order.Select((src, pos) => new Choice { Id = ((char)('a' + pos)).ToString(), Label = labels[src], Emoji = Emojis[pos] }).ToList();
                var correctId = choices[order.IndexOf(0)].Id;

                var id = $"ai-{domain.Id}-{lang}-{stamp}-{result.Count + 1}";
                while (existingIds.Contains(id)) id += "x";
                existingIds.Add(id);
                var emoji = S(it, "emoji");
                result.Add(new Mission
                {
                    Id = id, Domain = domain.Id, Language = lang, AgeMin = itemAgeMin, AgeMax = itemAgeMax, Difficulty = diff,
                    Type = "choice", Prompt = prompt, Media = emoji.Length is > 0 and <= 8 ? emoji : domain.Emoji,
                    Choices = choices, Correct = correctId,
                    Hint = Trunc(S(it, "hint"), 200), Explanation = Trunc(S(it, "explanation"), 250),
                    Status = "approved", Source = "ai", GradeMin = itemGrade, GradeMax = itemGrade,
                    Topic = $"Compétence scolaire — {domain.NameFr}, {itemGrade}ème année" + (string.IsNullOrWhiteSpace(topic) ? "" : $" — {topic}"),
                    TeacherStatus = "pending", ReviewNote = $"Généré par IA (demandé par {teacher}) — à vérifier."
                });
            }
        }
        if (result.Count == 0) throw new InvalidOperationException("L'IA n'a produit aucune question valide, réessaie.");
        return result;
    }

    // Repères de progression pédagogique par classe. Ils guident la génération ;
    // l'enseignant conserve la validation finale selon le manuel et l'édition utilisés.
    private static string CurriculumGuidance(string domain, int min, int max)
    {
        var map = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            ["math"] = new[] { "Nombres naturels, dénombrement, comparaison, additions et soustractions simples ; situations de partage concrètes.", "Numération et calculs additifs/soustractifs, premières situations multiplicatives, mesures usuelles et figures simples.", "Tables et techniques opératoires, multiplication/division, problèmes à étapes, mesures et géométrie plane élémentaire.", "Nombres entiers et décimaux simples, opérations, fractions usuelles, périmètre, aire et problèmes de proportionnalité intuitive.", "Fractions et décimaux, opérations, conversions de mesures, angles, périmètres/aires et problèmes à plusieurs étapes.", "Nombres décimaux et fractionnaires, divisibilité, proportionnalité, solides, mesures et résolution de problèmes complexes.", "Nombres relatifs et rationnels, calcul littéral introductif, proportionnalité, angles, triangles et organisation de données.", "Calcul numérique et littéral, équations simples, fractions, proportionnalité, théorèmes géométriques et statistiques.", "Nombres réels, puissances/racines selon progression, calcul littéral, équations/inéquations, fonctions et géométrie démonstrative." },
            ["science"] = new[] { "Observer, décrire et classer le vivant et les objets ; besoins des êtres vivants et phénomènes quotidiens.", "États et propriétés simples de la matière, hygiène, alimentation, environnement proche et observations guidées.", "Fonctions du corps, cycles de vie, matière et changements observables, eau et environnement.", "Organes et fonctions essentielles, nutrition, respiration, états de la matière et expériences simples.", "Reproduction et développement du vivant, mélanges et solutions, énergie et phénomènes physiques observables.", "Écosystèmes, santé, matière, circuits électriques simples et démarche expérimentale.", "Cellule et organisation du vivant, fonctions biologiques, transformations physiques et chimiques simples.", "Reproduction, génétique introductive selon progression, électricité, forces, énergie et démarche expérimentale.", "Fonctionnement intégré des systèmes vivants, hérédité/environnement, transformations de matière et lois physiques étudiées." },
            ["language"] = new[] { "Identifier lettres, sons, syllabes et mots ; comprendre et produire de courtes phrases orales/écrites.", "Lire des phrases et courts textes ; reconnaître noms, verbes et marques simples ; produire quelques phrases cohérentes.", "Compréhension de textes courts, phrase simple, accords fréquents, conjugaison de base et petit paragraphe.", "Nature et fonction de mots usuels, accords dans le groupe nominal, conjugaison courante et rédaction organisée.", "Compréhension fine, types/formes de phrases, classes grammaticales, accords et temps verbaux étudiés.", "Syntaxe de la phrase, fonctions grammaticales, conjugaison et production d'un texte structuré.", "Analyse grammaticale, propositions simples, accords complexes, cohérence textuelle et argumentation guidée.", "Phrase complexe, subordination, discours rapporté, nuances lexicales et rédaction structurée.", "Analyse de textes, syntaxe complexe, cohésion, registres, argumentation et expression écrite autonome." },
            ["reading"] = new[] { "Repérer personnages, lieux et actions dans un texte très court ; remettre des images/événements en ordre.", "Comprendre l'idée principale, retrouver une information explicite et raconter une suite simple.", "Identifier personnages, cadre, chronologie et cause/conséquence ; justifier par un indice du texte.", "Distinguer récit et description, inférer une émotion ou une intention à partir du texte.", "Repérer thème, narrateur, chronologie, vocabulaire en contexte et informations implicites simples.", "Interpréter les intentions, les relations entre personnages et les effets de choix de mots.", "Analyser point de vue, structure narrative, implicite et procédés d'écriture accessibles.", "Comparer des textes, analyser registres, point de vue, argumentation et implicite.", "Interpréter la construction, les procédés, les valeurs et les enjeux d'un texte avec justification." },
            ["geo"] = new[] { "Se repérer dans l'espace proche ; vocabulaire de position, quartier, école et paysage familier.", "Lire un plan simple, distinguer espaces urbains/ruraux et décrire un paysage proche.", "Utiliser légende et repères simples ; situer la Tunisie et décrire des paysages.", "Lire cartes et échelles simples ; relief, climat et activités humaines dans des espaces étudiés.", "Situer des régions et pays, relier relief/climat/ressources aux activités humaines.", "Analyser cartes thématiques, population, ressources et organisation de territoires.", "Localiser et comparer des espaces, mobiliser cartes, échelles et facteurs de répartition.", "Étudier dynamiques territoriales, population, développement et relations entre espaces.", "Analyser enjeux territoriaux, ressources, mondialisation et inégalités à plusieurs échelles." },
            ["history"] = new[] { "Se repérer dans le temps : avant/après, journée, saisons, générations et traces du passé.", "Construire une chronologie simple et distinguer passé proche et passé lointain.", "Lire des documents simples et situer quelques repères historiques étudiés.", "Ordonner des périodes et relier un événement à son contexte à partir d'un document.", "Identifier acteurs, causes et conséquences d'événements des périodes étudiées.", "Comparer des sociétés/périodes et exploiter frises, cartes et documents historiques.", "Contextualiser des faits, distinguer causes/conséquences et analyser des sources simples.", "Analyser changements et continuités, acteurs et documents de périodes étudiées.", "Construire une explication historique argumentée à partir de documents et repères chronologiques." },
            ["eco"] = new[] { "Observer la propreté de l'école et les gestes simples pour protéger le milieu proche.", "Trier quelques déchets et identifier des gestes d'économie d'eau et d'énergie.", "Comprendre les besoins des plantes/animaux et les gestes de protection du milieu.", "Relier ressources naturelles, usages quotidiens et économies possibles.", "Identifier pollution, déchets, ressources et gestes de prévention dans son environnement.", "Expliquer des relations simples dans un écosystème et les effets d'activités humaines.", "Analyser chaînes alimentaires, biodiversité, pollution et actions de protection.", "Étudier pressions sur les ressources, risques environnementaux et solutions collectives.", "Évaluer des enjeux de développement durable, ressources, climat et responsabilité humaine." }
        };
        if (!map.TryGetValue(domain, out var grades))
            return "Privilégier une compétence scolaire observable et une activité d'application, de compréhension ou de raisonnement adaptée à la classe. Éviter la culture générale et les anecdotes.";
        var lines = new List<string>();
        for (int g = min; g <= max; g++) lines.Add($"Classe {g} : {grades[g - 1]}");
        return string.Join("\n", lines);
    }

    // ── fournisseur d'IA : Gemini (niveau gratuit) ou Claude (Anthropic) ──
    private const string SystemPrompt = "Tu es un concepteur pédagogique expert du programme scolaire tunisien. Tu écris des questions exactes, claires et adaptées aux enfants.";

    private (string Provider, string Key) ResolveProvider()
    {
        var gem = _cfg["Gemini:ApiKey"]; var ant = _cfg["Anthropic:ApiKey"];
        var wanted = (_cfg["Ai:Provider"] ?? "").Trim().ToLowerInvariant();
        if (wanted == "gemini" || (wanted == "" && !string.IsNullOrWhiteSpace(gem)))
        {
            if (string.IsNullOrWhiteSpace(gem)) throw new InvalidOperationException("Clé Gemini non configurée : définis Gemini:ApiKey (variable Gemini__ApiKey).");
            return ("gemini", gem);
        }
        if (string.IsNullOrWhiteSpace(ant)) throw new InvalidOperationException("Clé API non configurée : définis Gemini:ApiKey (gratuit) ou Anthropic:ApiKey.");
        return ("anthropic", ant);
    }

    private async Task<string> CallModelAsync(string provider, string apiKey, string system, string user, CancellationToken ct)
    {
        if (provider != "gemini") return await CallAnthropicAsync(apiKey, system, user, ct);

        // Gemini : modèle principal puis modèles de secours ; nouvel essai si Google est surchargé (503)
        var models = new List<string> { _cfg["Gemini:Model"] ?? "gemini-3.5-flash" };
        models.AddRange(_cfg.GetSection("Gemini:FallbackModels").GetChildren().Select(c => c.Value ?? "").Where(x => x.Length > 0));
        bool overloaded = false, quota = false;

        foreach (var model in models.Distinct())
        {
            for (int attempt = 1; attempt <= 2; attempt++)
            {
                var body = JsonSerializer.Serialize(new
                {
                    system_instruction = new { parts = new[] { new { text = system } } },
                    contents = new[] { new { role = "user", parts = new[] { new { text = user } } } },
                    generationConfig = new { responseMimeType = "application/json", maxOutputTokens = 3000, temperature = 0.4 }
                });
                using var msg = new HttpRequestMessage(HttpMethod.Post,
                    $"https://generativelanguage.googleapis.com/v1beta/models/{Uri.EscapeDataString(model)}:generateContent")
                { Content = new StringContent(body, Encoding.UTF8, "application/json") };
                msg.Headers.Add("x-goog-api-key", apiKey);   // clé dans l'en-tête, jamais dans l'URL

                using var res = await Http.SendAsync(msg, ct);
                var raw = await res.Content.ReadAsStringAsync(ct);
                int code = (int)res.StatusCode;

                if (res.IsSuccessStatusCode) return ParseGemini(raw);

                _log.LogWarning("Gemini {Model} (essai {N}) : {Code} {Body}", model, attempt, code, raw.Length > 300 ? raw[..300] : raw);
                if (code is 500 or 502 or 503 or 504) { overloaded = true; if (attempt == 1) { await Task.Delay(2500, ct); continue; } break; }   // surcharge : 2e essai puis modèle suivant
                if (code == 429) { quota = true; break; }                                                                                         // quota de ce modèle : modèle suivant
                if (code == 404) break;                                                                                                           // modèle inconnu : modèle suivant
                throw new InvalidOperationException("Clé refusée ou requête invalide : vérifie la clé API (Gemini__ApiKey) et le nom du modèle.");
            }
        }
        if (overloaded) throw new InvalidOperationException("Les serveurs Gemini sont surchargés en ce moment. Réessaie dans quelques minutes.");
        if (quota) throw new InvalidOperationException("Limite du niveau gratuit atteinte : réessaie dans une minute (ou demain).");
        throw new InvalidOperationException("Aucun modèle Gemini disponible : vérifie Gemini:Model dans la configuration.");
    }

    private static string ParseGemini(string raw)
    {
        using var doc = JsonDocument.Parse(raw);
        if (!doc.RootElement.TryGetProperty("candidates", out var cands) || cands.GetArrayLength() == 0)
            throw new InvalidOperationException("L'IA n'a pas répondu (contenu bloqué), réessaie avec un autre thème.");
        if (!cands[0].TryGetProperty("content", out var c) || !c.TryGetProperty("parts", out var parts) || parts.ValueKind != JsonValueKind.Array)
            return "";
        return string.Concat(parts.EnumerateArray().Where(x => x.TryGetProperty("text", out _)).Select(x => x.GetProperty("text").GetString()));
    }

    private async Task<string> CallAnthropicAsync(string apiKey, string system, string user, CancellationToken ct)
    {
        var body = JsonSerializer.Serialize(new
        {
            model = _cfg["Anthropic:Model"] ?? "claude-sonnet-5-5",
            max_tokens = 2200, system,
            messages = new[] { new { role = "user", content = user } }
        });
        using var msg = new HttpRequestMessage(HttpMethod.Post, "https://api.anthropic.com/v1/messages")
        { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        msg.Headers.Add("x-api-key", apiKey);
        msg.Headers.Add("anthropic-version", "2023-06-01");

        using var res = await Http.SendAsync(msg, ct);
        var raw = await res.Content.ReadAsStringAsync(ct);
        if (!res.IsSuccessStatusCode)
        {
            _log.LogWarning("API Anthropic : {Code} {Body}", (int)res.StatusCode, raw.Length > 400 ? raw[..400] : raw);
            if ((int)res.StatusCode == 429) throw new InvalidOperationException("Limite atteinte : réessaie dans une minute.");
            if ((int)res.StatusCode is 400 or 401 or 403 or 404) throw new InvalidOperationException("Clé refusée ou modèle indisponible : vérifie la clé API et le nom du modèle.");
            throw new InvalidOperationException("Le service d'IA est indisponible, réessaie dans quelques minutes.");
        }
        using var doc = JsonDocument.Parse(raw);
        return string.Concat(doc.RootElement.GetProperty("content").EnumerateArray()
            .Where(x => x.TryGetProperty("text", out _)).Select(x => x.GetProperty("text").GetString()));
    }

    // ── helpers ──
    private static string S(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? (v.GetString() ?? "").Trim() : "";
    private static string Trunc(string s, int n) => s.Length > n ? s[..n] : s;
    private static string Norm(string s) => new string(s.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
    /// <summary>Âge de référence utilisé par le jeu pour une classe (6, 8, 10 ou 12 ans).</summary>
    private static int AnchorAge(int g) => g <= 2 ? 6 : g <= 4 ? 8 : g <= 6 ? 10 : 12;
}
