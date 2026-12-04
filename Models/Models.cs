namespace MazeMindKids.Models;

// ─── Contenu ───────────────────────────────────────────────────────────────

public class Mission
{
    public string Id { get; set; } = "";
    public string Domain { get; set; } = "";
    public string Language { get; set; } = "fr";
    public int AgeMin { get; set; } = 6;
    public int AgeMax { get; set; } = 14;
    public int Difficulty { get; set; } = 1;
    public string Type { get; set; } = "choice";   // choice | image-choice | count | odd-one-out | sound-choice
    public string Prompt { get; set; } = "";
    public string? PromptAudio { get; set; }
    public string Media { get; set; } = "💡";
    public List<Choice> Choices { get; set; } = new();
    public string Correct { get; set; } = "a";
    public string Hint { get; set; } = "";
    public string Explanation { get; set; } = "";
    public string Status { get; set; } = "approved";   // draft | reviewed | approved
    public int Version { get; set; } = 1;

    // ── Lien avec l'école (programme tunisien) ────────────────────────────
    public int GradeMin { get; set; } = 1;          // 1 = 1ère année de base … 9 = 9ème année
    public int GradeMax { get; set; } = 9;
    public string? Topic { get; set; }               // compétence / chapitre du programme
    public string TeacherStatus { get; set; } = "pending";   // pending | validated | rejected
    public string Source { get; set; } = "manual";           // manual | ai (généré par IA : brouillon jusqu'à validation)
    public string? ReviewedBy { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public string? ReviewNote { get; set; }
}

public class MissionReviewRequest
{
    public string Status { get; set; } = "pending";
    public int GradeMin { get; set; } = 1;
    public int GradeMax { get; set; } = 9;
    public string? Topic { get; set; }
    public string? Note { get; set; }
}

public class Choice
{
    public string Id { get; set; } = "";
    public string Label { get; set; } = "";
    public string? Emoji { get; set; }
    public string? ImageUrl { get; set; }
}

public class Domain
{
    public string Id { get; set; } = "";
    public string NameFr { get; set; } = "";
    public string NameEn { get; set; } = "";
    public string NameAr { get; set; } = "";
    public string Emoji { get; set; } = "⭐";
    public string Color { get; set; } = "#6478e8";
    public string? AudioUrl { get; set; }
}

public class OnboardingQuestion
{
    public string Id { get; set; } = "";
    public int AgeMin { get; set; } = 10;
    public string TextFr { get; set; } = "";
    public string TextEn { get; set; } = "";
    public string TextAr { get; set; } = "";
    public List<OnboardingChoice> Choices { get; set; } = new();
}

public class OnboardingChoice
{
    public string Id { get; set; } = "";
    public string LabelFr { get; set; } = "";
    public string LabelEn { get; set; } = "";
    public string LabelAr { get; set; } = "";
    public string? Emoji { get; set; }
    public Dictionary<string, int> DomainWeights { get; set; } = new();
    public int DifficultyDelta { get; set; } = 0;
}

public class Offer
{
    public string Id { get; set; } = "";
    public string TitleFr { get; set; } = "";
    public string TitleEn { get; set; } = "";
    public string TitleAr { get; set; } = "";
    public double ThresholdPercent { get; set; } = 70;
    public string Type { get; set; } = "voucher";
    public string Value { get; set; } = "10%";
    public DateTime? ExpiresAt { get; set; }
}

// ─── Session & Jeu ─────────────────────────────────────────────────────────

public class StartGameRequest
{
    public string PlayerName { get; set; } = "";
    public int Age { get; set; }
    public int? Grade { get; set; }   // classe 1..9 (facultatif) : filtre sur le programme scolaire
    public bool SchoolPack { get; set; }   // Pack scolaire Premium : questions strictement limitées à la classe (Grade)
    public string Language { get; set; } = "fr";
    public List<string> Domains { get; set; } = new();
    public List<OnboardingAnswer> OnboardingAnswers { get; set; } = new();

    // Renseignés exclusivement côté serveur lorsque le parent est connecté.
    public string? ParentId { get; set; }
    public string? ParentChildId { get; set; }
}

public class OnboardingAnswer
{
    public string QuestionId { get; set; } = "";
    public string ChoiceId { get; set; } = "";
}

public class AnswerRequest
{
    public string Answer { get; set; } = "";
}

public class GameSession
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string PlayerName { get; set; } = "Explorateur";
    public int Age { get; set; }
    public string Language { get; set; } = "fr";
    public List<string> Domains { get; set; } = new();
    public List<MissionResult> Results { get; set; } = new();
    public int Hearts { get; set; } = 3;
    public int CurrentIndex { get; set; }
    public bool Finished { get; set; }
    public int ConsecutiveFails { get; set; }
    public int ConsecutiveWins { get; set; }
    public int CurrentDifficulty { get; set; } = 1;   // adaptatif
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string? ParentId { get; set; }
    public string? ParentChildId { get; set; }
    public string? ActiveOfferId { get; set; }

    public int Score => Results.Sum(x => x.Stars);
    public int MaxScore => Results.Count * 3;
    public double ScorePercent => MaxScore == 0 ? 0 : (double)Score / MaxScore * 100;
    public string CurrentDomain => CurrentIndex < Results.Count ? Results[CurrentIndex].Mission.Domain : "";
}

public class MissionResult
{
    public Mission Mission { get; set; } = new();
    public int Stars { get; set; }
    public int Attempts { get; set; }
    public bool Completed { get; set; }
    public bool HintUsed { get; set; }
}

// ─── Réponses API ──────────────────────────────────────────────────────────

public class StartGameResponse
{
    public bool Success { get; set; }
    public string SessionId { get; set; } = "";
    public int Total { get; set; }
    public MissionDto? FirstMission { get; set; }
    public string? Message { get; set; }
    public OfferDto? Offer { get; set; }
}

public class MissionDto
{
    public int Index { get; set; }
    public int Total { get; set; }
    public string Id { get; set; } = "";
    public string Domain { get; set; } = "";
    public string Type { get; set; } = "choice";
    public string Prompt { get; set; } = "";
    public string? PromptAudio { get; set; }
    public string Media { get; set; } = "";
    public List<Choice> Choices { get; set; } = new();
    public int Difficulty { get; set; }
    public bool HasHint { get; set; }
    public bool TeacherValidated { get; set; }
}

public class AnswerResponse
{
    public bool Success { get; set; }
    public bool Correct { get; set; }
    public int Hearts { get; set; }
    public int Stars { get; set; }
    public bool Finished { get; set; }
    public string Message { get; set; } = "";
    public int Index { get; set; }
    public int Total { get; set; }
    public int Score { get; set; }
    public int MaxScore { get; set; }
    public double OfferProgress { get; set; }
    public bool OfferUnlocked { get; set; }
    public List<ResultSummary> Results { get; set; } = new();
    public MissionDto? NextMission { get; set; }
}

public class ResultSummary
{
    public string Prompt { get; set; } = "";
    public string Domain { get; set; } = "";
    public int Stars { get; set; }
    public string Explanation { get; set; } = "";
    public string Media { get; set; } = "";
}

public class OfferDto
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public double ThresholdPercent { get; set; }
    public string Value { get; set; } = "";
}

public class VoucherDto
{
    public string Code { get; set; } = "";
    public string QrDataUrl { get; set; } = "";
    public string OfferId { get; set; } = "";
    public string Value { get; set; } = "";
    public DateTime? ExpiresAt { get; set; }
}

// ─── Labyrinthe ────────────────────────────────────────────────────────────

public class MazeInfo
{
    public int Size { get; set; }
    public bool[,] HorizontalWalls { get; set; } = new bool[0, 0];
    public bool[,] VerticalWalls { get; set; } = new bool[0, 0];
    public List<int> MissionCells { get; set; } = new();
    public int GoalCell { get; set; }
    public int StartCell { get; set; } = 0;
    public List<int> SolutionPath { get; set; } = new();
}


// ─── Espace Parent ─────────────────────────────────────────────────────────
public class ParentAccount
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Email { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public List<ParentChild> Children { get; set; } = new();
}

public class ParentChild
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Pseudo { get; set; } = "";
    public int Age { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public List<ParentGameRecord> Games { get; set; } = new();
}

public class ParentGameRecord
{
    public string SessionId { get; set; } = "";
    public DateTime PlayedAt { get; set; } = DateTime.UtcNow;
    public int Score { get; set; }
    public int MaxScore { get; set; }
    public double Percent { get; set; }
    public int DurationMinutes { get; set; }
    public Dictionary<string, int> DomainStars { get; set; } = new();
}

public class ParentDashboardViewModel
{
    public string Email { get; set; } = "";
    public List<ParentChildDashboard> Children { get; set; } = new();
}

public class ParentChildDashboard
{
    public string Id { get; set; } = "";
    public string Pseudo { get; set; } = "";
    public int Age { get; set; }
    public int Games { get; set; }
    public int TotalStars { get; set; }
    public double AveragePercent { get; set; }
    public DateTime? LastPlayed { get; set; }
    public Dictionary<string, int> DomainStars { get; set; } = new();
    public List<ParentGameRecord> RecentGames { get; set; } = new();
}
