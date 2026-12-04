using System.Collections.Concurrent;
using System.Security.Claims;
using MazeMindKids.Services;
using MazeMindKids.Models;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MazeMindKids.Controllers;

public class ParentController : Controller
{
    private readonly ParentAccountStore _store;
    private readonly ILogger<ParentController> _log;
    private static readonly ConcurrentDictionary<string, (int Count, DateTime Since)> Attempts = new();

    public ParentController(ParentAccountStore store, ILogger<ParentController> log) { _store = store; _log = log; }

    [HttpGet("/Parent")]
    public IActionResult Index(string? error = null, string? message = null)
    {
        ViewBag.Error = error;
        ViewBag.Message = message;
        var id = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (id == null) return View("Index");
        return View("Index", _store.BuildDashboard(id));
    }

    [AllowAnonymous, HttpPost("/Parent/Register"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Register(string email, string password, string confirmPassword)
    {
        if (password != confirmPassword) return Redirect("/Parent?error=" + Uri.EscapeDataString("Les deux mots de passe ne correspondent pas."));
        var result = _store.Register(email, password);
        if (!result.Ok) return Redirect("/Parent?error=" + Uri.EscapeDataString(result.Message));
        await SignIn(result.Account!);
        _log.LogInformation("Compte parent créé : {Email}", result.Account!.Email);
        return Redirect("/Parent?message=" + Uri.EscapeDataString("Votre compte parent est créé."));
    }

    [AllowAnonymous, HttpPost("/Parent/Login"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(string email, string password)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "?";
        var attempt = Attempts.GetOrAdd(ip, _ => (0, DateTime.UtcNow));
        if (DateTime.UtcNow - attempt.Since > TimeSpan.FromMinutes(15)) attempt = (0, DateTime.UtcNow);
        if (attempt.Count >= 8) return Redirect("/Parent?error=" + Uri.EscapeDataString("Trop de tentatives. Réessayez dans 15 minutes."));
        var account = _store.Verify(email, password);
        if (account == null)
        {
            Attempts[ip] = (attempt.Count + 1, attempt.Since);
            return Redirect("/Parent?error=" + Uri.EscapeDataString("Email ou mot de passe incorrect."));
        }
        Attempts.TryRemove(ip, out _);
        await SignIn(account);
        return Redirect("/Parent");
    }

    [Authorize, HttpPost("/Parent/Logout"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return Redirect("/Parent");
    }

    [Authorize, HttpPost("/Parent/Children/Add"), ValidateAntiForgeryToken]
    public IActionResult AddChild(string pseudo, int age)
    {
        var id = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        var result = _store.AddChild(id, pseudo, age);
        return Redirect("/Parent?" + (result.Ok ? "message=" : "error=") + Uri.EscapeDataString(result.Message));
    }

    [Authorize, HttpPost("/Parent/Children/Delete"), ValidateAntiForgeryToken]
    public IActionResult DeleteChild(string childId)
    {
        var id = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        var ok = _store.RemoveChild(id, childId);
        return Redirect("/Parent?" + (ok ? "message=" : "error=") + Uri.EscapeDataString(ok ? "Profil enfant supprimé." : "Profil introuvable."));
    }

    private async Task SignIn(ParentAccount account)
    {
        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, account.Id),
            new Claim(ClaimTypes.Name, account.Email),
            new Claim(ClaimTypes.Email, account.Email),
            new Claim(ClaimTypes.Role, "Parent")
        };
        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(identity), new AuthenticationProperties
            {
                IsPersistent = true,
                AllowRefresh = true,
                ExpiresUtc = DateTimeOffset.UtcNow.AddDays(14)
            });
    }
}
