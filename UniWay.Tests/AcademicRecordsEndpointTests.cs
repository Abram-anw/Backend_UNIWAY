using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using UniWay.Application.Features.Academic.AcademicRecords;
using UniWay.Application.Features.Academic.AcademicRecords.DTOs;
using UniWay.Application.Features.Authentication.Interfaces;
using UniWay.Domain.Enums;
using UniWay.Infrastructure.Persistence.Context;
using UniWay.Infrastructure.Persistence.Entities;
using Xunit;

namespace UniWay.Tests;

public sealed class AcademicRecordsEndpointTests
{
    private const string TestJwtSecret = "UniWay-Test-Only-Signing-Secret-Key-At-Least-32-Chars!";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private static readonly byte[] MinimalValidPdfBytes =
        "%PDF-1.4\n1 0 obj\n<< /Type /Catalog >>\nendobj\ntrailer\n<< /Root 1 0 R >>\n%%EOF\n"u8.ToArray();

    private static readonly byte[] UpdatedValidPdfBytes =
        "%PDF-1.7\n1 0 obj\n<< /Type /Catalog /Info (Updated) >>\nendobj\ntrailer\n<< /Root 1 0 R >>\n%%EOF\n"u8.ToArray();

    [Fact]
    public async Task Upload_ValidPdfByDoctorAdmin_SavesRelativePathAndFileAndAllowsAuthorizedDownloads()
    {
        await using var factory = new AcademicRecordTestWebApplicationFactory();
        var doctorAdminId = Guid.NewGuid().ToString();
        var affairsId = Guid.NewGuid().ToString();
        var adminId = Guid.NewGuid().ToString();
        var studentId = Guid.NewGuid().ToString();

        await factory.SeedAsync(db =>
        {
            db.Users.Add(CreateUser(doctorAdminId, "docadmin_up", UserRoles.DoctorAdmin));
            db.Users.Add(CreateUser(affairsId, "affairs_dl", UserRoles.Affairs));
            db.Users.Add(CreateUser(adminId, "admin_dl", UserRoles.Admin));
            SeedFacultyStudent(db, studentId, "stu_pdf_1", "STU-PDF-001");
        });

        using var docAdminClient = factory.CreateAuthenticatedClient(doctorAdminId, UserRoles.DoctorAdmin);
        using var uploadContent = CreateMultipartPdf(MinimalValidPdfBytes, "../../evil-name.pdf");

        var uploadResponse = await docAdminClient.PostAsync($"/api/academic-records/{studentId}", uploadContent);
        Assert.Equal(HttpStatusCode.OK, uploadResponse.StatusCode);

        var uploaded = await uploadResponse.Content.ReadFromJsonAsync<AcademicRecordUploadResponseDto>(JsonOptions);
        Assert.NotNull(uploaded);
        Assert.Equal(studentId, uploaded.StudentUserId);
        Assert.Equal("STU-PDF-001", uploaded.StudentCode);
        Assert.StartsWith("uploads/academic-records/", uploaded.AcademicRecordPath, StringComparison.Ordinal);
        Assert.EndsWith(".pdf", uploaded.AcademicRecordPath, StringComparison.Ordinal);
        Assert.DoesNotContain("evil-name", uploaded.AcademicRecordPath, StringComparison.OrdinalIgnoreCase);
        Assert.False(Path.IsPathRooted(uploaded.AcademicRecordPath));
        Assert.Equal(MinimalValidPdfBytes.Length, uploaded.FileSizeBytes);
        Assert.False(uploaded.ReplacedPrevious);

        // Verify persistence in DB and physical file on disk.
        var persistedPath = await factory.ReadStoredPathAsync(studentId);
        Assert.Equal(uploaded.AcademicRecordPath, persistedPath);

        var physicalPath = factory.ResolvePhysicalPath(uploaded.AcademicRecordPath);
        Assert.True(File.Exists(physicalPath));
        Assert.Equal(MinimalValidPdfBytes, await File.ReadAllBytesAsync(physicalPath));

        // Student downloads own record via GET /api/academic-records/me.
        using var studentClient = factory.CreateAuthenticatedClient(studentId, UserRoles.Student);
        var ownDownload = await studentClient.GetAsync("/api/academic-records/me");
        Assert.Equal(HttpStatusCode.OK, ownDownload.StatusCode);
        Assert.Equal("application/pdf", ownDownload.Content.Headers.ContentType?.MediaType);
        Assert.Equal(MinimalValidPdfBytes, await ownDownload.Content.ReadAsByteArrayAsync());

        // Staff roles (doctor_admin, affairs, admin) download via GET /api/academic-records/{studentUserId}.
        foreach (var (staffId, role) in new[]
                 {
                     (doctorAdminId, UserRoles.DoctorAdmin),
                     (affairsId, UserRoles.Affairs),
                     (adminId, UserRoles.Admin)
                 })
        {
            using var staffClient = factory.CreateAuthenticatedClient(staffId, role);
            var staffDownload = await staffClient.GetAsync($"/api/academic-records/{studentId}");
            Assert.Equal(HttpStatusCode.OK, staffDownload.StatusCode);
            Assert.Equal("application/pdf", staffDownload.Content.Headers.ContentType?.MediaType);
            Assert.Equal(MinimalValidPdfBytes, await staffDownload.Content.ReadAsByteArrayAsync());
        }
    }

    [Theory]
    [InlineData("notes.txt", "Hello plain text")]
    [InlineData("fake.pdf", "This is plain text disguised as a PDF")]
    [InlineData("partial.pdf", "%PDF-1.4 missing end of file marker")]
    public async Task Upload_InvalidFileTypeOrFakePdf_ReturnsBadRequestAndLeavesStorageClean(
        string fileName,
        string contentText)
    {
        await using var factory = new AcademicRecordTestWebApplicationFactory();
        var doctorAdminId = Guid.NewGuid().ToString();
        var studentId = Guid.NewGuid().ToString();

        await factory.SeedAsync(db =>
        {
            db.Users.Add(CreateUser(doctorAdminId, "docadmin_inv", UserRoles.DoctorAdmin));
            SeedFacultyStudent(db, studentId, "stu_inv", "STU-INV-001");
        });

        using var client = factory.CreateAuthenticatedClient(doctorAdminId, UserRoles.DoctorAdmin);
        using var content = CreateMultipartPdf(Encoding.UTF8.GetBytes(contentText), fileName);

        var response = await client.PostAsync($"/api/academic-records/{studentId}", content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions);
        Assert.NotNull(problem);
        Assert.Equal(AcademicRecordErrorCodes.InvalidFileType, problem.Title);
        Assert.Null(await factory.ReadStoredPathAsync(studentId));
        Assert.Empty(factory.ListStoredFiles());
    }

    [Fact]
    public async Task Upload_OversizedPdf_ReturnsPayloadTooLargeAndLeavesStorageClean()
    {
        await using var factory = new AcademicRecordTestWebApplicationFactory(maxFileSizeBytes: 128);
        var doctorAdminId = Guid.NewGuid().ToString();
        var studentId = Guid.NewGuid().ToString();

        await factory.SeedAsync(db =>
        {
            db.Users.Add(CreateUser(doctorAdminId, "docadmin_big", UserRoles.DoctorAdmin));
            SeedFacultyStudent(db, studentId, "stu_big", "STU-BIG-001");
        });

        var oversizedPdf = Encoding.ASCII.GetBytes(
            "%PDF-1.4\n" + new string('A', 200) + "\n%%EOF\n");

        using var client = factory.CreateAuthenticatedClient(doctorAdminId, UserRoles.DoctorAdmin);
        using var content = CreateMultipartPdf(oversizedPdf, "large.pdf");

        var response = await client.PostAsync($"/api/academic-records/{studentId}", content);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions);
        Assert.NotNull(problem);
        Assert.Equal(AcademicRecordErrorCodes.FileTooLarge, problem.Title);
        Assert.Null(await factory.ReadStoredPathAsync(studentId));
        Assert.Empty(factory.ListStoredFiles());
    }

    [Fact]
    public async Task Upload_Replacement_UpdatesPathAndDeletesOldUnsharedFile()
    {
        await using var factory = new AcademicRecordTestWebApplicationFactory();
        var doctorAdminId = Guid.NewGuid().ToString();
        var studentId = Guid.NewGuid().ToString();

        await factory.SeedAsync(db =>
        {
            db.Users.Add(CreateUser(doctorAdminId, "docadmin_rep", UserRoles.DoctorAdmin));
            SeedFacultyStudent(db, studentId, "stu_rep", "STU-REP-001");
        });

        using var client = factory.CreateAuthenticatedClient(doctorAdminId, UserRoles.DoctorAdmin);

        using var firstContent = CreateMultipartPdf(MinimalValidPdfBytes, "first.pdf");
        var firstResp = await client.PostAsync($"/api/academic-records/{studentId}", firstContent);
        Assert.Equal(HttpStatusCode.OK, firstResp.StatusCode);
        var firstDto = await firstResp.Content.ReadFromJsonAsync<AcademicRecordUploadResponseDto>(JsonOptions);
        Assert.NotNull(firstDto);
        var firstPhysicalPath = factory.ResolvePhysicalPath(firstDto.AcademicRecordPath);
        Assert.True(File.Exists(firstPhysicalPath));

        using var secondContent = CreateMultipartPdf(UpdatedValidPdfBytes, "second.pdf");
        var secondResp = await client.PostAsync($"/api/academic-records/{studentId}", secondContent);
        Assert.Equal(HttpStatusCode.OK, secondResp.StatusCode);
        var secondDto = await secondResp.Content.ReadFromJsonAsync<AcademicRecordUploadResponseDto>(JsonOptions);
        Assert.NotNull(secondDto);

        Assert.True(secondDto.ReplacedPrevious);
        Assert.NotEqual(firstDto.AcademicRecordPath, secondDto.AcademicRecordPath);
        Assert.Equal(secondDto.AcademicRecordPath, await factory.ReadStoredPathAsync(studentId));
        Assert.False(File.Exists(firstPhysicalPath));
        Assert.True(File.Exists(factory.ResolvePhysicalPath(secondDto.AcademicRecordPath)));
        Assert.Single(factory.ListStoredFiles());
    }

    [Fact]
    public async Task Upload_Replacement_DoesNotDeleteFileReferencedByAnotherStudent()
    {
        await using var factory = new AcademicRecordTestWebApplicationFactory();
        var doctorAdminId = Guid.NewGuid().ToString();
        var studentAId = Guid.NewGuid().ToString();
        var studentBId = Guid.NewGuid().ToString();

        var sharedRelativePath = "uploads/academic-records/shared-existing.pdf";
        factory.WritePhysicalFile(sharedRelativePath, MinimalValidPdfBytes);

        await factory.SeedAsync(db =>
        {
            db.Users.Add(CreateUser(doctorAdminId, "docadmin_shared", UserRoles.DoctorAdmin));
            SeedFacultyStudent(db, studentAId, "stu_a", "STU-A", sharedRelativePath);
            SeedFacultyStudent(db, studentBId, "stu_b", "STU-B", sharedRelativePath);
        });

        using var client = factory.CreateAuthenticatedClient(doctorAdminId, UserRoles.DoctorAdmin);
        using var newContent = CreateMultipartPdf(UpdatedValidPdfBytes, "replacement.pdf");

        var response = await client.PostAsync($"/api/academic-records/{studentAId}", newContent);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        // Shared file must remain intact because Student B still references it.
        Assert.True(File.Exists(factory.ResolvePhysicalPath(sharedRelativePath)));
    }

    [Fact]
    public async Task Download_StudentWithoutUploadedRecord_ReturnsNotFound()
    {
        await using var factory = new AcademicRecordTestWebApplicationFactory();
        var adminId = Guid.NewGuid().ToString();
        var studentId = Guid.NewGuid().ToString();

        await factory.SeedAsync(db =>
        {
            db.Users.Add(CreateUser(adminId, "admin_null", UserRoles.Admin));
            SeedFacultyStudent(db, studentId, "stu_null", "STU-NULL-001", academicRecordPath: null);
        });

        using var studentClient = factory.CreateAuthenticatedClient(studentId, UserRoles.Student);
        var ownResponse = await studentClient.GetAsync("/api/academic-records/me");
        Assert.Equal(HttpStatusCode.NotFound, ownResponse.StatusCode);
        var ownProblem = await ownResponse.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions);
        Assert.Equal(AcademicRecordErrorCodes.AcademicRecordNotFound, ownProblem?.Title);

        using var adminClient = factory.CreateAuthenticatedClient(adminId, UserRoles.Admin);
        var staffResponse = await adminClient.GetAsync($"/api/academic-records/{studentId}");
        Assert.Equal(HttpStatusCode.NotFound, staffResponse.StatusCode);
        var staffProblem = await staffResponse.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions);
        Assert.Equal(AcademicRecordErrorCodes.AcademicRecordNotFound, staffProblem?.Title);
    }

    [Fact]
    public async Task Download_MissingPhysicalFileOrTraversalPath_ReturnsNotFound()
    {
        await using var factory = new AcademicRecordTestWebApplicationFactory();
        var adminId = Guid.NewGuid().ToString();
        var studentMissingFileId = Guid.NewGuid().ToString();
        var studentTraversalId = Guid.NewGuid().ToString();

        await factory.SeedAsync(db =>
        {
            db.Users.Add(CreateUser(adminId, "admin_miss", UserRoles.Admin));
            SeedFacultyStudent(db, studentMissingFileId, "stu_miss", "STU-MISS-001", "uploads/academic-records/does-not-exist.pdf");
            SeedFacultyStudent(db, studentTraversalId, "stu_trav", "STU-TRAV-001", "../appsettings.json");
        });

        using var adminClient = factory.CreateAuthenticatedClient(adminId, UserRoles.Admin);

        var missingResponse = await adminClient.GetAsync($"/api/academic-records/{studentMissingFileId}");
        Assert.Equal(HttpStatusCode.NotFound, missingResponse.StatusCode);
        var missingProblem = await missingResponse.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions);
        Assert.Equal(AcademicRecordErrorCodes.AcademicRecordFileMissing, missingProblem?.Title);

        var traversalResponse = await adminClient.GetAsync($"/api/academic-records/{studentTraversalId}");
        Assert.Equal(HttpStatusCode.NotFound, traversalResponse.StatusCode);
        var traversalProblem = await traversalResponse.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions);
        Assert.Equal(AcademicRecordErrorCodes.AcademicRecordFileMissing, traversalProblem?.Title);
    }

    [Theory]
    [InlineData(UserRoles.Doctor)]
    [InlineData(UserRoles.Affairs)]
    [InlineData(UserRoles.Admin)]
    [InlineData(UserRoles.Student)]
    public async Task Upload_NonDoctorAdminRoles_ReturnsForbidden(string role)
    {
        await using var factory = new AcademicRecordTestWebApplicationFactory();
        var requesterId = Guid.NewGuid().ToString();
        var studentId = Guid.NewGuid().ToString();

        await factory.SeedAsync(db =>
        {
            db.Users.Add(CreateUser(requesterId, $"req_{role}", role));
            SeedFacultyStudent(db, studentId, "stu_auth", "STU-AUTH-001");
        });

        using var client = factory.CreateAuthenticatedClient(requesterId, role);
        using var content = CreateMultipartPdf(MinimalValidPdfBytes, "record.pdf");

        var response = await client.PostAsync($"/api/academic-records/{studentId}", content);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(factory.ListStoredFiles());
    }

    [Theory]
    [InlineData(UserRoles.Doctor)]
    [InlineData(UserRoles.Student)]
    public async Task DownloadByStudentId_DisallowedRoles_ReturnsForbidden(string role)
    {
        await using var factory = new AcademicRecordTestWebApplicationFactory();
        var requesterId = Guid.NewGuid().ToString();
        var targetStudentId = Guid.NewGuid().ToString();

        var existingPath = "uploads/academic-records/existing-protected.pdf";
        factory.WritePhysicalFile(existingPath, MinimalValidPdfBytes);

        await factory.SeedAsync(db =>
        {
            db.Users.Add(CreateUser(requesterId, $"dl_deny_{role}", role));
            SeedFacultyStudent(db, targetStudentId, "stu_target", "STU-TGT-001", existingPath);
        });

        using var client = factory.CreateAuthenticatedClient(requesterId, role);
        var response = await client.GetAsync($"/api/academic-records/{targetStudentId}");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Theory]
    [InlineData(UserRoles.Doctor)]
    [InlineData(UserRoles.DoctorAdmin)]
    [InlineData(UserRoles.Affairs)]
    [InlineData(UserRoles.Admin)]
    public async Task DownloadMe_NonStudentRoles_ReturnsForbidden(string role)
    {
        await using var factory = new AcademicRecordTestWebApplicationFactory();
        var requesterId = Guid.NewGuid().ToString();

        await factory.SeedAsync(db =>
        {
            db.Users.Add(CreateUser(requesterId, $"me_deny_{role}", role));
        });

        using var client = factory.CreateAuthenticatedClient(requesterId, role);
        var response = await client.GetAsync("/api/academic-records/me");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task AllEndpoints_Unauthenticated_ReturnUnauthorized()
    {
        await using var factory = new AcademicRecordTestWebApplicationFactory();
        using var client = factory.CreateClient();
        var studentId = Guid.NewGuid().ToString();

        using var uploadContent = CreateMultipartPdf(MinimalValidPdfBytes, "record.pdf");
        var uploadResp = await client.PostAsync($"/api/academic-records/{studentId}", uploadContent);
        var meResp = await client.GetAsync("/api/academic-records/me");
        var byIdResp = await client.GetAsync($"/api/academic-records/{studentId}");

        Assert.Equal(HttpStatusCode.Unauthorized, uploadResp.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, meResp.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, byIdResp.StatusCode);
    }

    [Fact]
    public async Task Upload_UnknownStudent_ReturnsNotFoundAndWritesNoFile()
    {
        await using var factory = new AcademicRecordTestWebApplicationFactory();
        var doctorAdminId = Guid.NewGuid().ToString();

        await factory.SeedAsync(db =>
        {
            db.Users.Add(CreateUser(doctorAdminId, "docadmin_404", UserRoles.DoctorAdmin));
        });

        using var client = factory.CreateAuthenticatedClient(doctorAdminId, UserRoles.DoctorAdmin);
        using var content = CreateMultipartPdf(MinimalValidPdfBytes, "record.pdf");

        var response = await client.PostAsync($"/api/academic-records/{Guid.NewGuid()}", content);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions);
        Assert.Equal(AcademicRecordErrorCodes.StudentNotFound, problem?.Title);
        Assert.Empty(factory.ListStoredFiles());
    }

    private static MultipartFormDataContent CreateMultipartPdf(byte[] bytes, string fileName)
    {
        var form = new MultipartFormDataContent();
        var fileContent = new ByteArrayContent(bytes);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(fileContent, "file", fileName);
        return form;
    }

    private static void SeedFacultyStudent(
        UniWayDbContext db,
        string studentUserId,
        string username,
        string studentCode,
        string? academicRecordPath = null)
    {
        db.Users.Add(CreateUser(studentUserId, username, UserRoles.Student));
        db.Students.Add(new Student { StudentUserId = studentUserId });
        db.FacultyStudents.Add(new FacultyStudent
        {
            FacultyStudentUserId = studentUserId,
            StudentCode = studentCode,
            AcademicRecordPath = academicRecordPath
        });
    }

    private static User CreateUser(string userId, string username, string role, bool isActive = true) => new()
    {
        UserId = userId,
        Username = username,
        Email = $"{username}@uniway.test",
        FullName = $"Test {username}",
        Role = role,
        PasswordHash = "HASHED-VALUE-NEVER-EXPOSED",
        NationalId = $"NID-{userId[..8]}",
        IsActive = isActive,
        CreatedAt = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc)
    };

    private sealed class AcademicRecordTestWebApplicationFactory : WebApplicationFactory<Program>
    {
        private readonly string _databaseName = $"UniWayAcademicRecordsTests_{Guid.NewGuid():N}";
        private readonly string _tempStorageRoot = Path.Combine(Path.GetTempPath(), $"UniWayPdfTests_{Guid.NewGuid():N}");
        private readonly long _maxFileSizeBytes;

        public AcademicRecordTestWebApplicationFactory(long maxFileSizeBytes = 10_485_760)
        {
            _maxFileSizeBytes = maxFileSizeBytes;
            Directory.CreateDirectory(_tempStorageRoot);
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("Jwt:Secret", TestJwtSecret);
            builder.UseSetting("Jwt:Issuer", "UniWay");
            builder.UseSetting("Jwt:Audience", "UniWayClients");
            builder.UseSetting("Jwt:AccessTokenMinutes", "15");
            builder.UseSetting("RefreshToken:LifetimeDays", "30");
            builder.UseSetting("SeedDevAccounts", "false");
            builder.UseSetting("FileStorage:AcademicRecords:RelativeDirectory", "uploads/academic-records");
            builder.UseSetting("FileStorage:AcademicRecords:MaxFileSizeBytes", _maxFileSizeBytes.ToString());
            builder.UseSetting("FileStorage:AcademicRecords:RootPath", _tempStorageRoot);

            builder.ConfigureAppConfiguration((_, configBuilder) =>
            {
                configBuilder.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Jwt:Secret"] = TestJwtSecret,
                    ["Jwt:Issuer"] = "UniWay",
                    ["Jwt:Audience"] = "UniWayClients",
                    ["Jwt:AccessTokenMinutes"] = "15",
                    ["RefreshToken:LifetimeDays"] = "30",
                    ["SeedDevAccounts"] = "false",
                    ["FileStorage:AcademicRecords:RelativeDirectory"] = "uploads/academic-records",
                    ["FileStorage:AcademicRecords:MaxFileSizeBytes"] = _maxFileSizeBytes.ToString(),
                    ["FileStorage:AcademicRecords:RootPath"] = _tempStorageRoot
                });
            });

            builder.ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<UniWayDbContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<UniWayDbContext>>();
                services.RemoveAll<UniWayDbContext>();

                services.AddDbContext<UniWayDbContext>(options =>
                    options.UseInMemoryDatabase(_databaseName));

                services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
                {
                    options.TokenValidationParameters.IssuerSigningKey =
                        new SymmetricSecurityKey(Encoding.UTF8.GetBytes(TestJwtSecret));
                });
            });
        }

        public async Task SeedAsync(Action<UniWayDbContext> seedAction)
        {
            using var scope = Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<UniWayDbContext>();
            seedAction(db);
            await db.SaveChangesAsync();
        }

        public async Task<string?> ReadStoredPathAsync(string studentUserId)
        {
            using var scope = Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<UniWayDbContext>();
            return await db.FacultyStudents
                .AsNoTracking()
                .Where(s => s.FacultyStudentUserId == studentUserId)
                .Select(s => s.AcademicRecordPath)
                .SingleOrDefaultAsync();
        }

        public string ResolvePhysicalPath(string relativePath)
            => Path.Combine(_tempStorageRoot, relativePath.Replace('/', Path.DirectorySeparatorChar));

        public void WritePhysicalFile(string relativePath, byte[] bytes)
        {
            var fullPath = ResolvePhysicalPath(relativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
            File.WriteAllBytes(fullPath, bytes);
        }

        public string[] ListStoredFiles()
        {
            var dir = Path.Combine(_tempStorageRoot, "uploads", "academic-records");
            return Directory.Exists(dir) ? Directory.GetFiles(dir) : Array.Empty<string>();
        }

        public HttpClient CreateAuthenticatedClient(string userId, string role)
        {
            using var scope = Services.CreateScope();
            var jwtService = scope.ServiceProvider.GetRequiredService<IJwtTokenService>();
            var token = jwtService.GenerateAccessToken(userId, role).Token;

            var client = CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return client;
        }

        public override async ValueTask DisposeAsync()
        {
            await base.DisposeAsync();
            try
            {
                if (Directory.Exists(_tempStorageRoot))
                {
                    Directory.Delete(_tempStorageRoot, recursive: true);
                }
            }
            catch
            {
                // Best-effort cleanup of temp test directory.
            }
        }
    }
}
