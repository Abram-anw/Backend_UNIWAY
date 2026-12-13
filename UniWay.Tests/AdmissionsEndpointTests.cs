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
using UniWay.Application.Features.Admissions;
using UniWay.Application.Features.Admissions.Applications.DTOs;
using UniWay.Application.Features.Admissions.Tracking.DTOs;
using UniWay.Application.Features.Authentication.DTOs;
using UniWay.Application.Features.Authentication.Interfaces;
using UniWay.Domain.Common;
using UniWay.Domain.Enums;
using UniWay.Infrastructure.Persistence.Context;
using UniWay.Infrastructure.Persistence.Entities;
using Xunit;

namespace UniWay.Tests;

public sealed class AdmissionsEndpointTests
{
    private const string TestJwtSecret = "UniWay-Test-Only-Signing-Secret-Key-At-Least-32-Chars!";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private static readonly byte[] MinimalValidPdfBytes =
        "%PDF-1.4\n1 0 obj\n<< /Type /Catalog >>\nendobj\ntrailer\n<< /Root 1 0 R >>\n%%EOF\n"u8.ToArray();

    private static readonly byte[] MinimalValidPngBytes =
        [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52];

    [Fact]
    public async Task Submit_ValidAnonymousApplication_CreatesExpectedRecordsOnlyAndPreventsLogin()
    {
        await using var factory = new AdmissionsTestWebApplicationFactory();
        using var anonymousClient = factory.CreateClient();

        using var form = CreateSubmissionForm("أحمد محمد علي", "30501011234567", MinimalValidPdfBytes, "../../nomination.pdf", "application/pdf");
        var response = await anonymousClient.PostAsync("/api/admissions/applications", form);
        var rawJson = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.DoesNotContain("30501011234567", rawJson, StringComparison.Ordinal);
        Assert.DoesNotContain("uploads/", rawJson, StringComparison.OrdinalIgnoreCase);

        var submitted = JsonSerializer.Deserialize<SubmitAdmissionApplicationResponseDto>(rawJson, JsonOptions);
        Assert.NotNull(submitted);
        Assert.StartsWith("UNI-", submitted.TrackingCode, StringComparison.Ordinal);
        Assert.Equal(AdmissionConstants.StatusPending, submitted.Status);
        Assert.False(string.IsNullOrWhiteSpace(submitted.StatusMessageAr));

        // Inspect persisted records directly.
        await factory.VerifyDatabaseAsync(async db =>
        {
            var user = await db.Users.SingleAsync(u => u.NationalId == "30501011234567");
            Assert.Equal("أحمد محمد علي", user.FullName);
            Assert.Equal(UserRoles.ApplicantStudent, user.Role);
            Assert.False(user.IsActive);
            Assert.Null(user.Username);
            Assert.Null(user.Email);
            Assert.Null(user.PasswordHash);

            Assert.True(await db.Students.AnyAsync(s => s.StudentUserId == user.UserId));
            Assert.True(await db.Applicants.AnyAsync(a => a.ApplicantUserId == user.UserId));
            Assert.False(await db.FacultyStudents.AnyAsync(fs => fs.FacultyStudentUserId == user.UserId));
            Assert.False(await db.ApplicationReviews.AnyAsync());

            var app = await db.ApplicantApplications.SingleAsync(a => a.ApplicationId == submitted.ApplicationId);
            Assert.Equal(user.UserId, app.ApplicantUserId);
            Assert.Equal(AdmissionConstants.StatusPending, app.Status);
            Assert.Equal(submitted.TrackingCode, app.TrackingCode);

            var doc = await db.ApplicationDocuments.SingleAsync(d => d.ApplicationId == app.ApplicationId);
            Assert.Equal(AdmissionConstants.NominationCardDocumentType, doc.DocumentType);
            Assert.Equal(AdmissionConstants.DocumentStatusPending, doc.ReviewStatus);
            Assert.Null(doc.RejectionReason);
            Assert.StartsWith("uploads/admissions/nomination-cards/", doc.FileUrl, StringComparison.Ordinal);
            Assert.False(Path.IsPathRooted(doc.FileUrl));
            Assert.True(File.Exists(factory.ResolvePhysicalPath(doc.FileUrl)));
        });

        // Verify applicant_student is NOT a login role and cannot log in.
        Assert.False(UserRoles.IsKnown(UserRoles.ApplicantStudent));
        var loginResp = await anonymousClient.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            LoginIdentifier = "30501011234567",
            Password = "AnyPassword123!"
        });
        Assert.Equal(HttpStatusCode.Unauthorized, loginResp.StatusCode);
    }

    [Fact]
    public async Task Submit_DuplicateNationalId_ReturnsConflictPermanentlyEvenAfterRejection()
    {
        await using var factory = new AdmissionsTestWebApplicationFactory();
        var affairsId = Guid.NewGuid().ToString();
        await factory.SeedAffairsAsync(affairsId, "affairs_dup", "EMP-AFF-DUP");

        using var anonymousClient = factory.CreateClient();
        using var form1 = CreateSubmissionForm("سارة محمود حسن", "30602021234567", MinimalValidPngBytes, "card.png", "image/png");
        var firstResp = await anonymousClient.PostAsync("/api/admissions/applications", form1);
        Assert.Equal(HttpStatusCode.Created, firstResp.StatusCode);
        var firstDto = await firstResp.Content.ReadFromJsonAsync<SubmitAdmissionApplicationResponseDto>(JsonOptions);
        Assert.NotNull(firstDto);

        // Duplicate while Pending -> 409 Conflict and no extra file created.
        using var formDupPending = CreateSubmissionForm("سارة محمود حسن", "30602021234567", MinimalValidPngBytes, "card2.png", "image/png");
        var dupPendingResp = await anonymousClient.PostAsync("/api/admissions/applications", formDupPending);
        Assert.Equal(HttpStatusCode.Conflict, dupPendingResp.StatusCode);
        var dupProblem = await dupPendingResp.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions);
        Assert.Equal(AdmissionErrorCodes.DuplicateNationalId, dupProblem?.Title);
        Assert.Single(factory.ListStoredFiles());

        // Claim and reject application via Affairs.
        using var affairsClient = factory.CreateAuthenticatedClient(affairsId, UserRoles.Affairs);
        var claimResp = await affairsClient.PostAsync($"/api/affairs/admissions/applications/{firstDto.ApplicationId}/claim", null);
        Assert.Equal(HttpStatusCode.OK, claimResp.StatusCode);

        var rejectResp = await affairsClient.PostAsync($"/api/affairs/admissions/applications/{firstDto.ApplicationId}/reject", null);
        Assert.Equal(HttpStatusCode.OK, rejectResp.StatusCode);

        // Duplicate AFTER Rejection -> STILL permanently blocked with 409 Conflict.
        using var formDupRejected = CreateSubmissionForm("سارة محمود حسن", "30602021234567", MinimalValidPngBytes, "card3.png", "image/png");
        var dupRejectedResp = await anonymousClient.PostAsync("/api/admissions/applications", formDupRejected);
        Assert.Equal(HttpStatusCode.Conflict, dupRejectedResp.StatusCode);
        Assert.Single(factory.ListStoredFiles());
    }

    [Fact]
    public async Task Track_ReturnsSafeStatusForPendingApprovedRejectedAnd404ForUnknown()
    {
        await using var factory = new AdmissionsTestWebApplicationFactory();
        var affairsId = Guid.NewGuid().ToString();
        await factory.SeedAffairsAsync(affairsId, "affairs_trk", "EMP-AFF-TRK");

        using var anonymousClient = factory.CreateClient();
        using var form = CreateSubmissionForm("يوسف إبراهيم", "30703031234567", MinimalValidPdfBytes, "card.pdf", "application/pdf");
        var submitResp = await anonymousClient.PostAsync("/api/admissions/applications", form);
        Assert.Equal(HttpStatusCode.Created, submitResp.StatusCode);
        var submitted = await submitResp.Content.ReadFromJsonAsync<SubmitAdmissionApplicationResponseDto>(JsonOptions);
        Assert.NotNull(submitted);

        // 1. Track while Pending (also verify lowercase input is normalized).
        var pendingTrack = await anonymousClient.GetAsync($"/api/admissions/applications/track/{submitted.TrackingCode.ToLowerInvariant()}");
        var pendingJson = await pendingTrack.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, pendingTrack.StatusCode);
        Assert.DoesNotContain("30703031234567", pendingJson, StringComparison.Ordinal);
        Assert.DoesNotContain("uploads/", pendingJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("userId", pendingJson, StringComparison.OrdinalIgnoreCase);

        var pendingDto = JsonSerializer.Deserialize<ApplicationTrackingDto>(pendingJson, JsonOptions);
        Assert.NotNull(pendingDto);
        Assert.Equal(AdmissionConstants.StatusPending, pendingDto.Status);
        Assert.Null(pendingDto.DocumentRejectionReason);

        // 2. Claim application, reject document with reason, then reject application -> track still returns 200 OK with document rejection reason.
        using var affairsClient = factory.CreateAuthenticatedClient(affairsId, UserRoles.Affairs);
        var claimResp = await affairsClient.PostAsync(
            $"/api/affairs/admissions/applications/{submitted.ApplicationId}/claim", null);
        Assert.Equal(HttpStatusCode.OK, claimResp.StatusCode);

        var docRejectResp = await affairsClient.PostAsJsonAsync(
            $"/api/affairs/admissions/applications/{submitted.ApplicationId}/document/reject",
            new RejectNominationCardRequest { RejectionReason = "صورة بطاقة الترشيح غير واضحة" });
        Assert.Equal(HttpStatusCode.OK, docRejectResp.StatusCode);

        var appRejectResp = await affairsClient.PostAsync(
            $"/api/affairs/admissions/applications/{submitted.ApplicationId}/reject", null);
        Assert.Equal(HttpStatusCode.OK, appRejectResp.StatusCode);

        var rejectedTrack = await anonymousClient.GetAsync($"/api/admissions/applications/track/{submitted.TrackingCode}");
        Assert.Equal(HttpStatusCode.OK, rejectedTrack.StatusCode);
        var rejectedDto = await rejectedTrack.Content.ReadFromJsonAsync<ApplicationTrackingDto>(JsonOptions);
        Assert.NotNull(rejectedDto);
        Assert.Equal(AdmissionConstants.StatusRejected, rejectedDto.Status);
        Assert.Equal(AdmissionConstants.DocumentStatusRejected, rejectedDto.DocumentReviewStatus);
        Assert.Equal("صورة بطاقة الترشيح غير واضحة", rejectedDto.DocumentRejectionReason);

        // 3. Unknown tracking code -> 404 Not Found.
        var unknownResp = await anonymousClient.GetAsync("/api/admissions/applications/track/UNI-2026-NOTFOUND");
        Assert.Equal(HttpStatusCode.NotFound, unknownResp.StatusCode);
    }

    [Fact]
    public async Task AffairsWorkflow_DocumentReviewAndFinalDecision_CreatesApplicationReviewOnlyOnReviewAndEnforcesImmutability()
    {
        await using var factory = new AdmissionsTestWebApplicationFactory();
        var affairsId = Guid.NewGuid().ToString();
        await factory.SeedAffairsAsync(affairsId, "affairs_rev", "EMP-AFF-REV", "Mona Affairs");

        using var anonymousClient = factory.CreateClient();
        using var form = CreateSubmissionForm("كريم طارق", "30804041234567", MinimalValidPdfBytes, "nomination.pdf", "application/pdf");
        var submitResp = await anonymousClient.PostAsync("/api/admissions/applications", form);
        var submitted = await submitResp.Content.ReadFromJsonAsync<SubmitAdmissionApplicationResponseDto>(JsonOptions);
        Assert.NotNull(submitted);

        using var affairsClient = factory.CreateAuthenticatedClient(affairsId, UserRoles.Affairs);

        // List with status=Pending
        var listResp = await affairsClient.GetAsync("/api/affairs/admissions/applications?status=Pending");
        Assert.Equal(HttpStatusCode.OK, listResp.StatusCode);
        var list = await listResp.Content.ReadFromJsonAsync<List<AdmissionApplicationListItemDto>>(JsonOptions);
        var item = Assert.Single(list!);
        Assert.Equal(submitted.ApplicationId, item.ApplicationId);
        Assert.Equal("كريم طارق", item.FullName);
        Assert.Equal("30804041234567", item.NationalId);
        Assert.False(item.HasAssignedReviewer);
        Assert.False(item.IsClaimed);
        Assert.False(item.IsClaimedByCurrentUser);
        Assert.Null(item.ReviewerUserId);
        Assert.Null(item.ReviewerName);

        // View details before claim -> still no ApplicationReviews record!
        var detailBeforeResp = await affairsClient.GetAsync($"/api/affairs/admissions/applications/{submitted.ApplicationId}");
        Assert.Equal(HttpStatusCode.OK, detailBeforeResp.StatusCode);
        var detailBefore = await detailBeforeResp.Content.ReadFromJsonAsync<AdmissionApplicationDetailDto>(JsonOptions);
        Assert.Null(detailBefore!.ReviewerUserId);
        Assert.False(detailBefore.IsClaimed);
        Assert.False(detailBefore.IsClaimedByCurrentUser);
        Assert.False(detailBefore.CanCurrentUserReview);

        // Securely retrieve Nomination Card document
        var docResp = await affairsClient.GetAsync($"/api/affairs/admissions/applications/{submitted.ApplicationId}/nomination-card");
        Assert.Equal(HttpStatusCode.OK, docResp.StatusCode);
        Assert.Equal("application/pdf", docResp.Content.Headers.ContentType?.MediaType);
        Assert.Equal(MinimalValidPdfBytes, await docResp.Content.ReadAsByteArrayAsync());

        // Claim explicitly -> creates ApplicationReviews with real Affairs reviewer!
        var claimResp = await affairsClient.PostAsync(
            $"/api/affairs/admissions/applications/{submitted.ApplicationId}/claim", null);
        Assert.Equal(HttpStatusCode.OK, claimResp.StatusCode);
        var detailAfterClaim = await claimResp.Content.ReadFromJsonAsync<AdmissionApplicationDetailDto>(JsonOptions);
        Assert.Equal(affairsId, detailAfterClaim!.ReviewerUserId);
        Assert.Equal("Mona Affairs", detailAfterClaim.ReviewerName);
        Assert.True(detailAfterClaim.IsClaimed);
        Assert.True(detailAfterClaim.IsClaimedByCurrentUser);
        Assert.True(detailAfterClaim.CanCurrentUserReview);

        // Approve Nomination Card as assigned reviewer
        var approveDocResp = await affairsClient.PostAsync(
            $"/api/affairs/admissions/applications/{submitted.ApplicationId}/document/approve", null);
        Assert.Equal(HttpStatusCode.OK, approveDocResp.StatusCode);
        var detailAfterDoc = await approveDocResp.Content.ReadFromJsonAsync<AdmissionApplicationDetailDto>(JsonOptions);
        Assert.Equal(AdmissionConstants.DocumentStatusApproved, detailAfterDoc!.NominationCard!.ReviewStatus);
        Assert.Null(detailAfterDoc.NominationCard.RejectionReason);
        Assert.Equal(affairsId, detailAfterDoc.ReviewerUserId);
        Assert.Equal("Mona Affairs", detailAfterDoc.ReviewerName);
        Assert.True(detailAfterDoc.CanCurrentUserReview);

        // Approve Application -> final decision, still NO FacultyStudents record!
        var approveAppResp = await affairsClient.PostAsync(
            $"/api/affairs/admissions/applications/{submitted.ApplicationId}/approve", null);
        Assert.Equal(HttpStatusCode.OK, approveAppResp.StatusCode);
        var approvedDetail = await approveAppResp.Content.ReadFromJsonAsync<AdmissionApplicationDetailDto>(JsonOptions);
        Assert.Equal(AdmissionConstants.StatusApproved, approvedDetail!.Status);
        Assert.False(approvedDetail.CanCurrentUserReview);

        await factory.VerifyDatabaseAsync(async db =>
        {
            var review = await db.ApplicationReviews.SingleAsync();
            Assert.Equal(submitted.ApplicationId, review.ApplicationId);
            Assert.Equal(affairsId, review.ReviewerUserId);

            var app = await db.ApplicantApplications.SingleAsync(a => a.ApplicationId == submitted.ApplicationId);
            Assert.Equal(app.ApplicantUserId, review.ApplicantUserId);
            Assert.False(await db.FacultyStudents.AnyAsync(fs => fs.FacultyStudentUserId == app.ApplicantUserId));
        });

        // Attempting to change final decision (reject after approve) -> 409 Conflict!
        var secondDecisionResp = await affairsClient.PostAsync(
            $"/api/affairs/admissions/applications/{submitted.ApplicationId}/reject", null);
        Assert.Equal(HttpStatusCode.Conflict, secondDecisionResp.StatusCode);
        var secondProblem = await secondDecisionResp.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions);
        Assert.Equal(AdmissionErrorCodes.ApplicationAlreadyDecided, secondProblem?.Title);

        // Attempting to reject document after final decision -> 409 Conflict!
        var lateDocRejectResp = await affairsClient.PostAsJsonAsync(
            $"/api/affairs/admissions/applications/{submitted.ApplicationId}/document/reject",
            new RejectNominationCardRequest { RejectionReason = "Late reason" });
        Assert.Equal(HttpStatusCode.Conflict, lateDocRejectResp.StatusCode);
    }

    [Theory]
    [InlineData(UserRoles.Student)]
    [InlineData(UserRoles.Doctor)]
    [InlineData(UserRoles.DoctorAdmin)]
    [InlineData(UserRoles.Admin)]
    public async Task AffairsEndpoints_DisallowedRoles_ReturnForbidden(string role)
    {
        await using var factory = new AdmissionsTestWebApplicationFactory();
        var userId = Guid.NewGuid().ToString();
        await factory.SeedUserAsync(userId, $"user_{role}", role);

        using var client = factory.CreateAuthenticatedClient(userId, role);
        var appId = Guid.NewGuid().ToString();

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/affairs/admissions/applications")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"/api/affairs/admissions/applications/{appId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"/api/affairs/admissions/applications/{appId}/nomination-card")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync($"/api/affairs/admissions/applications/{appId}/claim", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync($"/api/affairs/admissions/applications/{appId}/document/approve", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync($"/api/affairs/admissions/applications/{appId}/document/reject", new RejectNominationCardRequest { RejectionReason = "Not allowed" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync($"/api/affairs/admissions/applications/{appId}/approve", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync($"/api/affairs/admissions/applications/{appId}/reject", null)).StatusCode);
    }

    [Fact]
    public async Task AffairsEndpoints_Unauthenticated_ReturnUnauthorized()
    {
        await using var factory = new AdmissionsTestWebApplicationFactory();
        using var client = factory.CreateClient();
        var appId = Guid.NewGuid().ToString();

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/affairs/admissions/applications")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync($"/api/affairs/admissions/applications/{appId}/nomination-card")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsync($"/api/affairs/admissions/applications/{appId}/claim", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsync($"/api/affairs/admissions/applications/{appId}/approve", null)).StatusCode);
    }

    [Fact]
    public async Task Claim_PendingApplication_CreatesSingleReviewRecordAndExposesDashboardOwnershipFields()
    {
        await using var factory = new AdmissionsTestWebApplicationFactory();
        var affairsId = Guid.NewGuid().ToString();
        await factory.SeedAffairsAsync(affairsId, "affairs_claim1", "EMP-CLM-001", "Hoda Affairs");

        var submitted = await SubmitSampleApplicationAsync(factory, "عمر خالد", "31001011234567");

        using var affairsClient = factory.CreateAuthenticatedClient(affairsId, UserRoles.Affairs);
        var claimResp = await affairsClient.PostAsync($"/api/affairs/admissions/applications/{submitted.ApplicationId}/claim", null);
        Assert.Equal(HttpStatusCode.OK, claimResp.StatusCode);

        var detail = await claimResp.Content.ReadFromJsonAsync<AdmissionApplicationDetailDto>(JsonOptions);
        Assert.NotNull(detail);
        Assert.True(detail.IsClaimed);
        Assert.True(detail.IsClaimedByCurrentUser);
        Assert.True(detail.CanCurrentUserReview);
        Assert.Equal(affairsId, detail.ReviewerUserId);
        Assert.Equal("Hoda Affairs", detail.ReviewerName);
        Assert.Equal(AdmissionConstants.StatusPending, detail.Status);

        // Verify list endpoint also surfaces claim status and responsible employee for Dashboard.
        var list = await affairsClient.GetFromJsonAsync<List<AdmissionApplicationListItemDto>>("/api/affairs/admissions/applications", JsonOptions);
        var item = Assert.Single(list!);
        Assert.True(item.IsClaimed);
        Assert.True(item.HasAssignedReviewer);
        Assert.True(item.IsClaimedByCurrentUser);
        Assert.Equal(affairsId, item.ReviewerUserId);
        Assert.Equal("Hoda Affairs", item.ReviewerName);

        await factory.VerifyDatabaseAsync(async db =>
        {
            var review = await db.ApplicationReviews.SingleAsync();
            var app = await db.ApplicantApplications.SingleAsync(a => a.ApplicationId == submitted.ApplicationId);
            Assert.Equal(app.ApplicationId, review.ApplicationId);
            Assert.Equal(app.ApplicantUserId, review.ApplicantUserId);
            Assert.Equal(affairsId, review.ReviewerUserId);
        });
    }

    [Fact]
    public async Task Claim_SameEmployeeTwice_IsIdempotentAndDoesNotCreateDuplicateRecord()
    {
        await using var factory = new AdmissionsTestWebApplicationFactory();
        var affairsId = Guid.NewGuid().ToString();
        await factory.SeedAffairsAsync(affairsId, "affairs_idem", "EMP-IDEM-001", "Nadia Affairs");

        var submitted = await SubmitSampleApplicationAsync(factory, "نور الدين سامي", "31002021234567");

        using var affairsClient = factory.CreateAuthenticatedClient(affairsId, UserRoles.Affairs);
        var firstResp = await affairsClient.PostAsync($"/api/affairs/admissions/applications/{submitted.ApplicationId}/claim", null);
        Assert.Equal(HttpStatusCode.OK, firstResp.StatusCode);

        var secondResp = await affairsClient.PostAsync($"/api/affairs/admissions/applications/{submitted.ApplicationId}/claim", null);
        Assert.Equal(HttpStatusCode.OK, secondResp.StatusCode);

        var detail = await secondResp.Content.ReadFromJsonAsync<AdmissionApplicationDetailDto>(JsonOptions);
        Assert.NotNull(detail);
        Assert.Equal(affairsId, detail.ReviewerUserId);
        Assert.True(detail.IsClaimed);
        Assert.True(detail.IsClaimedByCurrentUser);
        Assert.True(detail.CanCurrentUserReview);

        await factory.VerifyDatabaseAsync(async db =>
        {
            var review = await db.ApplicationReviews.SingleAsync();
            Assert.Equal(submitted.ApplicationId, review.ApplicationId);
            Assert.Equal(affairsId, review.ReviewerUserId);
        });
    }

    [Fact]
    public async Task Claim_DifferentEmployeeOnAlreadyClaimedApplication_ReturnsConflictAndHidesSqlDetails()
    {
        await using var factory = new AdmissionsTestWebApplicationFactory();
        var firstAffairsId = Guid.NewGuid().ToString();
        var secondAffairsId = Guid.NewGuid().ToString();
        await factory.SeedAffairsAsync(firstAffairsId, "affairs_first", "EMP-FST-001", "Salma First");
        await factory.SeedAffairsAsync(secondAffairsId, "affairs_second", "EMP-SEC-002", "Tarek Second");

        var submitted = await SubmitSampleApplicationAsync(factory, "مريم حسن", "31003031234567");

        using var firstClient = factory.CreateAuthenticatedClient(firstAffairsId, UserRoles.Affairs);
        using var secondClient = factory.CreateAuthenticatedClient(secondAffairsId, UserRoles.Affairs);

        Assert.Equal(HttpStatusCode.OK, (await firstClient.PostAsync($"/api/affairs/admissions/applications/{submitted.ApplicationId}/claim", null)).StatusCode);

        var conflictResp = await secondClient.PostAsync($"/api/affairs/admissions/applications/{submitted.ApplicationId}/claim", null);
        var rawBody = await conflictResp.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.Conflict, conflictResp.StatusCode);
        Assert.DoesNotContain("SqlException", rawBody, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("UQ_ApplicationReviews", rawBody, StringComparison.OrdinalIgnoreCase);

        var problem = JsonSerializer.Deserialize<ProblemDetails>(rawBody, JsonOptions);
        Assert.Equal(AdmissionErrorCodes.ApplicationAlreadyClaimed, problem?.Title);
        Assert.False(string.IsNullOrWhiteSpace(problem?.Detail));

        // Verify details for second employee reflect claimed state by first employee and disable review.
        var detailForSecond = await secondClient.GetFromJsonAsync<AdmissionApplicationDetailDto>(
            $"/api/affairs/admissions/applications/{submitted.ApplicationId}", JsonOptions);
        Assert.NotNull(detailForSecond);
        Assert.True(detailForSecond.IsClaimed);
        Assert.False(detailForSecond.IsClaimedByCurrentUser);
        Assert.False(detailForSecond.CanCurrentUserReview);
        Assert.Equal(firstAffairsId, detailForSecond.ReviewerUserId);
        Assert.Equal("Salma First", detailForSecond.ReviewerName);

        await factory.VerifyDatabaseAsync(async db =>
        {
            var review = await db.ApplicationReviews.SingleAsync();
            Assert.Equal(firstAffairsId, review.ReviewerUserId);
        });
    }

    [Fact]
    public async Task Claim_ConcurrentAttemptsByTwoEmployees_ExactlyOneSucceedsAndOneGetsConflict()
    {
        await using var factory = new AdmissionsTestWebApplicationFactory();
        var employee1Id = Guid.NewGuid().ToString();
        var employee2Id = Guid.NewGuid().ToString();
        await factory.SeedAffairsAsync(employee1Id, "affairs_conc1", "EMP-CNC-001", "Employee One");
        await factory.SeedAffairsAsync(employee2Id, "affairs_conc2", "EMP-CNC-002", "Employee Two");

        var submitted = await SubmitSampleApplicationAsync(factory, "زياد محمود", "31004041234567");

        using var client1 = factory.CreateAuthenticatedClient(employee1Id, UserRoles.Affairs);
        using var client2 = factory.CreateAuthenticatedClient(employee2Id, UserRoles.Affairs);

        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var task1 = Task.Run(async () =>
        {
            await gate.Task;
            return await client1.PostAsync($"/api/affairs/admissions/applications/{submitted.ApplicationId}/claim", null);
        });

        var task2 = Task.Run(async () =>
        {
            await gate.Task;
            return await client2.PostAsync($"/api/affairs/admissions/applications/{submitted.ApplicationId}/claim", null);
        });

        gate.SetResult();
        var responses = await Task.WhenAll(task1, task2);

        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));

        var conflictResp = responses.Single(r => r.StatusCode == HttpStatusCode.Conflict);
        var problem = await conflictResp.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions);
        Assert.Equal(AdmissionErrorCodes.ApplicationAlreadyClaimed, problem?.Title);

        var okResp = responses.Single(r => r.StatusCode == HttpStatusCode.OK);
        var winnerDetail = await okResp.Content.ReadFromJsonAsync<AdmissionApplicationDetailDto>(JsonOptions);
        Assert.NotNull(winnerDetail);

        await factory.VerifyDatabaseAsync(async db =>
        {
            var review = await db.ApplicationReviews.SingleAsync();
            Assert.Equal(submitted.ApplicationId, review.ApplicationId);
            Assert.Equal(winnerDetail.ReviewerUserId, review.ReviewerUserId);
        });
    }

    [Fact]
    public async Task ReviewActions_OnUnclaimedApplication_ReturnConflictAndDoNotAutoAssign()
    {
        await using var factory = new AdmissionsTestWebApplicationFactory();
        var affairsId = Guid.NewGuid().ToString();
        await factory.SeedAffairsAsync(affairsId, "affairs_unclaimed", "EMP-UNC-001");

        var submitted = await SubmitSampleApplicationAsync(factory, "حبيبة عادل", "31005051234567");

        using var affairsClient = factory.CreateAuthenticatedClient(affairsId, UserRoles.Affairs);

        var docApproveResp = await affairsClient.PostAsync($"/api/affairs/admissions/applications/{submitted.ApplicationId}/document/approve", null);
        Assert.Equal(HttpStatusCode.Conflict, docApproveResp.StatusCode);
        Assert.Equal(AdmissionErrorCodes.ApplicationNotClaimed, (await docApproveResp.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        var docRejectResp = await affairsClient.PostAsJsonAsync(
            $"/api/affairs/admissions/applications/{submitted.ApplicationId}/document/reject",
            new RejectNominationCardRequest { RejectionReason = "صورة غير واضحة" });
        Assert.Equal(HttpStatusCode.Conflict, docRejectResp.StatusCode);
        Assert.Equal(AdmissionErrorCodes.ApplicationNotClaimed, (await docRejectResp.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        var appApproveResp = await affairsClient.PostAsync($"/api/affairs/admissions/applications/{submitted.ApplicationId}/approve", null);
        Assert.Equal(HttpStatusCode.Conflict, appApproveResp.StatusCode);
        Assert.Equal(AdmissionErrorCodes.ApplicationNotClaimed, (await appApproveResp.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        var appRejectResp = await affairsClient.PostAsync($"/api/affairs/admissions/applications/{submitted.ApplicationId}/reject", null);
        Assert.Equal(HttpStatusCode.Conflict, appRejectResp.StatusCode);
        Assert.Equal(AdmissionErrorCodes.ApplicationNotClaimed, (await appRejectResp.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        await factory.VerifyDatabaseAsync(async db =>
        {
            Assert.False(await db.ApplicationReviews.AnyAsync());
            var app = await db.ApplicantApplications.SingleAsync(a => a.ApplicationId == submitted.ApplicationId);
            Assert.Equal(AdmissionConstants.StatusPending, app.Status);
            var doc = await db.ApplicationDocuments.SingleAsync(d => d.ApplicationId == submitted.ApplicationId);
            Assert.Equal(AdmissionConstants.DocumentStatusPending, doc.ReviewStatus);
            Assert.Null(doc.RejectionReason);
        });
    }

    [Fact]
    public async Task DocumentReview_OnlyAssignedEmployeeCanApproveOrReject()
    {
        await using var factory = new AdmissionsTestWebApplicationFactory();
        var ownerId = Guid.NewGuid().ToString();
        var otherId = Guid.NewGuid().ToString();
        await factory.SeedAffairsAsync(ownerId, "affairs_doc_owner", "EMP-DOC-001", "Owner Staff");
        await factory.SeedAffairsAsync(otherId, "affairs_doc_other", "EMP-DOC-002", "Other Staff");

        var submitted = await SubmitSampleApplicationAsync(factory, "ياسمين فؤاد", "31006061234567");

        using var ownerClient = factory.CreateAuthenticatedClient(ownerId, UserRoles.Affairs);
        using var otherClient = factory.CreateAuthenticatedClient(otherId, UserRoles.Affairs);

        Assert.Equal(HttpStatusCode.OK, (await ownerClient.PostAsync($"/api/affairs/admissions/applications/{submitted.ApplicationId}/claim", null)).StatusCode);

        // Other employee cannot approve or reject document -> 403 Forbidden.
        var otherApprove = await otherClient.PostAsync($"/api/affairs/admissions/applications/{submitted.ApplicationId}/document/approve", null);
        Assert.Equal(HttpStatusCode.Forbidden, otherApprove.StatusCode);
        Assert.Equal(AdmissionErrorCodes.NotAssignedReviewer, (await otherApprove.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        var otherReject = await otherClient.PostAsJsonAsync(
            $"/api/affairs/admissions/applications/{submitted.ApplicationId}/document/reject",
            new RejectNominationCardRequest { RejectionReason = "محاولة غير مصرح بها" });
        Assert.Equal(HttpStatusCode.Forbidden, otherReject.StatusCode);
        Assert.Equal(AdmissionErrorCodes.NotAssignedReviewer, (await otherReject.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        // Document remains unchanged until owner acts.
        await factory.VerifyDatabaseAsync(async db =>
        {
            var doc = await db.ApplicationDocuments.SingleAsync(d => d.ApplicationId == submitted.ApplicationId);
            Assert.Equal(AdmissionConstants.DocumentStatusPending, doc.ReviewStatus);
            Assert.Null(doc.RejectionReason);
        });

        // Assigned owner can reject and then approve the document.
        var ownerReject = await ownerClient.PostAsJsonAsync(
            $"/api/affairs/admissions/applications/{submitted.ApplicationId}/document/reject",
            new RejectNominationCardRequest { RejectionReason = "الختم غير ظاهر" });
        Assert.Equal(HttpStatusCode.OK, ownerReject.StatusCode);

        var ownerApprove = await ownerClient.PostAsync($"/api/affairs/admissions/applications/{submitted.ApplicationId}/document/approve", null);
        Assert.Equal(HttpStatusCode.OK, ownerApprove.StatusCode);
    }

    [Fact]
    public async Task FinalDecision_OnlyAssignedEmployeeCanApproveOrReject()
    {
        await using var factory = new AdmissionsTestWebApplicationFactory();
        var ownerId = Guid.NewGuid().ToString();
        var otherId = Guid.NewGuid().ToString();
        await factory.SeedAffairsAsync(ownerId, "affairs_dec_owner", "EMP-DEC-001", "Decision Owner");
        await factory.SeedAffairsAsync(otherId, "affairs_dec_other", "EMP-DEC-002", "Decision Intruder");

        var submitted = await SubmitSampleApplicationAsync(factory, "رامي أشرف", "31007071234567");

        using var ownerClient = factory.CreateAuthenticatedClient(ownerId, UserRoles.Affairs);
        using var otherClient = factory.CreateAuthenticatedClient(otherId, UserRoles.Affairs);

        Assert.Equal(HttpStatusCode.OK, (await ownerClient.PostAsync($"/api/affairs/admissions/applications/{submitted.ApplicationId}/claim", null)).StatusCode);

        var otherApprove = await otherClient.PostAsync($"/api/affairs/admissions/applications/{submitted.ApplicationId}/approve", null);
        Assert.Equal(HttpStatusCode.Forbidden, otherApprove.StatusCode);
        Assert.Equal(AdmissionErrorCodes.NotAssignedReviewer, (await otherApprove.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        var otherReject = await otherClient.PostAsync($"/api/affairs/admissions/applications/{submitted.ApplicationId}/reject", null);
        Assert.Equal(HttpStatusCode.Forbidden, otherReject.StatusCode);
        Assert.Equal(AdmissionErrorCodes.NotAssignedReviewer, (await otherReject.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        await factory.VerifyDatabaseAsync(async db =>
        {
            var app = await db.ApplicantApplications.SingleAsync(a => a.ApplicationId == submitted.ApplicationId);
            Assert.Equal(AdmissionConstants.StatusPending, app.Status);
        });

        // Owner can approve.
        var ownerApprove = await ownerClient.PostAsync($"/api/affairs/admissions/applications/{submitted.ApplicationId}/approve", null);
        Assert.Equal(HttpStatusCode.OK, ownerApprove.StatusCode);
    }

    [Fact]
    public async Task RejectApplication_RetainsAllDataAndReviewRecord_AndCannotBeClaimedAgain()
    {
        await using var factory = new AdmissionsTestWebApplicationFactory();
        var ownerId = Guid.NewGuid().ToString();
        var otherId = Guid.NewGuid().ToString();
        await factory.SeedAffairsAsync(ownerId, "affairs_ret_owner", "EMP-RET-001");
        await factory.SeedAffairsAsync(otherId, "affairs_ret_other", "EMP-RET-002");

        var submitted = await SubmitSampleApplicationAsync(factory, "دينا مصطفى", "31008081234567");

        using var ownerClient = factory.CreateAuthenticatedClient(ownerId, UserRoles.Affairs);
        using var otherClient = factory.CreateAuthenticatedClient(otherId, UserRoles.Affairs);

        Assert.Equal(HttpStatusCode.OK, (await ownerClient.PostAsync($"/api/affairs/admissions/applications/{submitted.ApplicationId}/claim", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await ownerClient.PostAsJsonAsync(
            $"/api/affairs/admissions/applications/{submitted.ApplicationId}/document/reject",
            new RejectNominationCardRequest { RejectionReason = "الاسم غير مطابق" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await ownerClient.PostAsync($"/api/affairs/admissions/applications/{submitted.ApplicationId}/reject", null)).StatusCode);

        // Claiming a decided (Rejected) application returns 409 APPLICATION_ALREADY_DECIDED.
        var ownerReclaim = await ownerClient.PostAsync($"/api/affairs/admissions/applications/{submitted.ApplicationId}/claim", null);
        Assert.Equal(HttpStatusCode.Conflict, ownerReclaim.StatusCode);
        Assert.Equal(AdmissionErrorCodes.ApplicationAlreadyDecided, (await ownerReclaim.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        var otherClaim = await otherClient.PostAsync($"/api/affairs/admissions/applications/{submitted.ApplicationId}/claim", null);
        Assert.Equal(HttpStatusCode.Conflict, otherClaim.StatusCode);
        Assert.Equal(AdmissionErrorCodes.ApplicationAlreadyDecided, (await otherClaim.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        // Verify rejected application, applicant user, document, and review record all remain intact.
        await factory.VerifyDatabaseAsync(async db =>
        {
            var app = await db.ApplicantApplications.SingleAsync(a => a.ApplicationId == submitted.ApplicationId);
            Assert.Equal(AdmissionConstants.StatusRejected, app.Status);

            Assert.True(await db.Users.AnyAsync(u => u.UserId == app.ApplicantUserId && u.NationalId == "31008081234567"));
            Assert.True(await db.Students.AnyAsync(s => s.StudentUserId == app.ApplicantUserId));
            Assert.True(await db.Applicants.AnyAsync(a => a.ApplicantUserId == app.ApplicantUserId));
            Assert.False(await db.FacultyStudents.AnyAsync(fs => fs.FacultyStudentUserId == app.ApplicantUserId));

            var doc = await db.ApplicationDocuments.SingleAsync(d => d.ApplicationId == app.ApplicationId);
            Assert.Equal(AdmissionConstants.DocumentStatusRejected, doc.ReviewStatus);
            Assert.Equal("الاسم غير مطابق", doc.RejectionReason);

            var review = await db.ApplicationReviews.SingleAsync(r => r.ApplicationId == app.ApplicationId);
            Assert.Equal(ownerId, review.ReviewerUserId);
            Assert.Equal(app.ApplicantUserId, review.ApplicantUserId);
        });
    }

    [Fact]
    public async Task Claim_InactiveOrProfilelessOrRoleChangedAffairsUser_IsRejected()
    {
        await using var factory = new AdmissionsTestWebApplicationFactory();
        var inactiveId = Guid.NewGuid().ToString();
        var noProfileId = Guid.NewGuid().ToString();
        var roleChangedId = Guid.NewGuid().ToString();

        await factory.SeedAsync(db =>
        {
            // 1. Inactive affairs account (with valid StudentAffairs profile)
            db.Users.Add(new User
            {
                UserId = inactiveId,
                Username = "affairs_inactive",
                Email = "affairs_inactive@uniway.test",
                FullName = "Inactive Affairs",
                Role = UserRoles.Affairs,
                PasswordHash = "HASHED-VALUE-NEVER-EXPOSED",
                NationalId = "NID-INACT001",
                IsActive = false,
                CreatedAt = DateTime.UtcNow
            });
            db.StudentAffairs.Add(new StudentAffair
            {
                AffairsUserId = inactiveId,
                EmployeeNumber = "EMP-INA-001",
                JobTitle = "Admissions Officer"
            });

            // 2. Active affairs account WITHOUT a StudentAffairs profile row
            db.Users.Add(new User
            {
                UserId = noProfileId,
                Username = "affairs_noprofile",
                Email = "affairs_noprofile@uniway.test",
                FullName = "Profileless Affairs",
                Role = UserRoles.Affairs,
                PasswordHash = "HASHED-VALUE-NEVER-EXPOSED",
                NationalId = "NID-NOPRF001",
                IsActive = true,
                CreatedAt = DateTime.UtcNow
            });

            // 3. Stale JWT with affairs role, but live DB role is doctor
            db.Users.Add(new User
            {
                UserId = roleChangedId,
                Username = "affairs_demoted",
                Email = "affairs_demoted@uniway.test",
                FullName = "Role Changed User",
                Role = UserRoles.Doctor,
                PasswordHash = "HASHED-VALUE-NEVER-EXPOSED",
                NationalId = "NID-DEMOT001",
                IsActive = true,
                CreatedAt = DateTime.UtcNow
            });
        });

        var submitted = await SubmitSampleApplicationAsync(factory, "فارس وليد", "31009091234567");

        using var inactiveClient = factory.CreateAuthenticatedClient(inactiveId, UserRoles.Affairs);
        var inactiveResp = await inactiveClient.PostAsync($"/api/affairs/admissions/applications/{submitted.ApplicationId}/claim", null);
        Assert.Equal(HttpStatusCode.Forbidden, inactiveResp.StatusCode);
        Assert.Equal(AdmissionErrorCodes.AccountDisabled, (await inactiveResp.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        using var noProfileClient = factory.CreateAuthenticatedClient(noProfileId, UserRoles.Affairs);
        var noProfileResp = await noProfileClient.PostAsync($"/api/affairs/admissions/applications/{submitted.ApplicationId}/claim", null);
        Assert.Equal(HttpStatusCode.Forbidden, noProfileResp.StatusCode);
        Assert.Equal(AdmissionErrorCodes.AffairsProfileNotFound, (await noProfileResp.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        using var roleChangedClient = factory.CreateAuthenticatedClient(roleChangedId, UserRoles.Affairs);
        var roleChangedResp = await roleChangedClient.PostAsync($"/api/affairs/admissions/applications/{submitted.ApplicationId}/claim", null);
        Assert.Equal(HttpStatusCode.Forbidden, roleChangedResp.StatusCode);
        Assert.Equal(AdmissionErrorCodes.Forbidden, (await roleChangedResp.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        await factory.VerifyDatabaseAsync(async db =>
        {
            Assert.False(await db.ApplicationReviews.AnyAsync());
        });
    }

    [Fact]
    public async Task Submit_InvalidFileOrOversizedFileOrInvalidNationalId_RejectedWithoutSavingFiles()
    {
        await using var factory = new AdmissionsTestWebApplicationFactory(maxFileSizeBytes: 128);
        using var client = factory.CreateClient();

        // Invalid National ID (not 14 digits)
        using var badNidForm = CreateSubmissionForm("أحمد علي", "12345", MinimalValidPdfBytes, "card.pdf", "application/pdf");
        var badNidResp = await client.PostAsync("/api/admissions/applications", badNidForm);
        Assert.Equal(HttpStatusCode.BadRequest, badNidResp.StatusCode);

        // Disguised fake PDF
        using var fakePdfForm = CreateSubmissionForm("أحمد علي", "30501019999999", Encoding.UTF8.GetBytes("not a pdf"), "fake.pdf", "application/pdf");
        var fakePdfResp = await client.PostAsync("/api/admissions/applications", fakePdfForm);
        Assert.Equal(HttpStatusCode.BadRequest, fakePdfResp.StatusCode);

        // Oversized PDF
        var oversizedBytes = Encoding.ASCII.GetBytes("%PDF-1.4\n" + new string('X', 200) + "\n%%EOF\n");
        using var bigForm = CreateSubmissionForm("أحمد علي", "30501019999999", oversizedBytes, "big.pdf", "application/pdf");
        var bigResp = await client.PostAsync("/api/admissions/applications", bigForm);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, bigResp.StatusCode);

        Assert.Empty(factory.ListStoredFiles());
    }

    [Fact]
    public async Task GetNominationCard_PathTraversalStoredPath_ReturnsNotFound()
    {
        await using var factory = new AdmissionsTestWebApplicationFactory();
        var affairsId = Guid.NewGuid().ToString();
        await factory.SeedAffairsAsync(affairsId, "affairs_trav", "EMP-AFF-TRV");

        var applicantId = Guid.NewGuid().ToString();
        var appId = Guid.NewGuid().ToString();
        await factory.SeedAsync(db =>
        {
            db.Users.Add(new User
            {
                UserId = applicantId,
                FullName = "Traversal Test",
                NationalId = "30905051234567",
                Role = UserRoles.ApplicantStudent,
                IsActive = false,
                CreatedAt = DateTime.UtcNow
            });
            db.Students.Add(new Student { StudentUserId = applicantId });
            db.Applicants.Add(new Applicant { ApplicantUserId = applicantId });
            db.ApplicantApplications.Add(new ApplicantApplication
            {
                ApplicationId = appId,
                ApplicantUserId = applicantId,
                Status = AdmissionConstants.StatusPending,
                TrackingCode = "UNI-2026-TRAV0001",
                SubmittedAt = DateTime.UtcNow
            });
            db.ApplicationDocuments.Add(new ApplicationDocument
            {
                ApplicationDocumentId = Guid.NewGuid().ToString(),
                ApplicationId = appId,
                DocumentType = AdmissionConstants.NominationCardDocumentType,
                FileUrl = "../appsettings.json",
                ReviewStatus = AdmissionConstants.DocumentStatusPending,
                UploadedAt = DateTime.UtcNow
            });
        });

        using var affairsClient = factory.CreateAuthenticatedClient(affairsId, UserRoles.Affairs);
        var resp = await affairsClient.GetAsync($"/api/affairs/admissions/applications/{appId}/nomination-card");
        Assert.Equal(HttpStatusCode.NotFound, resp.StatusCode);
    }

    private static async Task<SubmitAdmissionApplicationResponseDto> SubmitSampleApplicationAsync(
        AdmissionsTestWebApplicationFactory factory,
        string fullName,
        string nationalId)
    {
        using var anonymousClient = factory.CreateClient();
        using var form = CreateSubmissionForm(fullName, nationalId, MinimalValidPdfBytes, "nomination.pdf", "application/pdf");
        var resp = await anonymousClient.PostAsync("/api/admissions/applications", form);
        Assert.Equal(HttpStatusCode.Created, resp.StatusCode);
        var dto = await resp.Content.ReadFromJsonAsync<SubmitAdmissionApplicationResponseDto>(JsonOptions);
        Assert.NotNull(dto);
        return dto;
    }

    private static MultipartFormDataContent CreateSubmissionForm(
        string fullName,
        string nationalId,
        byte[] fileBytes,
        string fileName,
        string contentType)
    {
        var form = new MultipartFormDataContent();
        form.Add(new StringContent(fullName), "fullName");
        form.Add(new StringContent(nationalId), "nationalId");
        var fileContent = new ByteArrayContent(fileBytes);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        form.Add(fileContent, "nominationCard", fileName);
        return form;
    }

    private sealed class AdmissionsTestWebApplicationFactory : WebApplicationFactory<Program>
    {
        private readonly string _databaseName = $"UniWayAdmissionsTests_{Guid.NewGuid():N}";
        private readonly string _tempStorageRoot = Path.Combine(Path.GetTempPath(), $"UniWayAdmissionDocs_{Guid.NewGuid():N}");
        private readonly long _maxFileSizeBytes;

        public AdmissionsTestWebApplicationFactory(long maxFileSizeBytes = 10_485_760)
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
            builder.UseSetting("FileStorage:AdmissionDocuments:RelativeDirectory", "uploads/admissions/nomination-cards");
            builder.UseSetting("FileStorage:AdmissionDocuments:MaxFileSizeBytes", _maxFileSizeBytes.ToString());
            builder.UseSetting("FileStorage:AdmissionDocuments:RootPath", _tempStorageRoot);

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
                    ["FileStorage:AdmissionDocuments:RelativeDirectory"] = "uploads/admissions/nomination-cards",
                    ["FileStorage:AdmissionDocuments:MaxFileSizeBytes"] = _maxFileSizeBytes.ToString(),
                    ["FileStorage:AdmissionDocuments:RootPath"] = _tempStorageRoot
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

        public async Task SeedAsync(Action<UniWayDbContext> action)
        {
            using var scope = Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<UniWayDbContext>();
            action(db);
            await db.SaveChangesAsync();
        }

        public async Task VerifyDatabaseAsync(Func<UniWayDbContext, Task> verifyAction)
        {
            using var scope = Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<UniWayDbContext>();
            await verifyAction(db);
        }

        public Task SeedUserAsync(string userId, string username, string role) => SeedAsync(db =>
        {
            db.Users.Add(new User
            {
                UserId = userId,
                Username = username,
                Email = $"{username}@uniway.test",
                FullName = $"User {username}",
                Role = role,
                PasswordHash = "HASHED-VALUE-NEVER-EXPOSED",
                NationalId = $"NID-{userId[..8]}",
                IsActive = true,
                CreatedAt = DateTime.UtcNow
            });
        });

        public Task SeedAffairsAsync(string userId, string username, string employeeNumber, string? fullName = null) => SeedAsync(db =>
        {
            db.Users.Add(new User
            {
                UserId = userId,
                Username = username,
                Email = $"{username}@uniway.test",
                FullName = fullName ?? $"Affairs {username}",
                Role = UserRoles.Affairs,
                PasswordHash = "HASHED-VALUE-NEVER-EXPOSED",
                NationalId = $"NID-{userId[..8]}",
                IsActive = true,
                CreatedAt = DateTime.UtcNow
            });
            db.StudentAffairs.Add(new StudentAffair
            {
                AffairsUserId = userId,
                EmployeeNumber = employeeNumber,
                JobTitle = "Admissions Officer"
            });
        });

        public string ResolvePhysicalPath(string relativePath)
            => Path.Combine(_tempStorageRoot, relativePath.Replace('/', Path.DirectorySeparatorChar));

        public string[] ListStoredFiles()
        {
            var dir = Path.Combine(_tempStorageRoot, "uploads", "admissions", "nomination-cards");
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
