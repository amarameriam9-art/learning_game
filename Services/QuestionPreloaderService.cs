using MazeMindKids.Models;
using MazeMindKids.Repositories;

namespace MazeMindKids.Services;

/// <summary>
/// Prépare des lots IA scolaires au démarrage puis renouvelle les stocks faibles.
/// Aucun contenu fixe ou générique n'est utilisé comme solution de repli.
/// </summary>
public sealed class QuestionPreloaderService : BackgroundService
{
    private const int RefillThreshold = 10;
    private const int BatchSize = 10;
    private const int MaxAiQuestionsPerDomainLanguageBand = 100;
    private const int MaxParallelGenerations = 2;
    private static readonly string[] Languages = { "fr", "ar", "en" };
    private static readonly HashSet<string> SchoolDomains = new(StringComparer.OrdinalIgnoreCase)
        { "math", "science", "language", "reading", "geo", "history", "eco" };
    private static readonly (int GradeMin, int GradeMax, int Difficulty)[] AgeBands =
    {
        (1, 3, 1), // 6-8 ans
        (4, 6, 2), // 9-11 ans
        (7, 9, 3)  // 12-14 ans
    };

    private readonly IQuestionGenerator _generator;
    private readonly IContentRepository _content;
    private readonly QuestionUsageStore _usage;
    private readonly ILogger<QuestionPreloaderService> _log;

    public QuestionPreloaderService(
        IQuestionGenerator generator,
        IContentRepository content,
        QuestionUsageStore usage,
        ILogger<QuestionPreloaderService> log)
    {
        _generator = generator;
        _content = content;
        _usage = usage;
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Premier remplissage dès le démarrage, puis contrôle périodique.
        bool firstPass = true;
        while (!stoppingToken.IsCancellationRequested)
        {
            if (!firstPass)
            {
                try { await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken); }
                catch (OperationCanceledException) { break; }
            }
            firstPass = false;
            var domains = _content.GetDomains().Where(d => SchoolDomains.Contains(d.Id)).ToList();
            var jobs = new List<(Domain domain, string language, int gradeMin, int gradeMax, int difficulty)>();
            var all = _content.GetAllMissions();

            foreach (var domain in domains)
            foreach (var language in Languages)
            foreach (var band in AgeBands)
            {
                var stock = all.Where(m =>
                    string.Equals(m.Domain, domain.Id, StringComparison.OrdinalIgnoreCase) &&
                    m.Language == language && m.GradeMin <= band.GradeMax && m.GradeMax >= band.GradeMin &&
                    string.Equals(m.Source, "ai", StringComparison.OrdinalIgnoreCase) &&
                    m.GradeMin == m.GradeMax && !string.IsNullOrWhiteSpace(m.Topic) &&
                    m.Status == "approved").ToList();

                var used = _usage.GetUsedIds(domain.Id, language);
                int unusedCount = stock.Count(m => !used.Contains(m.Id));
                int aiCount = stock.Count(m => string.Equals(m.Source, "ai", StringComparison.OrdinalIgnoreCase));

                if (unusedCount < RefillThreshold && aiCount < MaxAiQuestionsPerDomainLanguageBand)
                    jobs.Add((domain, language, band.GradeMin, band.GradeMax, band.Difficulty));
            }

            if (jobs.Count == 0) continue;
            _log.LogInformation("Réapprovisionnement IA en arrière-plan : {Count} stocks faibles", jobs.Count);

            using var semaphore = new SemaphoreSlim(MaxParallelGenerations);
            var tasks = jobs.Select(async job =>
            {
                await semaphore.WaitAsync(stoppingToken);
                try
                {
                    // Re-vérifier avant l'appel pour éviter de générer inutilement.
                    var current = _content.GetAllMissions().Where(m =>
                        string.Equals(m.Domain, job.domain.Id, StringComparison.OrdinalIgnoreCase) &&
                        m.Language == job.language && m.GradeMin <= job.gradeMax && m.GradeMax >= job.gradeMin &&
                        string.Equals(m.Source, "ai", StringComparison.OrdinalIgnoreCase) &&
                        m.GradeMin == m.GradeMax && !string.IsNullOrWhiteSpace(m.Topic) &&
                        m.Status == "approved").ToList();
                    var used = _usage.GetUsedIds(job.domain.Id, job.language);
                    if (current.Count(m => !used.Contains(m.Id)) >= RefillThreshold) return;
                    if (current.Count(m => string.Equals(m.Source, "ai", StringComparison.OrdinalIgnoreCase)) >= MaxAiQuestionsPerDomainLanguageBand) return;

                    var generated = await _generator.GenerateAsync(new GenerateRequest
                    {
                        Domain = job.domain.Id,
                        Language = job.language,
                        GradeMin = job.gradeMin,
                        GradeMax = job.gradeMax,
                        Difficulty = job.difficulty,
                        Count = BatchSize
                    }, "Réapprovisionnement automatique", stoppingToken);

                    int added = _content.AddMissions(generated);
                    _log.LogInformation("Stock réapprovisionné : {Domain}/{Language}, classes {GradeMin}-{GradeMax}, {Count} questions IA ajoutées",
                        job.domain.Id, job.language, job.gradeMin, job.gradeMax, added);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    // Arrêt normal de l'application.
                }
                catch (Exception ex)
                {
                    // En cas d'indisponibilité IA, aucune question non scolaire n'est utilisée en secours.
                    _log.LogWarning(ex, "Réapprovisionnement ignoré pour {Domain}/{Language}, classes {GradeMin}-{GradeMax}", job.domain.Id, job.language, job.gradeMin, job.gradeMax);
                }
                finally
                {
                    semaphore.Release();
                }
            }).ToList();

            try { await Task.WhenAll(tasks); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
        }
    }
}
