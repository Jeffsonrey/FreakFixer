using FreakFixer.Api.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FreakFixer.Api.Controllers;

public sealed record DataProtectionKeyDto(string? FriendlyName, string Xml);

// The website signs its sign-in cookies and form tokens with keys it keeps here, through the API,
// so a restart or redeploy doesn't sign everyone out. Only the website (Service role) can call this.
[ApiController]
[Route("api/internal/data-protection-keys")]
[Authorize(Roles = AuthController.ServiceRole)]
public sealed class DataProtectionKeysController(AccountDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct) =>
        Ok(await db.DataProtectionKeys.AsNoTracking().OrderBy(x => x.Id).Select(x => new DataProtectionKeyDto(x.FriendlyName, x.Xml!)).ToListAsync(ct));

    [HttpPost]
    public async Task<IActionResult> Store(DataProtectionKeyDto key, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(key.Xml)) return BadRequest(new { message = "Key XML is required." });
        db.DataProtectionKeys.Add(new DataProtectionKey { FriendlyName = key.FriendlyName, Xml = key.Xml });
        await db.SaveChangesAsync(ct);
        return NoContent();
    }
}
