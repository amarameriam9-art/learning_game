using MazeMindKids.Models;
namespace MazeMindKids.Services;

public interface IGameService
{
    List<Domain> GetDomains();
    List<OnboardingQuestion> GetOnboardingQuestions(int age, string language);
    List<Offer> GetActiveOffers();

    StartGameResponse StartGame(StartGameRequest request);
    MissionDto? GetCurrentMission(string sessionId);
    AnswerResponse Answer(string sessionId, string answer);
    AnswerResponse CompleteMaze(string sessionId);
    string GetHint(string sessionId);
    GameSession? GetSession(string sessionId);
    VoucherDto? GenerateVoucher(string sessionId);

    // Labyrinthe
    object GetMazeData(string sessionId);
}
