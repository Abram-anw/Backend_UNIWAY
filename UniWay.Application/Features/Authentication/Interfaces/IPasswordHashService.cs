namespace UniWay.Application.Features.Authentication.Interfaces;

/// <summary>
/// Password hashing abstraction. Implemented with ASP.NET Core's PasswordHasher
/// so account creation and login verification use the identical algorithm.
/// </summary>
public interface IPasswordHashService
{
    string HashPassword(string password);

    bool VerifyPassword(string passwordHash, string providedPassword);
}
