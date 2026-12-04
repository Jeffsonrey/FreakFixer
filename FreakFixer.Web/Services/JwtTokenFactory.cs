using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace FreakFixer.Web.Services;

public sealed class JwtTokenFactory(IConfiguration configuration)
{
    public string Create(ClaimsPrincipal principal)
    {
        var keyText = configuration["Jwt:SigningKey"];
        if (string.IsNullOrWhiteSpace(keyText) || Encoding.UTF8.GetByteCount(keyText) < 32)
            throw new InvalidOperationException("Configure Jwt:SigningKey using User Secrets or environment variables (minimum 32 bytes).");
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, principal.FindFirstValue(ClaimTypes.NameIdentifier) ?? throw new InvalidOperationException("Signed-in user has no id.")),
            new(JwtRegisteredClaimNames.Email, principal.FindFirstValue(ClaimTypes.Email) ?? principal.Identity?.Name ?? ""),
            new(ClaimTypes.NameIdentifier, principal.FindFirstValue(ClaimTypes.NameIdentifier)!),
            new(ClaimTypes.Email, principal.FindFirstValue(ClaimTypes.Email) ?? principal.Identity?.Name ?? "")
        };
        claims.AddRange(principal.FindAll(ClaimTypes.Role).Select(role => new Claim(ClaimTypes.Role, role.Value)));
        var credentials = new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(keyText)), SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(configuration["Jwt:Issuer"], configuration["Jwt:Audience"], claims,
            expires: DateTime.UtcNow.AddMinutes(60), signingCredentials: credentials);
        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
