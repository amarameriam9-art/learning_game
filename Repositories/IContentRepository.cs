using MazeMindKids.Models;
namespace MazeMindKids.Repositories;

public interface IContentRepository
{
    List<Domain> GetDomains();
    List<Mission> GetMissions();          // missions jouables
    List<Mission> GetAllMissions();       // toutes (espace enseignant)
    Mission? UpdateReview(string id, string status, int gradeMin, int gradeMax, string? topic, string? note, string reviewer);
    List<OnboardingQuestion> GetOnboardingQuestions();
    List<Offer> GetOffers();
    int AddMissions(IEnumerable<Mission> items);   // ajoute des missions (brouillons générés par IA)
}
