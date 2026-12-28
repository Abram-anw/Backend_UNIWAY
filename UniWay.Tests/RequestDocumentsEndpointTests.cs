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
using UniWay.Application.Features.Authentication.Interfaces;
using UniWay.Application.Features.StudentAffairs.Documents;
using UniWay.Application.Features.StudentAffairs.Documents.DTOs;
using UniWay.Application.Features.StudentAffairs.Requests.DTOs;
using UniWay.Domain.Common;
using UniWay.Domain.Enums;
using UniWay.Infrastructure.Persistence.Context;
using UniWay.Infrastructure.Persistence.Entities;
using Xunit;

namespace UniWay.Tests;

/// <summary>
/// EF Core InMemory endpoint tests with isolated temporary filesystem roots for
/// Phase 3.1 + 3.2 (Student upload/replace/download and assigned Affairs download/approve/reject).
/// </summary>
public sealed class RequestDocumentsEndpointTests
{
    private const string TestJwtSecret = "UniWay-Test-Only-Signing-Secret-Key-At-Least-32-Chars!";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private static readonly byte[] MinimalValidPdfBytes =
        "%PDF-1.4\n1 0 obj\n<< /Type /Catalog >>\nendobj\ntrailer\n<< /Root 1 0 R >>\n%%EOF\n"u8.ToArray();

    private static readonly byte[] MinimalValidJpegBytes =
    [
        0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0x00, 0x01, 0x01, 0x00, 0x00, 0x01, 0xFF, 0xD9
    ];

    private static readonly byte[] MinimalValidPngBytes =
    [
        0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
        0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52,
        0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x01
    ];

    [Fact]
    public async Task AllDocumentEndpoints_Unauthenticated_ReturnUnauthorized()
    {
        await using var factory = new RequestDocumentsTestWebApplicationFactory();
        using var client = factory.CreateClient();

        using var form1 = CreateMultipartFile(MinimalValidPdfBytes, "doc.pdf", "application/pdf");
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsync("/api/student/requests/req-1/documents", form1)).StatusCode);

        using var form2 = CreateMultipartFile(MinimalValidPdfBytes, "doc.pdf", "application/pdf");
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PutAsync("/api/student/requests/req-1/documents/doc-1", form2)).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/student/requests/req-1/documents/doc-1")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/affairs/requests/req-1/documents/doc-1")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PutAsync("/api/affairs/requests/req-1/documents/doc-1/approve", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PutAsync("/api/affairs/requests/req-1/documents/doc-1/reject", null)).StatusCode);
    }

    [Theory]
    [InlineData(UserRoles.Admin)]
    [InlineData(UserRoles.Affairs)]
    [InlineData(UserRoles.Doctor)]
    [InlineData(UserRoles.DoctorAdmin)]
    [InlineData(UserRoles.Control)]
    public async Task StudentDocumentEndpoints_NonStudentRoles_ReturnForbidden(string role)
    {
        await using var factory = new RequestDocumentsTestWebApplicationFactory();
        var userId = Guid.NewGuid().ToString();
        await factory.SeedUserAsync(userId, $"nonstu_{role}", role, isActive: true);

        using var client = factory.CreateAuthenticatedClient(userId, role);

        using var form1 = CreateMultipartFile(MinimalValidPdfBytes, "doc.pdf", "application/pdf");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync("/api/student/requests/req-1/documents", form1)).StatusCode);

        using var form2 = CreateMultipartFile(MinimalValidPdfBytes, "doc.pdf", "application/pdf");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsync("/api/student/requests/req-1/documents/doc-1", form2)).StatusCode);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/student/requests/req-1/documents/doc-1")).StatusCode);
    }

    [Theory]
    [InlineData(UserRoles.Admin)]
    [InlineData(UserRoles.Student)]
    [InlineData(UserRoles.Doctor)]
    [InlineData(UserRoles.DoctorAdmin)]
    [InlineData(UserRoles.Control)]
    public async Task AffairsDocumentEndpoints_NonAffairsRoles_ReturnForbidden(string role)
    {
        await using var factory = new RequestDocumentsTestWebApplicationFactory();
        var userId = Guid.NewGuid().ToString();
        await factory.SeedUserAsync(userId, $"nonaff_{role}", role, isActive: true);

        using var client = factory.CreateAuthenticatedClient(userId, role);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/affairs/requests/req-1/documents/doc-1")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsync("/api/affairs/requests/req-1/documents/doc-1/approve", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsync("/api/affairs/requests/req-1/documents/doc-1/reject", null)).StatusCode);
    }

    [Fact]
    public async Task Admin_HasNoDocumentEndpoints_ReturnsNotFound()
    {
        await using var factory = new RequestDocumentsTestWebApplicationFactory();
        var adminId = Guid.NewGuid().ToString();
        await factory.SeedAdminAsync(adminId, "admin_nodocs");

        using var adminClient = factory.CreateAuthenticatedClient(adminId, UserRoles.Admin);
        var resp = await adminClient.GetAsync("/api/admin/requests/req-1/documents/doc-1");
        Assert.Equal(HttpStatusCode.NotFound, resp.StatusCode);
    }

    [Fact]
    public async Task Student_UploadPdfJpgPngAndSecureDownload_SucceedsWithoutLeakingPaths()
    {
        await using var factory = new RequestDocumentsTestWebApplicationFactory();
        var studentId = Guid.NewGuid().ToString();
        await factory.SeedStudentAsync(studentId, "stu_ok", "STU-DOC-01");
        var requestId = await factory.SeedRequestAsync(studentId, status: RequestConstants.StatusPending);

        using var client = factory.CreateAuthenticatedClient(studentId, UserRoles.Student);

        var cases = new[]
        {
            (Bytes: MinimalValidPdfBytes, Name: "../../evil<script>.pdf", Mime: "application/pdf", ExpectedExt: ".pdf"),
            (Bytes: MinimalValidJpegBytes, Name: "photo.jpg", Mime: "image/jpeg", ExpectedExt: ".jpg"),
            (Bytes: MinimalValidPngBytes, Name: "scan.png", Mime: "image/png", ExpectedExt: ".png")
        };

        foreach (var c in cases)
        {
            using var form = CreateMultipartFile(c.Bytes, c.Name, c.Mime);
            var uploadResp = await client.PostAsync($"/api/student/requests/{requestId}/documents", form);
            Assert.Equal(HttpStatusCode.Created, uploadResp.StatusCode);

            var rawJson = await uploadResp.Content.ReadAsStringAsync();
            Assert.DoesNotContain("fileUrl", rawJson, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("uploads/requests", rawJson, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("evil", rawJson, StringComparison.OrdinalIgnoreCase);

            var dto = JsonSerializer.Deserialize<RequestDocumentUploadResponseDto>(rawJson, JsonOptions);
            Assert.NotNull(dto);
            Assert.Equal(requestId, dto!.RequestId);
            Assert.Equal(RequestConstants.DocumentStatusPending, dto.ReviewStatus);
            Assert.Equal(c.Bytes.Length, dto.FileSizeBytes);
            Assert.Equal(c.Mime, dto.ContentType);
            Assert.False(dto.ReplacedPrevious);

            var stored = await factory.ReadDocumentAsync(dto.RequestDocumentId);
            Assert.NotNull(stored);
            Assert.StartsWith("uploads/requests/", stored!.FileUrl, StringComparison.Ordinal);
            Assert.EndsWith(c.ExpectedExt, stored.FileUrl, StringComparison.Ordinal);
            Assert.DoesNotContain("evil", stored.FileUrl, StringComparison.OrdinalIgnoreCase);
            Assert.False(Path.IsPathRooted(stored.FileUrl));
            Assert.True(File.Exists(factory.ResolvePhysicalPath(stored.FileUrl)));

            // Secure download by owner student
            var dlResp = await client.GetAsync($"/api/student/requests/{requestId}/documents/{dto.RequestDocumentId}");
            Assert.Equal(HttpStatusCode.OK, dlResp.StatusCode);
            Assert.Equal(c.Mime, dlResp.Content.Headers.ContentType?.MediaType);
            Assert.True(dlResp.Headers.TryGetValues("X-Content-Type-Options", out var nosniff));
            Assert.Contains("nosniff", nosniff);

            var disposition = dlResp.Content.Headers.ContentDisposition;
            Assert.NotNull(disposition);
            Assert.Equal("attachment", disposition!.DispositionType);
            var downloadFileName = (disposition.FileNameStar ?? disposition.FileName)?.Trim('"');
            Assert.NotNull(downloadFileName);
            Assert.StartsWith("request-document-", downloadFileName!, StringComparison.Ordinal);
            Assert.EndsWith(c.ExpectedExt, downloadFileName!, StringComparison.Ordinal);

            var downloadedBytes = await dlResp.Content.ReadAsByteArrayAsync();
            Assert.Equal(c.Bytes, downloadedBytes);
        }
    }

    [Fact]
    public async Task Student_CrossStudentAndCrossRequestIsolation_ReturnsNotFoundAndLeavesStorageClean()
    {
        await using var factory = new RequestDocumentsTestWebApplicationFactory();
        var studentA = Guid.NewGuid().ToString();
        var studentB = Guid.NewGuid().ToString();
        await factory.SeedStudentAsync(studentA, "stu_a", "STU-A1");
        await factory.SeedStudentAsync(studentB, "stu_b", "STU-B1");

        var reqA1 = await factory.SeedRequestAsync(studentA, status: RequestConstants.StatusPending);
        var reqA2 = await factory.SeedRequestAsync(studentA, status: RequestConstants.StatusPending);

        using var clientA = factory.CreateAuthenticatedClient(studentA, UserRoles.Student);
        using var clientB = factory.CreateAuthenticatedClient(studentB, UserRoles.Student);

        // Student A uploads to reqA1
        using var formA = CreateMultipartFile(MinimalValidPdfBytes, "id.pdf", "application/pdf");
        var uploadA = await clientA.PostAsync($"/api/student/requests/{reqA1}/documents", formA);
        Assert.Equal(HttpStatusCode.Created, uploadA.StatusCode);
        var docA = await uploadA.Content.ReadFromJsonAsync<RequestDocumentUploadResponseDto>(JsonOptions);

        // Student B cannot upload to Student A's request -> 404
        using var formB = CreateMultipartFile(MinimalValidPdfBytes, "sneak.pdf", "application/pdf");
        var crossUpload = await clientB.PostAsync($"/api/student/requests/{reqA1}/documents", formB);
        Assert.Equal(HttpStatusCode.NotFound, crossUpload.StatusCode);

        // Student B cannot download Student A's document -> 404
        var crossDownload = await clientB.GetAsync($"/api/student/requests/{reqA1}/documents/{docA!.RequestDocumentId}");
        Assert.Equal(HttpStatusCode.NotFound, crossDownload.StatusCode);

        // Student B cannot replace Student A's document -> 404
        using var formBRep = CreateMultipartFile(MinimalValidPngBytes, "rep.png", "image/png");
        var crossReplace = await clientB.PutAsync($"/api/student/requests/{reqA1}/documents/{docA.RequestDocumentId}", formBRep);
        Assert.Equal(HttpStatusCode.NotFound, crossReplace.StatusCode);

        // Student A cannot download reqA1's document using reqA2's route ID -> 404
        var wrongReqDownload = await clientA.GetAsync($"/api/student/requests/{reqA2}/documents/{docA.RequestDocumentId}");
        Assert.Equal(HttpStatusCode.NotFound, wrongReqDownload.StatusCode);

        // Only Student A's original single file exists on disk
        Assert.Single(factory.ListStoredFiles());
    }

    [Theory]
    [InlineData(RequestConstants.StatusApproved)]
    [InlineData(RequestConstants.StatusRejected)]
    public async Task Student_UploadOrReplaceOnFinalizedRequest_ReturnsConflict(string finalStatus)
    {
        await using var factory = new RequestDocumentsTestWebApplicationFactory();
        var studentId = Guid.NewGuid().ToString();
        await factory.SeedStudentAsync(studentId, "stu_fin", "STU-FIN1");
        var reqId = await factory.SeedRequestAsync(studentId, status: finalStatus);
        var existingDocId = await factory.SeedDocumentRowAsync(reqId, "uploads/requests/existing.pdf", RequestConstants.DocumentStatusApproved);

        using var client = factory.CreateAuthenticatedClient(studentId, UserRoles.Student);

        using var form1 = CreateMultipartFile(MinimalValidPdfBytes, "late.pdf", "application/pdf");
        var upResp = await client.PostAsync($"/api/student/requests/{reqId}/documents", form1);
        Assert.Equal(HttpStatusCode.Conflict, upResp.StatusCode);
        Assert.Equal(RequestDocumentErrorCodes.RequestNotPending, (await upResp.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        using var form2 = CreateMultipartFile(MinimalValidPdfBytes, "late2.pdf", "application/pdf");
        var repResp = await client.PutAsync($"/api/student/requests/{reqId}/documents/{existingDocId}", form2);
        Assert.Equal(HttpStatusCode.Conflict, repResp.StatusCode);
        Assert.Equal(RequestDocumentErrorCodes.RequestNotPending, (await repResp.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        Assert.Empty(factory.ListStoredFiles());
    }

    [Fact]
    public async Task Student_ValidationErrors_MissingEmptyBadExtMimeMismatchBadSignatureOversizedAndMaxLimit()
    {
        await using var factory = new RequestDocumentsTestWebApplicationFactory(
            maxFileSizeBytes: 512,
            maxDocumentsPerRequest: 2);

        var studentId = Guid.NewGuid().ToString();
        await factory.SeedStudentAsync(studentId, "stu_val", "STU-VAL1");
        var reqId = await factory.SeedRequestAsync(studentId, status: RequestConstants.StatusPending);

        using var client = factory.CreateAuthenticatedClient(studentId, UserRoles.Student);

        // 1. Missing file field -> 400 FILE_REQUIRED
        using (var emptyMultipart = new MultipartFormDataContent())
        {
            emptyMultipart.Add(new StringContent("ignored"), "other");
            var r = await client.PostAsync($"/api/student/requests/{reqId}/documents", emptyMultipart);
            Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
            Assert.Equal(RequestDocumentErrorCodes.FileRequired, (await r.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);
        }

        // 2. Empty file (0 bytes) -> 400 FILE_REQUIRED
        using (var zeroForm = CreateMultipartFile([], "empty.pdf", "application/pdf"))
        {
            var r = await client.PostAsync($"/api/student/requests/{reqId}/documents", zeroForm);
            Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
            Assert.Equal(RequestDocumentErrorCodes.FileRequired, (await r.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);
        }

        // 3. Disallowed extensions (.exe, .html, .txt) -> 400 INVALID_FILE_TYPE
        foreach (var badName in new[] { "malware.exe", "page.html", "notes.txt", "vector.svg" })
        {
            using var badExtForm = CreateMultipartFile(MinimalValidPdfBytes, badName, "application/pdf");
            var r = await client.PostAsync($"/api/student/requests/{reqId}/documents", badExtForm);
            Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
            Assert.Equal(RequestDocumentErrorCodes.InvalidFileType, (await r.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);
        }

        // 4. MIME mismatch (PDF ext with image/png or text/plain) -> 400 MIME_TYPE_MISMATCH
        using (var mimeMismatch = CreateMultipartFile(MinimalValidPdfBytes, "doc.pdf", "image/png"))
        {
            var r = await client.PostAsync($"/api/student/requests/{reqId}/documents", mimeMismatch);
            Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
            Assert.Equal(RequestDocumentErrorCodes.MimeTypeMismatch, (await r.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);
        }

        // 5. Invalid magic-byte signatures -> 400 INVALID_FILE_TYPE
        var fakePayloads = new[]
        {
            (Bytes: Encoding.UTF8.GetBytes("Not a real PDF file"), Name: "fake.pdf", Mime: "application/pdf"),
            (Bytes: Encoding.UTF8.GetBytes("%PDF-1.4 truncated without eof marker"), Name: "trunc.pdf", Mime: "application/pdf"),
            (Bytes: Encoding.UTF8.GetBytes("Not a JPEG"), Name: "fake.jpg", Mime: "image/jpeg"),
            (Bytes: Encoding.UTF8.GetBytes("Not a PNG"), Name: "fake.png", Mime: "image/png")
        };
        foreach (var fake in fakePayloads)
        {
            using var form = CreateMultipartFile(fake.Bytes, fake.Name, fake.Mime);
            var r = await client.PostAsync($"/api/student/requests/{reqId}/documents", form);
            Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
            Assert.Equal(RequestDocumentErrorCodes.InvalidFileType, (await r.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);
        }

        // 6. Oversized file (> 512 bytes) -> 413 FILE_TOO_LARGE
        var bigPdf = new byte[1024];
        Array.Copy(MinimalValidPdfBytes, bigPdf, MinimalValidPdfBytes.Length);
        using (var bigForm = CreateMultipartFile(bigPdf, "big.pdf", "application/pdf"))
        {
            var r = await client.PostAsync($"/api/student/requests/{reqId}/documents", bigForm);
            Assert.Equal(HttpStatusCode.RequestEntityTooLarge, r.StatusCode);
            Assert.Equal(RequestDocumentErrorCodes.FileTooLarge, (await r.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);
        }

        Assert.Empty(factory.ListStoredFiles());

        // 7. Max documents per request (configured = 2): 1st & 2nd succeed, 3rd returns 409 DOCUMENT_LIMIT_REACHED
        for (var i = 1; i <= 2; i++)
        {
            using var okForm = CreateMultipartFile(MinimalValidPdfBytes, $"ok-{i}.pdf", "application/pdf");
            var r = await client.PostAsync($"/api/student/requests/{reqId}/documents", okForm);
            Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        }

        using (var thirdForm = CreateMultipartFile(MinimalValidPngBytes, "third.png", "image/png"))
        {
            var r = await client.PostAsync($"/api/student/requests/{reqId}/documents", thirdForm);
            Assert.Equal(HttpStatusCode.Conflict, r.StatusCode);
            Assert.Equal(RequestDocumentErrorCodes.DocumentLimitReached, (await r.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);
        }

        Assert.Equal(2, factory.ListStoredFiles().Length);
    }

    [Fact]
    public async Task Student_InactiveOrMissingProfile_ReturnsForbidden()
    {
        await using var factory = new RequestDocumentsTestWebApplicationFactory();
        var inactiveStudent = Guid.NewGuid().ToString();
        var noProfileStudent = Guid.NewGuid().ToString();

        await factory.SeedStudentAsync(inactiveStudent, "stu_inact", "STU-IN1", isActive: false);
        await factory.SeedUserAsync(noProfileStudent, "stu_noprof", UserRoles.Student, isActive: true);

        using var inactiveClient = factory.CreateAuthenticatedClient(inactiveStudent, UserRoles.Student);
        using var noProfClient = factory.CreateAuthenticatedClient(noProfileStudent, UserRoles.Student);

        var r1 = await inactiveClient.GetAsync("/api/student/requests/req-1/documents/doc-1");
        Assert.Equal(HttpStatusCode.Forbidden, r1.StatusCode);
        Assert.Equal(RequestDocumentErrorCodes.AccountDisabled, (await r1.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        var r2 = await noProfClient.GetAsync("/api/student/requests/req-1/documents/doc-1");
        Assert.Equal(HttpStatusCode.Forbidden, r2.StatusCode);
        Assert.Equal(RequestDocumentErrorCodes.StudentProfileNotFound, (await r2.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);
    }

    [Fact]
    public async Task Student_DownloadWithTamperedTraversalOrMissingPhysicalFile_ReturnsNotFoundWithoutLeakingPath()
    {
        await using var factory = new RequestDocumentsTestWebApplicationFactory();
        var studentId = Guid.NewGuid().ToString();
        await factory.SeedStudentAsync(studentId, "stu_trav", "STU-TR1");
        var reqId = await factory.SeedRequestAsync(studentId, status: RequestConstants.StatusPending);

        var traversalDocId = await factory.SeedDocumentRowAsync(reqId, "../../appsettings.json", RequestConstants.DocumentStatusPending);
        var missingDocId = await factory.SeedDocumentRowAsync(reqId, "uploads/requests/does-not-exist.pdf", RequestConstants.DocumentStatusPending);

        using var client = factory.CreateAuthenticatedClient(studentId, UserRoles.Student);

        var r1 = await client.GetAsync($"/api/student/requests/{reqId}/documents/{traversalDocId}");
        Assert.Equal(HttpStatusCode.NotFound, r1.StatusCode);
        var body1 = await r1.Content.ReadAsStringAsync();
        Assert.DoesNotContain("appsettings", body1, StringComparison.OrdinalIgnoreCase);

        var r2 = await client.GetAsync($"/api/student/requests/{reqId}/documents/{missingDocId}");
        Assert.Equal(HttpStatusCode.NotFound, r2.StatusCode);
        var body2 = await r2.Content.ReadAsStringAsync();
        Assert.DoesNotContain("does-not-exist", body2, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Student_ReplaceDocument_UpdatesExistingRowInPlaceResetsReviewStatusAndDeletesOldFile()
    {
        await using var factory = new RequestDocumentsTestWebApplicationFactory();
        var studentId = Guid.NewGuid().ToString();
        var affairsId = Guid.NewGuid().ToString();
        await factory.SeedStudentAsync(studentId, "stu_rep", "STU-REP1");
        await factory.SeedAffairsAsync(affairsId, "aff_rep", "EMP-REP1");

        var reqId = await factory.SeedRequestAsync(studentId, status: RequestConstants.StatusPending, affairsUserId: affairsId);

        using var studentClient = factory.CreateAuthenticatedClient(studentId, UserRoles.Student);
        using var affairsClient = factory.CreateAuthenticatedClient(affairsId, UserRoles.Affairs);

        // 1. Upload initial PDF
        using var upForm = CreateMultipartFile(MinimalValidPdfBytes, "first.pdf", "application/pdf");
        var upResp = await studentClient.PostAsync($"/api/student/requests/{reqId}/documents", upForm);
        Assert.Equal(HttpStatusCode.Created, upResp.StatusCode);
        var uploaded = await upResp.Content.ReadFromJsonAsync<RequestDocumentUploadResponseDto>(JsonOptions);
        var oldRecord = await factory.ReadDocumentAsync(uploaded!.RequestDocumentId);
        Assert.True(File.Exists(factory.ResolvePhysicalPath(oldRecord!.FileUrl)));

        // 2. Assigned Affairs downloads and rejects the document using its version token (parent request still Pending)
        var dlBeforeReject = await affairsClient.GetAsync($"/api/affairs/requests/{reqId}/documents/{uploaded.RequestDocumentId}");
        Assert.Equal(HttpStatusCode.OK, dlBeforeReject.StatusCode);
        var tokenV1 = dlBeforeReject.Headers.GetValues("X-Document-Version").Single();
        Assert.Equal(uploaded.VersionToken, tokenV1);

        var rejResp = await affairsClient.PutAsJsonAsync(
            $"/api/affairs/requests/{reqId}/documents/{uploaded.RequestDocumentId}/reject",
            new ReviewRequestDocumentDto { VersionToken = tokenV1 });
        Assert.Equal(HttpStatusCode.OK, rejResp.StatusCode);
        Assert.Equal(RequestConstants.DocumentStatusRejected, (await factory.ReadDocumentAsync(uploaded.RequestDocumentId))!.ReviewStatus);

        // 3. Invalid replacement fails safely and keeps old file + old row intact
        using var badRep = CreateMultipartFile(Encoding.UTF8.GetBytes("bad"), "bad.png", "image/png");
        var badResp = await studentClient.PutAsync($"/api/student/requests/{reqId}/documents/{uploaded.RequestDocumentId}", badRep);
        Assert.Equal(HttpStatusCode.BadRequest, badResp.StatusCode);
        Assert.True(File.Exists(factory.ResolvePhysicalPath(oldRecord.FileUrl)));
        Assert.Equal(RequestConstants.DocumentStatusRejected, (await factory.ReadDocumentAsync(uploaded.RequestDocumentId))!.ReviewStatus);

        // 4. Valid replacement with PNG updates the SAME row, resets ReviewStatus to Pending, deletes old PDF
        using var repForm = CreateMultipartFile(MinimalValidPngBytes, "fixed.png", "image/png");
        var repResp = await studentClient.PutAsync($"/api/student/requests/{reqId}/documents/{uploaded.RequestDocumentId}", repForm);
        Assert.Equal(HttpStatusCode.OK, repResp.StatusCode);
        var replaced = await repResp.Content.ReadFromJsonAsync<RequestDocumentUploadResponseDto>(JsonOptions);
        Assert.NotNull(replaced);
        Assert.Equal(uploaded.RequestDocumentId, replaced!.RequestDocumentId);
        Assert.Equal(RequestConstants.DocumentStatusPending, replaced.ReviewStatus);
        Assert.Equal("image/png", replaced.ContentType);
        Assert.True(replaced.ReplacedPrevious);

        // Still exactly 1 DB row and 1 physical file (old PDF deleted, new PNG present)
        Assert.Equal(1, await factory.CountDocumentsForRequestAsync(reqId));
        var newRecord = await factory.ReadDocumentAsync(uploaded.RequestDocumentId);
        Assert.NotEqual(oldRecord.FileUrl, newRecord!.FileUrl);
        Assert.False(File.Exists(factory.ResolvePhysicalPath(oldRecord.FileUrl)));
        Assert.True(File.Exists(factory.ResolvePhysicalPath(newRecord.FileUrl)));
        Assert.Single(factory.ListStoredFiles());

        // Download now returns the replacement PNG bytes
        var dlResp = await studentClient.GetAsync($"/api/student/requests/{reqId}/documents/{uploaded.RequestDocumentId}");
        Assert.Equal(HttpStatusCode.OK, dlResp.StatusCode);
        Assert.Equal("image/png", dlResp.Content.Headers.ContentType?.MediaType);
        Assert.Equal(MinimalValidPngBytes, await dlResp.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task Affairs_ClaimOwnershipEnforcement_DownloadApproveRejectAndParentStatusPreservation()
    {
        await using var factory = new RequestDocumentsTestWebApplicationFactory();
        var studentId = Guid.NewGuid().ToString();
        var affairsA = Guid.NewGuid().ToString();
        var affairsB = Guid.NewGuid().ToString();
        var inactiveAffairs = Guid.NewGuid().ToString();
        var noProfileAffairs = Guid.NewGuid().ToString();

        await factory.SeedStudentAsync(studentId, "stu_aff", "STU-AFF1");
        await factory.SeedAffairsAsync(affairsA, "aff_a", "EMP-A1");
        await factory.SeedAffairsAsync(affairsB, "aff_b", "EMP-B1");
        await factory.SeedAffairsAsync(inactiveAffairs, "aff_inact", "EMP-IN1", isActive: false);
        await factory.SeedUserAsync(noProfileAffairs, "aff_noprof", UserRoles.Affairs, isActive: true);

        var reqId = await factory.SeedRequestAsync(studentId, status: RequestConstants.StatusPending, affairsUserId: null);

        using var studentClient = factory.CreateAuthenticatedClient(studentId, UserRoles.Student);
        using var clientA = factory.CreateAuthenticatedClient(affairsA, UserRoles.Affairs);
        using var clientB = factory.CreateAuthenticatedClient(affairsB, UserRoles.Affairs);
        using var inactiveClient = factory.CreateAuthenticatedClient(inactiveAffairs, UserRoles.Affairs);
        using var noProfClient = factory.CreateAuthenticatedClient(noProfileAffairs, UserRoles.Affairs);

        // Student uploads 2 documents
        using var f1 = CreateMultipartFile(MinimalValidPdfBytes, "doc1.pdf", "application/pdf");
        var doc1 = (await (await studentClient.PostAsync($"/api/student/requests/{reqId}/documents", f1))
            .Content.ReadFromJsonAsync<RequestDocumentUploadResponseDto>(JsonOptions))!;

        using var f2 = CreateMultipartFile(MinimalValidJpegBytes, "doc2.jpg", "image/jpeg");
        var doc2 = (await (await studentClient.PostAsync($"/api/student/requests/{reqId}/documents", f2))
            .Content.ReadFromJsonAsync<RequestDocumentUploadResponseDto>(JsonOptions))!;

        // Inactive & missing-profile Affairs rejected with 403
        Assert.Equal(HttpStatusCode.Forbidden, (await inactiveClient.GetAsync($"/api/affairs/requests/{reqId}/documents/{doc1.RequestDocumentId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await noProfClient.GetAsync($"/api/affairs/requests/{reqId}/documents/{doc1.RequestDocumentId}")).StatusCode);

        // 1. Unclaimed request -> 409 REQUEST_NOT_CLAIMED for download, approve, and reject
        var unclaimDl = await clientA.GetAsync($"/api/affairs/requests/{reqId}/documents/{doc1.RequestDocumentId}");
        Assert.Equal(HttpStatusCode.Conflict, unclaimDl.StatusCode);
        Assert.Equal(RequestDocumentErrorCodes.RequestNotClaimed, (await unclaimDl.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        var unclaimApprove = await clientA.PutAsync($"/api/affairs/requests/{reqId}/documents/{doc1.RequestDocumentId}/approve", null);
        Assert.Equal(HttpStatusCode.Conflict, unclaimApprove.StatusCode);
        Assert.Equal(RequestDocumentErrorCodes.RequestNotClaimed, (await unclaimApprove.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        var unclaimReject = await clientA.PutAsync($"/api/affairs/requests/{reqId}/documents/{doc1.RequestDocumentId}/reject", null);
        Assert.Equal(HttpStatusCode.Conflict, unclaimReject.StatusCode);
        Assert.Equal(RequestDocumentErrorCodes.RequestNotClaimed, (await unclaimReject.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        // 2. Affairs A claims the request using the existing Claim endpoint
        var claimResp = await clientA.PostAsync($"/api/affairs/requests/{reqId}/claim", null);
        Assert.Equal(HttpStatusCode.OK, claimResp.StatusCode);

        // 3. Affairs B (non-assigned) receives 403 NOT_ASSIGNED_EMPLOYEE for download, approve, reject
        var otherDl = await clientB.GetAsync($"/api/affairs/requests/{reqId}/documents/{doc1.RequestDocumentId}");
        Assert.Equal(HttpStatusCode.Forbidden, otherDl.StatusCode);
        Assert.Equal(RequestDocumentErrorCodes.NotAssignedEmployee, (await otherDl.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        var otherApprove = await clientB.PutAsync($"/api/affairs/requests/{reqId}/documents/{doc1.RequestDocumentId}/approve", null);
        Assert.Equal(HttpStatusCode.Forbidden, otherApprove.StatusCode);
        Assert.Equal(RequestDocumentErrorCodes.NotAssignedEmployee, (await otherApprove.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        var otherReject = await clientB.PutAsync($"/api/affairs/requests/{reqId}/documents/{doc1.RequestDocumentId}/reject", null);
        Assert.Equal(HttpStatusCode.Forbidden, otherReject.StatusCode);
        Assert.Equal(RequestDocumentErrorCodes.NotAssignedEmployee, (await otherReject.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        // 4. Assigned Affairs A downloads doc1 securely and obtains opaque VersionToken
        var dlA = await clientA.GetAsync($"/api/affairs/requests/{reqId}/documents/{doc1.RequestDocumentId}");
        Assert.Equal(HttpStatusCode.OK, dlA.StatusCode);
        Assert.Equal("application/pdf", dlA.Content.Headers.ContentType?.MediaType);
        Assert.True(dlA.Headers.TryGetValues("X-Content-Type-Options", out var nosniff));
        Assert.Contains("nosniff", nosniff);
        Assert.True(dlA.Headers.TryGetValues("X-Document-Version", out var doc1VerHeaders));
        var doc1Token = doc1VerHeaders.Single();
        Assert.Equal(doc1.VersionToken, doc1Token);
        Assert.Equal($"\"{doc1Token}\"", dlA.Headers.ETag?.Tag);
        Assert.Equal("attachment", dlA.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Equal(MinimalValidPdfBytes, await dlA.Content.ReadAsByteArrayAsync());

        // 5. Assigned Affairs A approves doc1 (JSON body) and rejects doc2 (X-Document-Version header)
        var approveDoc1 = await clientA.PutAsJsonAsync(
            $"/api/affairs/requests/{reqId}/documents/{doc1.RequestDocumentId}/approve",
            new ReviewRequestDocumentDto { VersionToken = doc1Token });
        Assert.Equal(HttpStatusCode.OK, approveDoc1.StatusCode);
        var approvedDto = await approveDoc1.Content.ReadFromJsonAsync<AffairsRequestDocumentDto>(JsonOptions);
        Assert.Equal(RequestConstants.DocumentStatusApproved, approvedDto!.ReviewStatus);
        Assert.Equal(doc1Token, approvedDto.VersionToken);

        using var rejDoc2Msg = new HttpRequestMessage(HttpMethod.Put, $"/api/affairs/requests/{reqId}/documents/{doc2.RequestDocumentId}/reject");
        rejDoc2Msg.Headers.Add("X-Document-Version", doc2.VersionToken);
        var rejectDoc2 = await clientA.SendAsync(rejDoc2Msg);
        Assert.Equal(HttpStatusCode.OK, rejectDoc2.StatusCode);
        var rejectedDto = await rejectDoc2.Content.ReadFromJsonAsync<AffairsRequestDocumentDto>(JsonOptions);
        Assert.Equal(RequestConstants.DocumentStatusRejected, rejectedDto!.ReviewStatus);

        // Parent request MUST still be Pending with RejectionReason = null!
        var parentReq = await factory.ReadRequestAsync(reqId);
        Assert.Equal(RequestConstants.StatusPending, parentReq!.Status);
        Assert.Null(parentReq.RejectionReason);

        // 6. Re-reviewing already Approved or Rejected document returns 409 INVALID_DOCUMENT_TRANSITION
        var reRejectDoc1 = await clientA.PutAsJsonAsync(
            $"/api/affairs/requests/{reqId}/documents/{doc1.RequestDocumentId}/reject",
            new ReviewRequestDocumentDto { VersionToken = doc1Token });
        Assert.Equal(HttpStatusCode.Conflict, reRejectDoc1.StatusCode);
        Assert.Equal(RequestDocumentErrorCodes.InvalidDocumentTransition, (await reRejectDoc1.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        var reApproveDoc2 = await clientA.PutAsJsonAsync(
            $"/api/affairs/requests/{reqId}/documents/{doc2.RequestDocumentId}/approve",
            new ReviewRequestDocumentDto { VersionToken = doc2.VersionToken });
        Assert.Equal(HttpStatusCode.Conflict, reApproveDoc2.StatusCode);
        Assert.Equal(RequestDocumentErrorCodes.InvalidDocumentTransition, (await reApproveDoc2.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        // 7. Upload a 3rd Pending doc, then finalize parent request via existing Approve endpoint
        using var f3 = CreateMultipartFile(MinimalValidPngBytes, "doc3.png", "image/png");
        var doc3 = (await (await studentClient.PostAsync($"/api/student/requests/{reqId}/documents", f3))
            .Content.ReadFromJsonAsync<RequestDocumentUploadResponseDto>(JsonOptions))!;

        var approveParent = await clientA.PutAsync($"/api/affairs/requests/{reqId}/approve", null);
        Assert.Equal(HttpStatusCode.OK, approveParent.StatusCode);

        // Reviewing doc3 on finalized parent request returns 409 REQUEST_NOT_PENDING
        var reviewAfterFinalize = await clientA.PutAsJsonAsync(
            $"/api/affairs/requests/{reqId}/documents/{doc3.RequestDocumentId}/approve",
            new ReviewRequestDocumentDto { VersionToken = doc3.VersionToken });
        Assert.Equal(HttpStatusCode.Conflict, reviewAfterFinalize.StatusCode);
        Assert.Equal(RequestDocumentErrorCodes.RequestNotPending, (await reviewAfterFinalize.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        // Assigned Affairs A can still download doc3 for audit on finalized request
        var auditDl = await clientA.GetAsync($"/api/affairs/requests/{reqId}/documents/{doc3.RequestDocumentId}");
        Assert.Equal(HttpStatusCode.OK, auditDl.StatusCode);
        Assert.Equal(MinimalValidPngBytes, await auditDl.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task Student_ReplacePolicyByReviewStatus_AllowsNullPendingRejectedAndForbidsApproved()
    {
        await using var factory = new RequestDocumentsTestWebApplicationFactory();
        var studentId = Guid.NewGuid().ToString();
        var affairsId = Guid.NewGuid().ToString();
        await factory.SeedStudentAsync(studentId, "stu_pol", "STU-POL1");
        await factory.SeedAffairsAsync(affairsId, "aff_pol", "EMP-POL1");
        var reqId = await factory.SeedRequestAsync(studentId, RequestConstants.StatusPending, affairsId);

        using var studentClient = factory.CreateAuthenticatedClient(studentId, UserRoles.Student);
        using var affairsClient = factory.CreateAuthenticatedClient(affairsId, UserRoles.Affairs);

        // 1. Upload doc A (Pending) -> replace allowed -> approve -> replace MUST fail with 409 DOCUMENT_ALREADY_APPROVED
        using var upA = CreateMultipartFile(MinimalValidPdfBytes, "a.pdf", "application/pdf");
        var docA = (await (await studentClient.PostAsync($"/api/student/requests/{reqId}/documents", upA))
            .Content.ReadFromJsonAsync<RequestDocumentUploadResponseDto>(JsonOptions))!;

        using var repPending = CreateMultipartFile(MinimalValidPngBytes, "a2.png", "image/png");
        var repPendingResp = await studentClient.PutAsync($"/api/student/requests/{reqId}/documents/{docA.RequestDocumentId}", repPending);
        Assert.Equal(HttpStatusCode.OK, repPendingResp.StatusCode);
        var docAReplaced = (await repPendingResp.Content.ReadFromJsonAsync<RequestDocumentUploadResponseDto>(JsonOptions))!;
        var approvedFileUrlBeforeAttempt = (await factory.ReadDocumentAsync(docA.RequestDocumentId))!.FileUrl;

        var approveA = await affairsClient.PutAsJsonAsync(
            $"/api/affairs/requests/{reqId}/documents/{docA.RequestDocumentId}/approve",
            new ReviewRequestDocumentDto { VersionToken = docAReplaced.VersionToken });
        Assert.Equal(HttpStatusCode.OK, approveA.StatusCode);

        // Attempt to replace Approved doc -> 409 DOCUMENT_ALREADY_APPROVED, original file & DB row preserved!
        using var repApproved = CreateMultipartFile(MinimalValidJpegBytes, "a3.jpg", "image/jpeg");
        var repApprovedResp = await studentClient.PutAsync($"/api/student/requests/{reqId}/documents/{docA.RequestDocumentId}", repApproved);
        Assert.Equal(HttpStatusCode.Conflict, repApprovedResp.StatusCode);
        Assert.Equal(
            RequestDocumentErrorCodes.DocumentAlreadyApproved,
            (await repApprovedResp.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        var afterBlocked = await factory.ReadDocumentAsync(docA.RequestDocumentId);
        Assert.Equal(RequestConstants.DocumentStatusApproved, afterBlocked!.ReviewStatus);
        Assert.Equal(approvedFileUrlBeforeAttempt, afterBlocked.FileUrl);
        Assert.True(File.Exists(factory.ResolvePhysicalPath(approvedFileUrlBeforeAttempt)));
        Assert.Single(factory.ListStoredFiles());

        // 2. Document with NULL ReviewStatus -> replace allowed, resets to Pending
        var nullStatusDocId = await factory.SeedDocumentRowAsync(reqId, "uploads/requests/legacy-null.pdf", reviewStatus: null);
        using var repNull = CreateMultipartFile(MinimalValidPdfBytes, "nullfix.pdf", "application/pdf");
        var repNullResp = await studentClient.PutAsync($"/api/student/requests/{reqId}/documents/{nullStatusDocId}", repNull);
        Assert.Equal(HttpStatusCode.OK, repNullResp.StatusCode);
        var repNullDto = (await repNullResp.Content.ReadFromJsonAsync<RequestDocumentUploadResponseDto>(JsonOptions))!;
        Assert.Equal(RequestConstants.DocumentStatusPending, repNullDto.ReviewStatus);
    }

    [Fact]
    public async Task Affairs_VersionTokenVerification_PreventsBlindReviewAndRejectsMissingInvalidOrStaleTokens()
    {
        await using var factory = new RequestDocumentsTestWebApplicationFactory();
        var studentId = Guid.NewGuid().ToString();
        var affairsId = Guid.NewGuid().ToString();
        await factory.SeedStudentAsync(studentId, "stu_ver", "STU-VER1");
        await factory.SeedAffairsAsync(affairsId, "aff_ver", "EMP-VER1");
        var reqId = await factory.SeedRequestAsync(studentId, RequestConstants.StatusPending, affairsId);

        using var studentClient = factory.CreateAuthenticatedClient(studentId, UserRoles.Student);
        using var affairsClient = factory.CreateAuthenticatedClient(affairsId, UserRoles.Affairs);

        // Upload V1
        using var f1 = CreateMultipartFile(MinimalValidPdfBytes, "v1.pdf", "application/pdf");
        var v1 = (await (await studentClient.PostAsync($"/api/student/requests/{reqId}/documents", f1))
            .Content.ReadFromJsonAsync<RequestDocumentUploadResponseDto>(JsonOptions))!;

        // 1. Missing token (no body, no header) -> 400 VERSION_TOKEN_REQUIRED
        var noToken = await affairsClient.PutAsync($"/api/affairs/requests/{reqId}/documents/{v1.RequestDocumentId}/approve", null);
        Assert.Equal(HttpStatusCode.BadRequest, noToken.StatusCode);
        Assert.Equal(RequestDocumentErrorCodes.VersionTokenRequired, (await noToken.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        // 2. Empty JSON body -> 400 VERSION_TOKEN_REQUIRED
        var emptyBody = await affairsClient.PutAsJsonAsync(
            $"/api/affairs/requests/{reqId}/documents/{v1.RequestDocumentId}/reject",
            new ReviewRequestDocumentDto { VersionToken = "   " });
        Assert.Equal(HttpStatusCode.BadRequest, emptyBody.StatusCode);
        Assert.Equal(RequestDocumentErrorCodes.VersionTokenRequired, (await emptyBody.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        // 3. Invalid token format -> 400 INVALID_VERSION_TOKEN
        var badToken = await affairsClient.PutAsJsonAsync(
            $"/api/affairs/requests/{reqId}/documents/{v1.RequestDocumentId}/approve",
            new ReviewRequestDocumentDto { VersionToken = "not-a-valid-sha256-token" });
        Assert.Equal(HttpStatusCode.BadRequest, badToken.StatusCode);
        Assert.Equal(RequestDocumentErrorCodes.InvalidVersionToken, (await badToken.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        // 4. Affairs downloads V1 and captures T1
        var dlV1 = await affairsClient.GetAsync($"/api/affairs/requests/{reqId}/documents/{v1.RequestDocumentId}");
        Assert.Equal(HttpStatusCode.OK, dlV1.StatusCode);
        var t1 = dlV1.Headers.GetValues("X-Document-Version").Single();
        Assert.Equal(v1.VersionToken, t1);

        // 5. Student performs two rapid replacements (within the same second!) -> V2 (T2) and V3 (T3)
        using var f2 = CreateMultipartFile(MinimalValidPngBytes, "v2.png", "image/png");
        var v2 = (await (await studentClient.PutAsync($"/api/student/requests/{reqId}/documents/{v1.RequestDocumentId}", f2))
            .Content.ReadFromJsonAsync<RequestDocumentUploadResponseDto>(JsonOptions))!;
        var t2 = v2.VersionToken;
        Assert.NotEqual(t1, t2);

        using var f3 = CreateMultipartFile(MinimalValidJpegBytes, "v3.jpg", "image/jpeg");
        var v3 = (await (await studentClient.PutAsync($"/api/student/requests/{reqId}/documents/{v1.RequestDocumentId}", f3))
            .Content.ReadFromJsonAsync<RequestDocumentUploadResponseDto>(JsonOptions))!;
        var t3 = v3.VersionToken;
        Assert.NotEqual(t2, t3);
        Assert.NotEqual(t1, t3);

        // 6. Submitting stale T1 or T2 returns 409 DOCUMENT_VERSION_CHANGED and keeps ReviewStatus = Pending
        foreach (var staleToken in new[] { t1, t2 })
        {
            var staleApprove = await affairsClient.PutAsJsonAsync(
                $"/api/affairs/requests/{reqId}/documents/{v1.RequestDocumentId}/approve",
                new ReviewRequestDocumentDto { VersionToken = staleToken });
            Assert.Equal(HttpStatusCode.Conflict, staleApprove.StatusCode);
            Assert.Equal(
                RequestDocumentErrorCodes.DocumentVersionChanged,
                (await staleApprove.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);
        }

        Assert.Equal(RequestConstants.DocumentStatusPending, (await factory.ReadDocumentAsync(v1.RequestDocumentId))!.ReviewStatus);

        // 7. Affairs downloads V3 -> receives T3 -> approves using If-Match header -> 200 OK
        var dlV3 = await affairsClient.GetAsync($"/api/affairs/requests/{reqId}/documents/{v1.RequestDocumentId}");
        Assert.Equal(HttpStatusCode.OK, dlV3.StatusCode);
        var downloadedT3 = dlV3.Headers.GetValues("X-Document-Version").Single();
        Assert.Equal(t3, downloadedT3);

        using var ifMatchApprove = new HttpRequestMessage(HttpMethod.Put, $"/api/affairs/requests/{reqId}/documents/{v1.RequestDocumentId}/approve");
        ifMatchApprove.Headers.Add("If-Match", $"\"{downloadedT3}\"");
        var finalApprove = await affairsClient.SendAsync(ifMatchApprove);
        Assert.Equal(HttpStatusCode.OK, finalApprove.StatusCode);
        Assert.Equal(RequestConstants.DocumentStatusApproved, (await factory.ReadDocumentAsync(v1.RequestDocumentId))!.ReviewStatus);
    }

    [Fact]
    public async Task ConcurrentReplaceAndReview_InMemorySerialized_NeverApprovesUninspectedVersionOrOverwritesApproved()
    {
        await using var factory = new RequestDocumentsTestWebApplicationFactory();
        var studentId = Guid.NewGuid().ToString();
        var affairsId = Guid.NewGuid().ToString();
        await factory.SeedStudentAsync(studentId, "stu_race", "STU-RC1");
        await factory.SeedAffairsAsync(affairsId, "aff_race", "EMP-RC1");
        var reqId = await factory.SeedRequestAsync(studentId, RequestConstants.StatusPending, affairsId);

        using var studentClient = factory.CreateAuthenticatedClient(studentId, UserRoles.Student);
        using var affairsClient = factory.CreateAuthenticatedClient(affairsId, UserRoles.Affairs);

        // Race 1: Concurrent Replace (PDF->PNG) vs Approve (with PDF token T1)
        using var f1 = CreateMultipartFile(MinimalValidPdfBytes, "r1.pdf", "application/pdf");
        var doc1 = (await (await studentClient.PostAsync($"/api/student/requests/{reqId}/documents", f1))
            .Content.ReadFromJsonAsync<RequestDocumentUploadResponseDto>(JsonOptions))!;

        using var rep1Form = CreateMultipartFile(MinimalValidPngBytes, "r1v2.png", "image/png");
        var tRep1 = studentClient.PutAsync($"/api/student/requests/{reqId}/documents/{doc1.RequestDocumentId}", rep1Form);
        var tApp1 = affairsClient.PutAsJsonAsync(
            $"/api/affairs/requests/{reqId}/documents/{doc1.RequestDocumentId}/approve",
            new ReviewRequestDocumentDto { VersionToken = doc1.VersionToken });
        var pair1 = await Task.WhenAll(tRep1, tApp1);

        var db1 = (await factory.ReadDocumentAsync(doc1.RequestDocumentId))!;
        if (pair1[0].StatusCode == HttpStatusCode.OK)
        {
            // Replace won -> Approve MUST fail with 409 DOCUMENT_VERSION_CHANGED and PNG stays Pending!
            Assert.Equal(HttpStatusCode.Conflict, pair1[1].StatusCode);
            Assert.Equal(RequestDocumentErrorCodes.DocumentVersionChanged, (await pair1[1].Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);
            Assert.EndsWith(".png", db1.FileUrl, StringComparison.Ordinal);
            Assert.Equal(RequestConstants.DocumentStatusPending, db1.ReviewStatus);
        }
        else
        {
            // Approve won -> Replace MUST fail with 409 DOCUMENT_ALREADY_APPROVED and PDF stays Approved!
            Assert.Equal(HttpStatusCode.OK, pair1[1].StatusCode);
            Assert.Equal(HttpStatusCode.Conflict, pair1[0].StatusCode);
            Assert.Equal(RequestDocumentErrorCodes.DocumentAlreadyApproved, (await pair1[0].Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);
            Assert.EndsWith(".pdf", db1.FileUrl, StringComparison.Ordinal);
            Assert.Equal(RequestConstants.DocumentStatusApproved, db1.ReviewStatus);
        }

        // Race 2: Concurrent Replace (PDF->PNG) vs Reject (with PDF token T1)
        using var f2 = CreateMultipartFile(MinimalValidPdfBytes, "r2.pdf", "application/pdf");
        var doc2 = (await (await studentClient.PostAsync($"/api/student/requests/{reqId}/documents", f2))
            .Content.ReadFromJsonAsync<RequestDocumentUploadResponseDto>(JsonOptions))!;

        using var rep2Form = CreateMultipartFile(MinimalValidPngBytes, "r2v2.png", "image/png");
        var tRep2 = studentClient.PutAsync($"/api/student/requests/{reqId}/documents/{doc2.RequestDocumentId}", rep2Form);
        var tRej2 = affairsClient.PutAsJsonAsync(
            $"/api/affairs/requests/{reqId}/documents/{doc2.RequestDocumentId}/reject",
            new ReviewRequestDocumentDto { VersionToken = doc2.VersionToken });
        var pair2 = await Task.WhenAll(tRep2, tRej2);

        var db2 = (await factory.ReadDocumentAsync(doc2.RequestDocumentId))!;
        if (pair2[1].StatusCode == HttpStatusCode.Conflict)
        {
            // Replace won -> Reject MUST fail with 409 DOCUMENT_VERSION_CHANGED and PNG stays Pending!
            Assert.Equal(HttpStatusCode.OK, pair2[0].StatusCode);
            Assert.Equal(RequestDocumentErrorCodes.DocumentVersionChanged, (await pair2[1].Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);
            Assert.EndsWith(".png", db2.FileUrl, StringComparison.Ordinal);
            Assert.Equal(RequestConstants.DocumentStatusPending, db2.ReviewStatus);
        }
        else
        {
            // Reject won -> Replace on Rejected doc succeeds and resets PNG to Pending!
            Assert.Equal(HttpStatusCode.OK, pair2[1].StatusCode);
            Assert.Equal(HttpStatusCode.OK, pair2[0].StatusCode);
            Assert.EndsWith(".png", db2.FileUrl, StringComparison.Ordinal);
            Assert.Equal(RequestConstants.DocumentStatusPending, db2.ReviewStatus);
        }
    }

    private static MultipartFormDataContent CreateMultipartFile(byte[] bytes, string fileName, string contentType)
    {
        var content = new MultipartFormDataContent();
        var fileContent = new ByteArrayContent(bytes);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        content.Add(fileContent, "file", fileName);
        return content;
    }

    private sealed class RequestDocumentsTestWebApplicationFactory : WebApplicationFactory<Program>
    {
        private readonly string _databaseName = $"UniWayReqDocsTests_{Guid.NewGuid():N}";
        private readonly string _storageRoot = Path.Combine(Path.GetTempPath(), $"uniway-reqdocs-ep-{Guid.NewGuid():N}");
        private readonly long _maxFileSizeBytes;
        private readonly int _maxDocumentsPerRequest;

        public RequestDocumentsTestWebApplicationFactory(
            long maxFileSizeBytes = 10_485_760,
            int maxDocumentsPerRequest = 5)
        {
            _maxFileSizeBytes = maxFileSizeBytes;
            _maxDocumentsPerRequest = maxDocumentsPerRequest;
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
            builder.UseSetting("FileStorage:RequestDocuments:RelativeDirectory", "uploads/requests");
            builder.UseSetting("FileStorage:RequestDocuments:MaxFileSizeBytes", _maxFileSizeBytes.ToString());
            builder.UseSetting("FileStorage:RequestDocuments:MaxDocumentsPerRequest", _maxDocumentsPerRequest.ToString());
            builder.UseSetting("FileStorage:RequestDocuments:RootPath", _storageRoot);

            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Jwt:Secret"] = TestJwtSecret,
                    ["Jwt:Issuer"] = "UniWay",
                    ["Jwt:Audience"] = "UniWayClients",
                    ["Jwt:AccessTokenMinutes"] = "15",
                    ["SeedDevAccounts"] = "false",
                    ["FileStorage:RequestDocuments:RelativeDirectory"] = "uploads/requests",
                    ["FileStorage:RequestDocuments:MaxFileSizeBytes"] = _maxFileSizeBytes.ToString(),
                    ["FileStorage:RequestDocuments:MaxDocumentsPerRequest"] = _maxDocumentsPerRequest.ToString(),
                    ["FileStorage:RequestDocuments:RootPath"] = _storageRoot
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

        public HttpClient CreateAuthenticatedClient(string userId, string role)
        {
            using var scope = Services.CreateScope();
            var jwtService = scope.ServiceProvider.GetRequiredService<IJwtTokenService>();
            var token = jwtService.GenerateAccessToken(userId, role).Token;

            var client = CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return client;
        }

        public async Task SeedUserAsync(string userId, string username, string role, bool isActive = true)
        {
            using var scope = Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<UniWayDbContext>();
            db.Users.Add(new User
            {
                UserId = userId,
                FullName = $"User {username}",
                Username = username,
                Email = $"{username}@uniway.local",
                PasswordHash = "unused-test-hash",
                Role = role,
                IsActive = isActive
            });
            await db.SaveChangesAsync();
        }

        public async Task SeedAdminAsync(string userId, string username)
        {
            await SeedUserAsync(userId, username, UserRoles.Admin, isActive: true);
            using var scope = Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<UniWayDbContext>();
            db.Admins.Add(new Admin { AdminUserId = userId });
            await db.SaveChangesAsync();
        }

        public async Task SeedStudentAsync(string userId, string username, string studentCode, bool isActive = true)
        {
            await SeedUserAsync(userId, username, UserRoles.Student, isActive);
            using var scope = Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<UniWayDbContext>();
            db.Students.Add(new Student { StudentUserId = userId });
            db.FacultyStudents.Add(new FacultyStudent
            {
                FacultyStudentUserId = userId,
                StudentCode = studentCode,
                StudentAcademic = "2"
            });
            await db.SaveChangesAsync();
        }

        public async Task SeedAffairsAsync(string userId, string username, string employeeNumber, bool isActive = true)
        {
            await SeedUserAsync(userId, username, UserRoles.Affairs, isActive);
            using var scope = Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<UniWayDbContext>();
            db.StudentAffairs.Add(new StudentAffair
            {
                AffairsUserId = userId,
                EmployeeNumber = employeeNumber
            });
            await db.SaveChangesAsync();
        }

        public async Task<string> SeedRequestAsync(
            string studentUserId,
            string status = RequestConstants.StatusPending,
            string? affairsUserId = null)
        {
            var reqId = Guid.NewGuid().ToString();
            using var scope = Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<UniWayDbContext>();
            db.Requests.Add(new Request
            {
                RequestId = reqId,
                TrackingCode = $"REQ-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}",
                TypeName = "Enrollment Certificate",
                Details = "Test request",
                Price = null,
                Status = status,
                CreatedAt = DateTime.UtcNow
            });
            db.RequestReviews.Add(new RequestReview
            {
                RequestId = reqId,
                FacultyStudentUserId = studentUserId,
                AffairsUserId = affairsUserId
            });
            await db.SaveChangesAsync();
            return reqId;
        }

        public async Task<string> SeedDocumentRowAsync(string requestId, string fileUrl, string? reviewStatus)
        {
            var docId = Guid.NewGuid().ToString();
            using var scope = Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<UniWayDbContext>();
            db.RequestDocuments.Add(new RequestDocument
            {
                RequestDocumentId = docId,
                RequestId = requestId,
                FileUrl = fileUrl,
                ReviewStatus = reviewStatus,
                UploadedAt = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
            return docId;
        }

        public async Task<RequestDocument?> ReadDocumentAsync(string documentId)
        {
            using var scope = Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<UniWayDbContext>();
            return await db.RequestDocuments.AsNoTracking().SingleOrDefaultAsync(d => d.RequestDocumentId == documentId);
        }

        public async Task<Request?> ReadRequestAsync(string requestId)
        {
            using var scope = Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<UniWayDbContext>();
            return await db.Requests.AsNoTracking().SingleOrDefaultAsync(r => r.RequestId == requestId);
        }

        public async Task<int> CountDocumentsForRequestAsync(string requestId)
        {
            using var scope = Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<UniWayDbContext>();
            return await db.RequestDocuments.CountAsync(d => d.RequestId == requestId);
        }

        public string ResolvePhysicalPath(string relativePath)
            => Path.GetFullPath(Path.Combine(_storageRoot, relativePath.Replace('/', Path.DirectorySeparatorChar)));

        public string[] ListStoredFiles()
        {
            var dir = Path.Combine(_storageRoot, "uploads", "requests");
            return Directory.Exists(dir) ? Directory.GetFiles(dir, "*", SearchOption.AllDirectories) : [];
        }

        public override async ValueTask DisposeAsync()
        {
            await base.DisposeAsync();
            try
            {
                if (Directory.Exists(_storageRoot))
                {
                    Directory.Delete(_storageRoot, recursive: true);
                }
            }
            catch
            {
                // Best-effort temp cleanup.
            }
        }
    }
}
