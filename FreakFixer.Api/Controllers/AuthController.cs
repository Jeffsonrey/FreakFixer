using System.ComponentModel.DataAnnotations;
using FreakFixer.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FreakFixer.Api.Controllers;

public sealed record RegisterRequest([Required, EmailAddress, StringLength(256)] string Email, [Required, StringLength(100, MinimumLength = 8)] string Password);
public sealed record SignInRequest([Required, EmailAddress] string Email, [Required] string Password);
public sealed record ExternalSignInRequest([Required] string Provider, [Required] string ProviderKey, [Required, EmailAddress] string Email);

// Accounts live in the API. Only the website may call these endpoints: it proves who it is with a
// token in the "Service" role, signed with the shared key. The API answers with the account's id,
// email and roles, and the website keeps them in its sign-in cookie.
[ApiController]
[Route("api/auth")]
[Authorize(Roles = ServiceRole)]
public sealed class AuthController(IAccountService accounts) : ControllerBase
{
    public const string ServiceRole = "Service";

    // 200 with the account, or 400 with Identity's reasons (email taken, weak password...).
    [HttpPost("register")]
    public async Task<IActionResult> Register(RegisterRequest request)
    {
        var result = await accounts.RegisterAsync(request.Email, request.Password);
        return result.Account is null ? BadRequest(new { message = result.Error }) : Ok(result.Account);
    }

    // 200 with the account, 401 for a wrong email or password, 423 when locked out.
    [HttpPost("login")]
    public async Task<IActionResult> Login(SignInRequest request)
    {
        var result = await accounts.SignInAsync(request.Email, request.Password);
        if (result.Account is not null) return Ok(result.Account);
        return StatusCode(result.LockedOut ? StatusCodes.Status423Locked : StatusCodes.Status401Unauthorized, new { message = result.Error });
    }

    [HttpPost("external")]
    public async Task<IActionResult> External(ExternalSignInRequest request)
    {
        if (request.Provider is not ("Google" or "Facebook")) return BadRequest(new { message = "Unsupported sign-in provider." });
        var result = await accounts.ExternalSignInAsync(request.Provider, request.ProviderKey, request.Email);
        if (result.Account is not null) return Ok(result.Account);
        return StatusCode(result.LockedOut ? StatusCodes.Status423Locked : StatusCodes.Status400BadRequest, new { message = result.Error });
    }
}
