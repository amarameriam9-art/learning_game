using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using MazeMindKids.Services;

namespace MazeMindKids.Controllers;

/// <summary>Pack scolaire Premium : statut, essai gratuit (7 jours), activation par code, génération de codes (admin).</summary>
public class PremiumController : Controller
{
    private const string DeviceCookie = "abq_device";
    private static readonly ConcurrentDictionary<string, (int Count, DateTime Since)> Attempts = new();
    private readonly ISubscriptionService _subs;
    private readonly IConfiguration _cfg;

    public PremiumController(ISubscriptionService subs, IConfiguration cfg) { _subs = subs; _cfg = cfg; }

    /// <summary>Identifiant d'appareil anonyme (cookie HttpOnly, 2 ans). Aucune donnée personnelle.</summary>
    public static string DeviceId(HttpContext ctx)
    {
        if (ctx.Request.Cookies.TryGetValue(DeviceCookie, out var id) && id.Length == 32 && id.All(Uri.IsHexDigit)) return id;
        id = Guid.NewGuid().ToString("N");
        ctx.Response.Cookies.Append(DeviceCookie, id, new CookieOptions
        { HttpOnly = true, Secure = ctx.Request.IsHttps, SameSite = SameSiteMode.Lax, MaxAge = TimeSpan.FromDays(730) });
        return id;
    }

    private object Dto(PremiumStatus s) => new
    {
        status = s.Status, daysLeft = s.DaysLeft, endsAt = s.EndsAt, active = s.IsActive,
        trialDays = _cfg.GetValue<int?>("Premium:TrialDays") ?? 7,
        price = _cfg["Premium:PriceLabel"] ?? "",
        checkoutUrl = _cfg["Premium:CheckoutUrl"] ?? "",
        contact = _cfg["Premium:ContactInfo"] ?? ""
    };

    [HttpGet("/Premium/Status")]
    public IActionResult Status() => Json(Dto(_subs.GetStatus(DeviceId(HttpContext))));

    [HttpPost("/Premium/StartTrial")]
    public IActionResult StartTrial() => Json(Dto(_subs.StartTrial(DeviceId(HttpContext))));

    [HttpPost("/Premium/Redeem")]
    public IActionResult Redeem([FromBody] RedeemRequest req)
    {
        var id = DeviceId(HttpContext);
        var now = DateTime.UtcNow;
        var a = Attempts.AddOrUpdate(id, (1, now), (_, v) => now - v.Since > TimeSpan.FromMinutes(15) ? (1, now) : (v.Count + 1, v.Since));
        if (a.Count > 8) return StatusCode(429, new { ok = false, message = "tooMany" });
        var (ok, msg, st) = _subs.Redeem(id, req?.Code ?? "");
        return Json(new { ok, message = msg, premium = Dto(st) });
    }

    /// <summary>
    /// ADMIN : crée un code d'activation après réception d'un paiement.
    /// Exemple : POST /Premium/Generate?days=30   avec l'en-tête  X-Admin-Key: &lt;Premium:AdminKey&gt;
    /// </summary>
    [HttpPost("/Premium/Generate")]
    public IActionResult Generate(int days = 30)
    {
        var key = _cfg["Premium:AdminKey"] ?? "";
        var given = Request.Headers["X-Admin-Key"].ToString();
        if (key.Length < 12 || !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes(given)))
            return Unauthorized();
        return Json(new { code = _subs.GenerateCode(days), days });
    }
}

public class RedeemRequest { public string Code { get; set; } = ""; }
