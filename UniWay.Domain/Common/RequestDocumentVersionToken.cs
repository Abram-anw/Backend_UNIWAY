using System.Security.Cryptography;
using System.Text;

namespace UniWay.Domain.Common;

/// <summary>
/// Derives and validates deterministic, opaque SHA-256 version tokens from a request document's
/// stored relative FileURL without exposing the FileURL or physical path.
/// Because every upload/replacement assigns a unique GUID filename, the token changes on every
/// replacement even when two replacements occur within the same second.
/// </summary>
public static class RequestDocumentVersionToken
{
    private const string DomainPrefix = "uniway:reqdoc:v1:";
    public const int ExpectedHexLength = 64;

    public static string? Compute(string? relativeFileUrl)
    {
        if (string.IsNullOrWhiteSpace(relativeFileUrl))
        {
            return null;
        }

        var canonical = relativeFileUrl.Trim().Replace('\\', '/');
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{DomainPrefix}{canonical}"));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    public static bool IsValidFormat(string? token)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return false;
        }

        var trimmed = token.Trim();
        if (trimmed.Length != ExpectedHexLength)
        {
            return false;
        }

        foreach (var ch in trimmed)
        {
            var isHex = (ch >= '0' && ch <= '9')
                        || (ch >= 'a' && ch <= 'f')
                        || (ch >= 'A' && ch <= 'F');
            if (!isHex)
            {
                return false;
            }
        }

        return true;
    }

    public static bool EqualsConstantTime(string? currentToken, string? submittedToken)
    {
        if (string.IsNullOrWhiteSpace(currentToken) || !IsValidFormat(submittedToken))
        {
            return false;
        }

        var left = Encoding.ASCII.GetBytes(currentToken.Trim().ToLowerInvariant());
        var right = Encoding.ASCII.GetBytes(submittedToken!.Trim().ToLowerInvariant());
        return left.Length == right.Length && CryptographicOperations.FixedTimeEquals(left, right);
    }
}
