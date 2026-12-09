using Microsoft.AspNetCore.Identity;

namespace FreakFixer.Api.Models;

// A sign-in account (ASP.NET Identity). Members, admins and doctors are told apart by roles.
public sealed class ApplicationUser : IdentityUser;
