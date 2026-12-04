using System.Text;
using System.Text.Json;
using MazeMindKids.Models;
using Microsoft.AspNetCore.Identity;

namespace MazeMindKids.Services;

/// <summary>Stockage privé des comptes parents et des rapports de jeu, dans Data/parent-accounts.json.</summary>
public sealed class ParentAccountStore
{
    private readonly object _gate = new();
    private readonly string _path;
    private readonly PasswordHasher<ParentAccount> _hasher = new();
    private readonly JsonSerializerOptions _json = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };
    private List<ParentAccount> _accounts;

    public ParentAccountStore(IWebHostEnvironment env)
    {
        var dir = Path.Combine(env.ContentRootPath, "Data");
        Directory.CreateDirectory(dir);
        _path = Path.Combine(dir, "parent-accounts.json");
        _accounts = Read();
    }

    public (bool Ok, string Message, ParentAccount? Account) Register(string email, string password)
    {
        email = NormalizeEmail(email);
        if (email.Length > 254 || !System.Net.Mail.MailAddress.TryCreate(email, out var parsed) || parsed.Address != email)
            return (false, "Adresse email invalide.", null);
        if (password.Length < 10 || password.Length > 200)
            return (false, "Le mot de passe doit contenir au moins 10 caractères.", null);
        lock (_gate)
        {
            if (_accounts.Any(a => a.Email.Equals(email, StringComparison.OrdinalIgnoreCase)))
                return (false, "Cette adresse email possède déjà un compte.", null);
            var account = new ParentAccount { Email = email };
            account.PasswordHash = _hasher.HashPassword(account, password);
            _accounts.Add(account);
            Save();
            return (true, "Compte créé.", account);
        }
    }

    public ParentAccount? Verify(string email, string password)
    {
        email = NormalizeEmail(email);
        lock (_gate)
        {
            var account = _accounts.FirstOrDefault(a => a.Email.Equals(email, StringComparison.OrdinalIgnoreCase));
            if (account == null) return null;
            var result = _hasher.VerifyHashedPassword(account, account.PasswordHash, password ?? "");
            return result == PasswordVerificationResult.Failed ? null : account;
        }
    }

    public ParentAccount? Get(string id)
    {
        lock (_gate) return _accounts.FirstOrDefault(a => a.Id == id);
    }

    public ParentChild? FindChild(string parentId, string pseudo, int age)
    {
        pseudo = (pseudo ?? "").Trim();
        lock (_gate)
        {
            var parent = _accounts.FirstOrDefault(a => a.Id == parentId);
            return parent?.Children.FirstOrDefault(c => c.Age == age && c.Pseudo.Equals(pseudo, StringComparison.OrdinalIgnoreCase));
        }
    }

    public (bool Ok, string Message) AddChild(string parentId, string pseudo, int age)
    {
        pseudo = (pseudo ?? "").Trim();
        if (pseudo.Length < 2 || pseudo.Length > 40) return (false, "Le pseudo doit contenir entre 2 et 40 caractères.");
        if (age is < 6 or > 14) return (false, "L'âge doit être compris entre 6 et 14 ans.");
        lock (_gate)
        {
            var parent = _accounts.FirstOrDefault(a => a.Id == parentId);
            if (parent == null) return (false, "Compte parent introuvable.");
            if (parent.Children.Any(c => c.Pseudo.Equals(pseudo, StringComparison.OrdinalIgnoreCase)))
                return (false, "Ce pseudo est déjà utilisé dans votre famille. Choisissez un autre pseudo.");
            parent.Children.Add(new ParentChild { Pseudo = pseudo, Age = age });
            Save();
            return (true, "Profil enfant ajouté. L'enfant devra choisir exactement ce pseudo dans le jeu.");
        }
    }

    public bool RemoveChild(string parentId, string childId)
    {
        lock (_gate)
        {
            var parent = _accounts.FirstOrDefault(a => a.Id == parentId);
            var child = parent?.Children.FirstOrDefault(c => c.Id == childId);
            if (child == null) return false;
            parent!.Children.Remove(child);
            Save();
            return true;
        }
    }

    public bool SaveGame(GameSession? session)
    {
        if (session?.ParentId == null || session.ParentChildId == null) return false;
        lock (_gate)
        {
            var parent = _accounts.FirstOrDefault(a => a.Id == session.ParentId);
            var child = parent?.Children.FirstOrDefault(c => c.Id == session.ParentChildId);
            if (child == null || child.Games.Any(g => g.SessionId == session.Id)) return false;
            var domainStars = session.Results
                .GroupBy(r => r.Mission.Domain)
                .ToDictionary(g => g.Key, g => g.Sum(r => r.Stars));
            child.Games.Add(new ParentGameRecord
            {
                SessionId = session.Id,
                PlayedAt = DateTime.UtcNow,
                Score = session.Score,
                MaxScore = session.MaxScore,
                Percent = Math.Round(session.ScorePercent, 1),
                DurationMinutes = Math.Max(1, (int)Math.Ceiling((DateTime.UtcNow - session.CreatedAt).TotalMinutes)),
                DomainStars = domainStars
            });
            if (child.Games.Count > 300) child.Games = child.Games.OrderByDescending(g => g.PlayedAt).Take(300).ToList();
            Save();
            return true;
        }
    }

    public ParentDashboardViewModel BuildDashboard(string parentId)
    {
        lock (_gate)
        {
            var parent = _accounts.FirstOrDefault(a => a.Id == parentId);
            if (parent == null) return new ParentDashboardViewModel();
            return new ParentDashboardViewModel
            {
                Email = parent.Email,
                Children = parent.Children.Select(c => new ParentChildDashboard
                {
                    Id = c.Id,
                    Pseudo = c.Pseudo,
                    Age = c.Age,
                    Games = c.Games.Count,
                    TotalStars = c.Games.Sum(g => g.DomainStars.Values.Sum()),
                    AveragePercent = c.Games.Count == 0 ? 0 : Math.Round(c.Games.Average(g => g.Percent), 1),
                    LastPlayed = c.Games.OrderByDescending(g => g.PlayedAt).Select(g => (DateTime?)g.PlayedAt).FirstOrDefault(),
                    DomainStars = c.Games.SelectMany(g => g.DomainStars).GroupBy(x => x.Key).ToDictionary(g => g.Key, g => g.Sum(x => x.Value)),
                    RecentGames = c.Games.OrderByDescending(g => g.PlayedAt).Take(8).ToList()
                }).ToList()
            };
        }
    }

    private List<ParentAccount> Read()
    {
        try { return File.Exists(_path) ? JsonSerializer.Deserialize<List<ParentAccount>>(File.ReadAllText(_path), _json) ?? new() : new(); }
        catch { return new(); }
    }

    private void Save()
    {
        var tmp = _path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(_accounts, _json), new UTF8Encoding(false));
        if (File.Exists(_path)) File.Copy(_path, _path + ".bak", true);
        File.Move(tmp, _path, true);
    }

    private static string NormalizeEmail(string? email) => (email ?? "").Trim().ToLowerInvariant();
}
