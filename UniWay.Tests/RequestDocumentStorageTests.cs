using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using UniWay.Application.Common.Interfaces;
using UniWay.Application.Common.Models;
using UniWay.Application.Features.StudentAffairs.Documents;
using UniWay.Application.Features.StudentAffairs.Documents.DTOs;
using UniWay.Application.Features.StudentAffairs.Documents.Interfaces;
using UniWay.Application.Features.StudentAffairs.Documents.Services;
using UniWay.Domain.Common;
using UniWay.Domain.Enums;
using UniWay.Infrastructure.FileStorage;
using Xunit;

namespace UniWay.Tests;

/// <summary>
/// Isolated Filesystem Integration Tests (LocalRequestDocumentFileStorage against a temp directory)
/// and Unit Tests (RequestDocumentService cleanup, rollback, and streaming byte-limit behavior).
/// Never touches the real workspace uploads/ directory or SQL Server.
/// </summary>
public sealed class RequestDocumentStorageTests : IDisposable
{
    private static readonly byte[] MinimalValidPdfBytes =
        "%PDF-1.4\n1 0 obj\n<< /Type /Catalog >>\nendobj\ntrailer\n<< /Root 1 0 R >>\n%%EOF\n"u8.ToArray();

    private static readonly byte[] MinimalValidPngBytes =
    [
        0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
        0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52
    ];

    private static readonly byte[] MinimalValidJpegBytes =
    [
        0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0x00, 0x01
    ];

    private readonly string _tempRoot = Path.Combine(
        Path.GetTempPath(),
        $"uniway-reqdoc-storage-{Guid.NewGuid():N}");

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempRoot))
            {
                Directory.Delete(_tempRoot, recursive: true);
            }
        }
        catch
        {
            // Best-effort temp cleanup.
        }
    }

    [Theory]
    [InlineData(".pdf", "application/pdf")]
    [InlineData(".jpg", "image/jpeg")]
    [InlineData(".jpeg", "image/jpeg")]
    [InlineData(".png", "image/png")]
    public async Task LocalStorage_SaveReadDelete_WorksForAllAllowedExtensions(string ext, string expectedMime)
    {
        var storage = CreateStorage();
        var payload = ext switch
        {
            ".pdf" => MinimalValidPdfBytes,
            ".png" => MinimalValidPngBytes,
            _ => MinimalValidJpegBytes
        };

        await using var input = new MemoryStream(payload);
        var relativePath = await storage.SaveDocumentAsync(input, ext);

        Assert.StartsWith("uploads/requests/", relativePath, StringComparison.Ordinal);
        Assert.EndsWith(ext, relativePath, StringComparison.Ordinal);
        Assert.True(storage.IsValidRelativePath(relativePath));
        Assert.Equal(expectedMime, storage.GetContentType(relativePath));

        await using (var readStream = await storage.OpenReadAsync(relativePath))
        {
            Assert.NotNull(readStream);
            using var copy = new MemoryStream();
            await readStream!.CopyToAsync(copy);
            Assert.Equal(payload, copy.ToArray());
        }

        await storage.DeleteIfExistsAsync(relativePath);
        Assert.Null(await storage.OpenReadAsync(relativePath));
    }

    [Theory]
    [InlineData(".exe")]
    [InlineData(".html")]
    [InlineData(".txt")]
    [InlineData(".svg")]
    [InlineData("")]
    public async Task LocalStorage_SaveDocument_RejectsDisallowedExtensions(string badExt)
    {
        var storage = CreateStorage();
        await using var input = new MemoryStream(MinimalValidPdfBytes);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            storage.SaveDocumentAsync(input, badExt));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("../appsettings.json")]
    [InlineData("uploads/requests/../secret.pdf")]
    [InlineData("uploads/requests/sub/file.pdf")]
    [InlineData("uploads/academic-records/abc.pdf")]
    [InlineData("/uploads/requests/abc.pdf")]
    [InlineData("\\uploads\\requests\\abc.pdf")]
    [InlineData("C:\\uploads\\requests\\abc.pdf")]
    [InlineData("uploads/requests/abc.exe")]
    [InlineData("uploads/requests/abc\0.pdf")]
    public async Task LocalStorage_RejectsPathTraversalAndUnsafeStoredPaths(string? unsafePath)
    {
        var storage = CreateStorage();

        Assert.False(storage.IsValidRelativePath(unsafePath));
        Assert.Null(await storage.OpenReadAsync(unsafePath ?? string.Empty));
        await storage.DeleteIfExistsAsync(unsafePath ?? string.Empty);
    }

    [Fact]
    public void LocalStorage_InvalidOptions_ThrowsInvalidOperationException()
    {
        var env = new StubHostEnvironment(_tempRoot);

        Assert.Throws<InvalidOperationException>(() => new LocalRequestDocumentFileStorage(
            env,
            Options.Create(new RequestDocumentStorageOptions { MaxFileSizeBytes = 0 })));

        Assert.Throws<InvalidOperationException>(() => new LocalRequestDocumentFileStorage(
            env,
            Options.Create(new RequestDocumentStorageOptions { MaxDocumentsPerRequest = 0 })));

        Assert.Throws<InvalidOperationException>(() => new LocalRequestDocumentFileStorage(
            env,
            Options.Create(new RequestDocumentStorageOptions { RelativeDirectory = "../outside" })));
    }

    [Fact]
    public async Task UploadForStudent_WhenDbPersistenceThrows_DeletesOrphanFileAndRethrows()
    {
        var storage = CreateStorage();
        var repo = new FakeRequestDocumentRepository
        {
            ThrowOnCreate = true
        };
        var service = CreateService(storage, repo);

        await using var stream = new MemoryStream(MinimalValidPdfBytes);
        var input = new RequestDocumentUploadInput("scan.pdf", "application/pdf", MinimalValidPdfBytes.Length, stream);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.UploadForStudentAsync("stu-1", "req-1", input));

        var uploadDir = Path.Combine(_tempRoot, "uploads", "requests");
        var remainingFiles = Directory.Exists(uploadDir)
            ? Directory.GetFiles(uploadDir, "*", SearchOption.AllDirectories)
            : Array.Empty<string>();
        Assert.Empty(remainingFiles);
    }

    [Fact]
    public async Task UploadForStudent_WhenConcurrentLimitHitOnCreate_DeletesOrphanFileAndReturnsConflict()
    {
        var storage = CreateStorage();
        var repo = new FakeRequestDocumentRepository
        {
            CreateOutcome = RequestDocumentCreateStatus.DocumentLimitReached
        };
        var service = CreateService(storage, repo);

        await using var stream = new MemoryStream(MinimalValidPdfBytes);
        var input = new RequestDocumentUploadInput("scan.pdf", "application/pdf", MinimalValidPdfBytes.Length, stream);

        var result = await service.UploadForStudentAsync("stu-1", "req-1", input);

        Assert.False(result.Succeeded);
        Assert.Equal(RequestDocumentErrorCodes.DocumentLimitReached, result.ErrorCode);

        var uploadDir = Path.Combine(_tempRoot, "uploads", "requests");
        var remainingFiles = Directory.Exists(uploadDir)
            ? Directory.GetFiles(uploadDir, "*", SearchOption.AllDirectories)
            : Array.Empty<string>();
        Assert.Empty(remainingFiles);
    }

    [Fact]
    public async Task ReplaceForStudent_WhenDbPersistenceThrows_DeletesNewFileAndPreservesOldFile()
    {
        var storage = CreateStorage();
        await using var oldStream = new MemoryStream(MinimalValidPdfBytes);
        var existingRelativePath = await storage.SaveDocumentAsync(oldStream, ".pdf");

        var repo = new FakeRequestDocumentRepository
        {
            ExistingFileUrl = existingRelativePath,
            ThrowOnReplace = true
        };
        var service = CreateService(storage, repo);

        await using var newStream = new MemoryStream(MinimalValidPngBytes);
        var input = new RequestDocumentUploadInput("new.png", "image/png", MinimalValidPngBytes.Length, newStream);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.ReplaceForStudentAsync("stu-1", "req-1", "doc-1", input));

        // Old file must still exist; newly written file must be cleaned up.
        await using var stillThere = await storage.OpenReadAsync(existingRelativePath);
        Assert.NotNull(stillThere);

        var uploadDir = Path.Combine(_tempRoot, "uploads", "requests");
        var files = Directory.GetFiles(uploadDir, "*", SearchOption.AllDirectories);
        Assert.Single(files);
    }

    [Fact]
    public async Task ReplaceForStudent_WhenOldPathStillReferencedElsewhere_DoesNotDeleteOldFile()
    {
        var storage = CreateStorage();
        await using var oldStream = new MemoryStream(MinimalValidPdfBytes);
        var existingRelativePath = await storage.SaveDocumentAsync(oldStream, ".pdf");

        var repo = new FakeRequestDocumentRepository
        {
            ExistingFileUrl = existingRelativePath,
            IsOldPathReferenced = true
        };
        var service = CreateService(storage, repo);

        await using var newStream = new MemoryStream(MinimalValidPngBytes);
        var input = new RequestDocumentUploadInput("new.png", "image/png", MinimalValidPngBytes.Length, newStream);

        var result = await service.ReplaceForStudentAsync("stu-1", "req-1", "doc-1", input);
        Assert.True(result.Succeeded);
        Assert.True(result.Value!.ReplacedPrevious);

        // Both old (still referenced) and new files exist.
        await using var oldRead = await storage.OpenReadAsync(existingRelativePath);
        Assert.NotNull(oldRead);
        Assert.Equal(2, Directory.GetFiles(Path.Combine(_tempRoot, "uploads", "requests")).Length);
    }

    [Fact]
    public async Task UploadForStudent_WhenDeclaredLengthIsSmallButStreamExceedsLimit_ReturnsFileTooLargeWithoutWritingDisk()
    {
        var storage = CreateStorage(maxBytes: 128);
        var repo = new FakeRequestDocumentRepository();
        var service = CreateService(storage, repo);

        var oversizedPayload = new byte[512];
        Array.Copy(MinimalValidPdfBytes, oversizedPayload, MinimalValidPdfBytes.Length);
        await using var stream = new MemoryStream(oversizedPayload);

        // Claim length = 64 even though stream actually yields 512 bytes.
        var input = new RequestDocumentUploadInput("spoofed.pdf", "application/pdf", Length: 64, stream);
        var result = await service.UploadForStudentAsync("stu-1", "req-1", input);

        Assert.False(result.Succeeded);
        Assert.Equal(RequestDocumentErrorCodes.FileTooLarge, result.ErrorCode);

        var uploadDir = Path.Combine(_tempRoot, "uploads", "requests");
        var files = Directory.Exists(uploadDir)
            ? Directory.GetFiles(uploadDir, "*", SearchOption.AllDirectories)
            : Array.Empty<string>();
        Assert.Empty(files);
    }

    [Fact]
    public void VersionToken_IsDeterministicOpaqueSha256AndChangesAcrossReplacements()
    {
        var path1 = "uploads/requests/11111111111111111111111111111111.pdf";
        var path2 = "uploads/requests/22222222222222222222222222222222.pdf";

        var t1a = RequestDocumentVersionToken.Compute(path1);
        var t1b = RequestDocumentVersionToken.Compute(path1);
        var t2 = RequestDocumentVersionToken.Compute(path2);

        Assert.NotNull(t1a);
        Assert.Equal(t1a, t1b);
        Assert.NotEqual(t1a, t2);
        Assert.Equal(64, t1a!.Length);
        Assert.DoesNotContain("uploads", t1a, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("11111111", t1a, StringComparison.OrdinalIgnoreCase);

        Assert.True(RequestDocumentVersionToken.IsValidFormat(t1a));
        Assert.True(RequestDocumentVersionToken.IsValidFormat(t1a.ToUpperInvariant()));
        Assert.False(RequestDocumentVersionToken.IsValidFormat(null));
        Assert.False(RequestDocumentVersionToken.IsValidFormat(""));
        Assert.False(RequestDocumentVersionToken.IsValidFormat("short"));
        Assert.False(RequestDocumentVersionToken.IsValidFormat(new string('z', 64)));

        Assert.True(RequestDocumentVersionToken.EqualsConstantTime(t1a, t1a.ToUpperInvariant()));
        Assert.False(RequestDocumentVersionToken.EqualsConstantTime(t1a, t2));
        Assert.False(RequestDocumentVersionToken.EqualsConstantTime(t1a, "invalid"));
    }

    [Fact]
    public async Task UploadAndReplace_WhenLockTimesOutOrApprovedMidFlight_CleanUpNewFileAndPreserveOldFile()
    {
        var storage = CreateStorage();

        // 1. Lock timeout on Upload cleans up newly written file
        var timeoutRepo = new FakeRequestDocumentRepository
        {
            CreateOutcome = RequestDocumentCreateStatus.LockTimeout
        };
        var timeoutService = CreateService(storage, timeoutRepo);
        await using (var s1 = new MemoryStream(MinimalValidPdfBytes))
        {
            var res = await timeoutService.UploadForStudentAsync(
                "stu-1",
                "req-1",
                new RequestDocumentUploadInput("a.pdf", "application/pdf", MinimalValidPdfBytes.Length, s1));
            Assert.False(res.Succeeded);
            Assert.Equal(RequestDocumentErrorCodes.LockTimeout, res.ErrorCode);
        }

        var uploadDir = Path.Combine(_tempRoot, "uploads", "requests");
        Assert.Empty(Directory.Exists(uploadDir) ? Directory.GetFiles(uploadDir) : Array.Empty<string>());

        // 2. DocumentApproved mid-flight during Replace cleans up newly written file and preserves existing old file
        await using var oldStream = new MemoryStream(MinimalValidPdfBytes);
        var existingPath = await storage.SaveDocumentAsync(oldStream, ".pdf");

        var approvedRaceRepo = new FakeRequestDocumentRepository
        {
            ExistingFileUrl = existingPath,
            ReplaceOutcome = RequestDocumentReplaceStatus.DocumentAlreadyApproved
        };
        var approvedRaceService = CreateService(storage, approvedRaceRepo);
        await using (var s2 = new MemoryStream(MinimalValidPngBytes))
        {
            var res = await approvedRaceService.ReplaceForStudentAsync(
                "stu-1",
                "req-1",
                "doc-1",
                new RequestDocumentUploadInput("new.png", "image/png", MinimalValidPngBytes.Length, s2));
            Assert.False(res.Succeeded);
            Assert.Equal(RequestDocumentErrorCodes.DocumentAlreadyApproved, res.ErrorCode);
        }

        Assert.Single(Directory.GetFiles(uploadDir));
        await using var stillExists = await storage.OpenReadAsync(existingPath);
        Assert.NotNull(stillExists);
    }

    private LocalRequestDocumentFileStorage CreateStorage(long maxBytes = 10_485_760, int maxDocs = 5)
        => new(
            new StubHostEnvironment(_tempRoot),
            Options.Create(new RequestDocumentStorageOptions
            {
                RelativeDirectory = "uploads/requests",
                MaxFileSizeBytes = maxBytes,
                MaxDocumentsPerRequest = maxDocs,
                RootPath = _tempRoot
            }));

    private static RequestDocumentService CreateService(
        IRequestDocumentFileStorage storage,
        IRequestDocumentRepository repo)
        => new(
            new FakeStudentUserAccountRepository(),
            repo,
            storage,
            NullLogger<RequestDocumentService>.Instance);

    private sealed class StubHostEnvironment : IHostEnvironment
    {
        public StubHostEnvironment(string rootPath) => ContentRootPath = rootPath;
        public string EnvironmentName { get; set; } = Environments.Development;
        public string ApplicationName { get; set; } = "UniWay.Tests";
        public string ContentRootPath { get; set; }
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private sealed class FakeStudentUserAccountRepository : IUserAccountRepository
    {
        public Task<UserAccountInfo?> FindByLoginIdentifierAsync(string loginIdentifier, CancellationToken cancellationToken = default)
            => Task.FromResult<UserAccountInfo?>(null);

        public Task<UserAccountInfo?> FindByIdAsync(string userId, CancellationToken cancellationToken = default)
            => Task.FromResult<UserAccountInfo?>(new UserAccountInfo
            {
                UserId = userId,
                FullName = "Student One",
                Username = "stu_one",
                Email = "stu@uni.edu",
                PasswordHash = "hash",
                Role = UserRoles.Student,
                IsActive = true
            });
    }

    private sealed class FakeRequestDocumentRepository : IRequestDocumentRepository
    {
        public bool ThrowOnCreate { get; set; }
        public bool ThrowOnReplace { get; set; }
        public bool IsOldPathReferenced { get; set; }
        public string ExistingFileUrl { get; set; } = "uploads/requests/old.pdf";
        public RequestDocumentCreateStatus CreateOutcome { get; set; } = RequestDocumentCreateStatus.Succeeded;
        public RequestDocumentReplaceStatus ReplaceOutcome { get; set; } = RequestDocumentReplaceStatus.Succeeded;

        public Task<bool> FacultyStudentProfileExistsAsync(string studentUserId, CancellationToken cancellationToken = default)
            => Task.FromResult(true);

        public Task<bool> AffairsProfileExistsAsync(string affairsUserId, CancellationToken cancellationToken = default)
            => Task.FromResult(true);

        public Task<RequestDocumentUploadCheckResult> CheckStudentUploadEligibilityAsync(
            string studentUserId, string requestId, int maxDocumentsPerRequest, CancellationToken cancellationToken = default)
            => Task.FromResult(new RequestDocumentUploadCheckResult(RequestDocumentUploadCheckStatus.Allowed));

        public Task<RequestDocumentUploadCheckResult> CheckStudentReplaceEligibilityAsync(
            string studentUserId, string requestId, string documentId, CancellationToken cancellationToken = default)
            => Task.FromResult(new RequestDocumentUploadCheckResult(RequestDocumentUploadCheckStatus.Allowed));

        public Task<RequestDocumentCreateResult> CreateDocumentAtomicallyAsync(
            string studentUserId, string requestId, string documentId, string relativeFileUrl,
            DateTime uploadedAtUtc, int maxDocumentsPerRequest, CancellationToken cancellationToken = default)
        {
            if (ThrowOnCreate)
            {
                throw new InvalidOperationException("Simulated database write failure.");
            }

            if (CreateOutcome != RequestDocumentCreateStatus.Succeeded)
            {
                return Task.FromResult(new RequestDocumentCreateResult(CreateOutcome));
            }

            return Task.FromResult(new RequestDocumentCreateResult(
                RequestDocumentCreateStatus.Succeeded,
                new RequestDocumentRecord(documentId, requestId, relativeFileUrl, RequestConstants.DocumentStatusPending, uploadedAtUtc)));
        }

        public Task<RequestDocumentReplaceResult> ReplaceDocumentAtomicallyAsync(
            string studentUserId, string requestId, string documentId, string newRelativeFileUrl,
            DateTime uploadedAtUtc, CancellationToken cancellationToken = default)
        {
            if (ThrowOnReplace)
            {
                throw new InvalidOperationException("Simulated database replace failure.");
            }

            if (ReplaceOutcome != RequestDocumentReplaceStatus.Succeeded)
            {
                return Task.FromResult(new RequestDocumentReplaceResult(ReplaceOutcome));
            }

            return Task.FromResult(new RequestDocumentReplaceResult(
                RequestDocumentReplaceStatus.Succeeded,
                ExistingFileUrl,
                new RequestDocumentRecord(documentId, requestId, newRelativeFileUrl, RequestConstants.DocumentStatusPending, uploadedAtUtc)));
        }

        public Task<bool> IsFileUrlReferencedByAnyDocumentAsync(string relativeFileUrl, CancellationToken cancellationToken = default)
            => Task.FromResult(IsOldPathReferenced);

        public Task<RequestDocumentRecord?> FindStudentDocumentAsync(
            string studentUserId, string requestId, string documentId, CancellationToken cancellationToken = default)
            => Task.FromResult<RequestDocumentRecord?>(null);

        public Task<RequestDocumentAffairsLookupResult> FindAssignedAffairsDocumentAsync(
            string affairsUserId, string requestId, string documentId, CancellationToken cancellationToken = default)
            => Task.FromResult(new RequestDocumentAffairsLookupResult(RequestDocumentAffairsAccessStatus.DocumentNotFound));

        public Task<RequestDocumentReviewResult> ReviewAssignedAffairsDocumentAsync(
            string affairsUserId, string requestId, string documentId, string targetReviewStatus, string? expectedVersionToken, CancellationToken cancellationToken = default)
            => Task.FromResult(new RequestDocumentReviewResult(RequestDocumentReviewStatus.DocumentNotFound));
    }
}
