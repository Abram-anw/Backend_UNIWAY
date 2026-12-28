using UniWay.Application.Features.Authentication.Interfaces;
using Microsoft.AspNetCore.Identity;

namespace UniWay.Infrastructure.Identity;

/// <summary>
/// Uses ASP.NET Core's PasswordHasher (PBKDF2 with per-password salt).
/// The same implementation is used by login verification and by the development seeder,
/// so hashes are always compatible. Passwords are never logged.
/// </summary>
public sealed class PasswordHashService : IPasswordHashService
{
    private readonly PasswordHasher<object> _hasher = new();

    public string HashPassword(string password) => _hasher.HashPassword(null!, password);

    public bool VerifyPassword(string passwordHash, string providedPassword)
    {
        var result = _hasher.VerifyHashedPassword(null!, passwordHash, providedPassword);
        return result is PasswordVerificationResult.Success
            or PasswordVerificationResult.SuccessRehashNeeded;
    }
}
