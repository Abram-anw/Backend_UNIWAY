using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using UniWay.Application.Features.Admissions.Applications.Interfaces;

namespace UniWay.Infrastructure.FileStorage;

/// <summary>
/// Stores Admission Nomination Card documents outside wwwroot under
/// &lt;ContentRoot&gt;/uploads/admissions/nomination-cards/ using unique server-generated GUID filenames.
/// </summary>
public sealed class LocalAdmissionDocumentFileStorage : IAdmissionDocumentFileStorage
{
    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".pdf",
        ".jpg",
        ".jpeg",
        ".png"
    };

    private readonly string _normalizedRelativeDir;
    private readonly string _baseDirectoryFullPath;
    private readonly string _baseDirectoryWithSeparator;

    public long MaxFileSizeBytes { get; }

    public LocalAdmissionDocumentFileStorage(
        IHostEnvironment environment,
        IOptions<AdmissionDocumentStorageOptions> options)
    {
        var opts = options.Value;
        if (opts.MaxFileSizeBytes <= 0)
        {
            throw new InvalidOperationException("FileStorage:AdmissionDocuments:MaxFileSizeBytes must be greater than zero.");
        }

        MaxFileSizeBytes = opts.MaxFileSizeBytes;

        var rawRelative = (opts.RelativeDirectory ?? string.Empty).Trim().Replace('\\', '/').Trim('/');
        if (string.IsNullOrWhiteSpace(rawRelative) ||
            rawRelative.Contains("..", StringComparison.Ordinal) ||
            Path.IsPathRooted(rawRelative))
        {
            throw new InvalidOperationException("FileStorage:AdmissionDocuments:RelativeDirectory must be a safe relative path.");
        }

        _normalizedRelativeDir = rawRelative;
        var rootPath = Path.GetFullPath(string.IsNullOrWhiteSpace(opts.RootPath)
            ? environment.ContentRootPath
            : opts.RootPath);

        _baseDirectoryFullPath = Path.GetFullPath(
            Path.Combine(rootPath, _normalizedRelativeDir.Replace('/', Path.DirectorySeparatorChar)));

        _baseDirectoryWithSeparator = _baseDirectoryFullPath.EndsWith(Path.DirectorySeparatorChar)
            ? _baseDirectoryFullPath
            : _baseDirectoryFullPath + Path.DirectorySeparatorChar;
    }

    public async Task<string> SaveDocumentAsync(
        Stream content,
        string normalizedExtension,
        CancellationToken cancellationToken = default)
    {
        var ext = (normalizedExtension ?? string.Empty).Trim().ToLowerInvariant();
        if (!AllowedExtensions.Contains(ext))
        {
            throw new InvalidOperationException($"Unsupported admission document extension '{ext}'.");
        }

        Directory.CreateDirectory(_baseDirectoryFullPath);

        var fileName = $"{Guid.NewGuid():N}{ext}";
        var fullPath = Path.GetFullPath(Path.Combine(_baseDirectoryFullPath, fileName));

        if (!fullPath.StartsWith(_baseDirectoryWithSeparator, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Resolved upload path escaped the configured storage directory.");
        }

        await using (var fileStream = new FileStream(
            fullPath,
            FileMode.CreateNew,
            FileAccess.Write,
            FileShare.None,
            bufferSize: 81920,
            useAsync: true))
        {
            await content.CopyToAsync(fileStream, cancellationToken);
            await fileStream.FlushAsync(cancellationToken);
        }

        return $"{_normalizedRelativeDir}/{fileName}";
    }

    public Task<Stream?> OpenReadAsync(string relativePath, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!TryResolveSafeFullPath(relativePath, out var fullPath) || !File.Exists(fullPath))
        {
            return Task.FromResult<Stream?>(null);
        }

        Stream stream = new FileStream(
            fullPath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 81920,
            useAsync: true);

        return Task.FromResult<Stream?>(stream);
    }

    public Task DeleteIfExistsAsync(string relativePath, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (TryResolveSafeFullPath(relativePath, out var fullPath) && File.Exists(fullPath))
        {
            File.Delete(fullPath);
        }

        return Task.CompletedTask;
    }

    public bool IsValidRelativePath(string? relativePath)
        => TryResolveSafeFullPath(relativePath, out _);

    public string GetContentType(string relativePath) => Path.GetExtension(relativePath).ToLowerInvariant() switch
    {
        ".pdf" => "application/pdf",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".png" => "image/png",
        _ => "application/octet-stream"
    };

    private bool TryResolveSafeFullPath(string? relativePath, out string fullPath)
    {
        fullPath = string.Empty;

        if (string.IsNullOrWhiteSpace(relativePath))
        {
            return false;
        }

        var trimmed = relativePath.Trim();
        if (trimmed.Contains('\0') ||
            trimmed.Contains(':') ||
            trimmed.StartsWith('/') ||
            trimmed.StartsWith('\\') ||
            Path.IsPathRooted(trimmed))
        {
            return false;
        }

        var normalized = trimmed.Replace('\\', '/');
        if (normalized.Contains("..", StringComparison.Ordinal))
        {
            return false;
        }

        var expectedPrefix = $"{_normalizedRelativeDir}/";
        if (!normalized.StartsWith(expectedPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var fileNameSegment = normalized[expectedPrefix.Length..];
        if (string.IsNullOrWhiteSpace(fileNameSegment) ||
            fileNameSegment.Contains('/') ||
            fileNameSegment.Contains('\\') ||
            !AllowedExtensions.Contains(Path.GetExtension(fileNameSegment)))
        {
            return false;
        }

        var candidate = Path.GetFullPath(Path.Combine(_baseDirectoryFullPath, fileNameSegment));
        if (!candidate.StartsWith(_baseDirectoryWithSeparator, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        fullPath = candidate;
        return true;
    }
}
