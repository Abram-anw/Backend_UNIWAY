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
using UniWay.Application.Features.Admin;
using UniWay.Application.Features.Admin.DTOs;
using UniWay.Application.Features.Authentication.Interfaces;
using UniWay.Domain.Common;
using UniWay.Domain.Enums;
using UniWay.Infrastructure.Persistence.Context;
using UniWay.Infrastructure.Persistence.Entities;
using Xunit;
using ProgramEntity = UniWay.Infrastructure.Persistence.Entities.Program;

namespace UniWay.Tests;

public sealed class AdminReadEndpointsTests
{
    private const string TestJwtSecret = "UniWay-Test-Only-Signing-Secret-Key-At-Least-32-Chars!";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private static readonly string[] AllAdminReadRoutes =
    [
        "/api/admin/students",
        "/api/admin/requests",
        "/api/admin/admissions/applications",
        "/api/admin/courses"
    ];

    [Fact]
    public async Task AllFourEndpoints_Unauthenticated_ReturnUnauthorized()
    {
        await using var factory = new AdminReadTestWebApplicationFactory();
        using var client = factory.CreateClient();

        foreach (var route in AllAdminReadRoutes)
        {
            var resp = await client.GetAsync(route);
            Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
        }
    }

    [Theory]
    [InlineData(UserRoles.Student)]
    [InlineData(UserRoles.Doctor)]
    [InlineData(UserRoles.DoctorAdmin)]
    [InlineData(UserRoles.Affairs)]
    [InlineData(UserRoles.Control)]
    public async Task AllFourEndpoints_NonAdminRoles_ReturnForbidden(string role)
    {
        await using var factory = new AdminReadTestWebApplicationFactory();
        var userId = Guid.NewGuid().ToString();
        await factory.SeedAsync(db =>
        {
            db.Users.Add(CreateUser(userId, $"user_{role}", $"User {role}", $"{role}@uniway.test", role, null, $"NID-{role}", true));
        });

        using var client = factory.CreateAuthenticatedClient(userId, role);

        foreach (var route in AllAdminReadRoutes)
        {
            var resp = await client.GetAsync(route);
            Assert.Equal(HttpStatusCode.Forbidden, resp.StatusCode);
        }
    }

    [Fact]
    public async Task AllFourEndpoints_LiveDbValidation_RejectsDisabledDemotedAndDeletedAdmins()
    {
        await using var factory = new AdminReadTestWebApplicationFactory();
        var disabledAdminId = Guid.NewGuid().ToString();
        var demotedAdminId = Guid.NewGuid().ToString();
        var deletedAdminId = Guid.NewGuid().ToString();

        await factory.SeedAsync(db =>
        {
            db.Users.Add(CreateUser(disabledAdminId, "admin_disabled", "Disabled Admin", "dis@uniway.test", UserRoles.Admin, null, "NID-DIS-1", false));
            db.Users.Add(CreateUser(demotedAdminId, "admin_demoted", "Demoted Admin", "dem@uniway.test", UserRoles.Doctor, null, "NID-DEM-1", true));
        });

        using var disabledClient = factory.CreateAuthenticatedClient(disabledAdminId, UserRoles.Admin);
        using var demotedClient = factory.CreateAuthenticatedClient(demotedAdminId, UserRoles.Admin);
        using var deletedClient = factory.CreateAuthenticatedClient(deletedAdminId, UserRoles.Admin);

        foreach (var route in AllAdminReadRoutes)
        {
            var disResp = await disabledClient.GetAsync(route);
            Assert.Equal(HttpStatusCode.Forbidden, disResp.StatusCode);
            Assert.Equal(AdminReadErrorCodes.AccountDisabled, (await disResp.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

            var demResp = await demotedClient.GetAsync(route);
            Assert.Equal(HttpStatusCode.Forbidden, demResp.StatusCode);
            Assert.Equal(AdminReadErrorCodes.Forbidden, (await demResp.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

            var delResp = await deletedClient.GetAsync(route);
            Assert.Equal(HttpStatusCode.Unauthorized, delResp.StatusCode);
            Assert.Equal(AdminReadErrorCodes.UserNotFound, (await delResp.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);
        }
    }

    [Fact]
    public async Task GetAllStudents_Admin_ReturnsActiveAndInactiveStudentsAndExcludesNonStudentsAndApplicants()
    {
        await using var factory = new AdminReadTestWebApplicationFactory();
        var adminId = Guid.NewGuid().ToString();
        var doctorId = Guid.NewGuid().ToString();
        var activeStudentId = Guid.NewGuid().ToString();
        var inactiveStudentId = Guid.NewGuid().ToString();
        var noHistoryStudentId = Guid.NewGuid().ToString();
        var applicantId = Guid.NewGuid().ToString();

        await factory.SeedAsync(db =>
        {
            db.Users.Add(CreateUser(adminId, "admin01", "UNIWAY Admin", "admin@uniway.test", UserRoles.Admin, null, "NID-ADM-01", true));
            db.Users.Add(CreateUser(doctorId, "doctor01", "Dr. Khaled", "doc@uniway.test", UserRoles.Doctor, null, "NID-DOC-01", true));
            db.Doctors.Add(new Doctor { DoctorUserId = doctorId, DoctorCode = "DOC-01", IsAdvisor = true, Specialization = "CS" });
            db.Programs.Add(new ProgramEntity { ProgramId = "PROG-CS", ProgramName = "Computer Science", DoctorUserId = doctorId });
            db.Programs.Add(new ProgramEntity { ProgramId = "PROG-AI", ProgramName = "Artificial Intelligence", DoctorUserId = doctorId });

            // Active student with academic history + academic record PDF
            db.Users.Add(CreateUser(activeStudentId, "stu01", "Ali Hassan", "ali@uniway.test", UserRoles.Student, "01011112222", "30501011234567", true));
            db.Students.Add(new Student { StudentUserId = activeStudentId });
            db.FacultyStudents.Add(new FacultyStudent
            {
                FacultyStudentUserId = activeStudentId,
                StudentCode = "STU-001",
                StudentAcademic = "3",
                AdmissionDate = new DateOnly(2023, 9, 1),
                AcademicRecordPath = "uploads/academic-records/private.pdf"
            });
            db.StudentAcademicHistories.Add(new StudentAcademicHistory
            {
                HistoryId = "H1",
                FacultyStudentUserId = activeStudentId,
                ProgramId = "PROG-AI",
                AcademicYear = "2024/2025",
                StartDate = new DateOnly(2024, 9, 1),
                EndDate = new DateOnly(2025, 6, 30)
            });
            db.StudentAcademicHistories.Add(new StudentAcademicHistory
            {
                HistoryId = "H2",
                FacultyStudentUserId = activeStudentId,
                ProgramId = "PROG-CS",
                AcademicYear = "2026/2027",
                StartDate = new DateOnly(2026, 9, 1),
                EndDate = null
            });

            // Inactive student (must still be included)
            db.Users.Add(CreateUser(inactiveStudentId, "stu02", "Nour Adel", "nour@uniway.test", UserRoles.Student, "01122223333", "30502021234567", false));
            db.Students.Add(new Student { StudentUserId = inactiveStudentId });
            db.FacultyStudents.Add(new FacultyStudent
            {
                FacultyStudentUserId = inactiveStudentId,
                StudentCode = "STU-002",
                StudentAcademic = "4",
                AdmissionDate = new DateOnly(2022, 9, 1)
            });

            // Student account without FacultyStudents record yet (still returned without hiding)
            db.Users.Add(CreateUser(noHistoryStudentId, "stu03", "Sami Youssef", null, UserRoles.Student, null, "30503031234567", true));
            db.Students.Add(new Student { StudentUserId = noHistoryStudentId });

            // High school applicant_student (excluded from /api/admin/students)
            db.Users.Add(new User
            {
                UserId = applicantId,
                FullName = "Applicant Only",
                NationalId = "30604041234567",
                Role = UserRoles.ApplicantStudent,
                IsActive = false,
                CreatedAt = DateTime.UtcNow
            });
            db.Students.Add(new Student { StudentUserId = applicantId });
            db.Applicants.Add(new Applicant { ApplicantUserId = applicantId });
        });

        using var adminClient = factory.CreateAuthenticatedClient(adminId, UserRoles.Admin);
        var resp = await adminClient.GetAsync("/api/admin/students");
        var rawJson = await resp.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.DoesNotContain("HASHED-VALUE", rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("30501011234567", rawJson, StringComparison.Ordinal);
        Assert.DoesNotContain("private.pdf", rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Applicant Only", rawJson, StringComparison.Ordinal);
        Assert.DoesNotContain("Dr. Khaled", rawJson, StringComparison.Ordinal);

        var students = JsonSerializer.Deserialize<List<AdminStudentListItemDto>>(rawJson, JsonOptions);
        Assert.NotNull(students);
        Assert.Equal(3, students.Count);

        var ali = Assert.Single(students, s => s.UserId == activeStudentId);
        Assert.Equal("Ali Hassan", ali.FullName);
        Assert.Equal("STU-001", ali.StudentCode);
        Assert.Equal("Computer Science", ali.Department);
        Assert.Equal(3, ali.StudentAcademic);
        Assert.Equal("2026/2027", ali.AcademicYear);
        Assert.Equal("01011112222", ali.PhoneNumber);
        Assert.True(ali.HasAcademicRecord);
        Assert.True(ali.IsActive);
        Assert.Equal("Active", ali.Status);

        var nour = Assert.Single(students, s => s.UserId == inactiveStudentId);
        Assert.Equal("STU-002", nour.StudentCode);
        Assert.Equal(4, nour.StudentAcademic);
        Assert.Null(nour.Department);
        Assert.Null(nour.AcademicYear);
        Assert.False(nour.HasAcademicRecord);
        Assert.False(nour.IsActive);
        Assert.Equal("Inactive", nour.Status);

        var sami = Assert.Single(students, s => s.UserId == noHistoryStudentId);
        Assert.Null(sami.StudentCode);
        Assert.Null(sami.Department);
        Assert.Null(sami.AcademicYear);
        Assert.Null(sami.PhoneNumber);
    }

    [Fact]
    public async Task GetAllRequests_Admin_ReturnsPendingApprovedAndRejectedRequestsWithoutFiltering()
    {
        await using var factory = new AdminReadTestWebApplicationFactory();
        var adminId = Guid.NewGuid().ToString();
        var affairsId = Guid.NewGuid().ToString();
        var studentId = Guid.NewGuid().ToString();

        await factory.SeedAsync(db =>
        {
            db.Users.Add(CreateUser(adminId, "admin_req", "Admin", "admin_req@uniway.test", UserRoles.Admin, null, "NID-AR-1", true));

            db.Users.Add(CreateUser(affairsId, "affairs_req", "Mona Affairs", "affairs_req@uniway.test", UserRoles.Affairs, null, "NID-AF-1", true));
            db.StudentAffairs.Add(new StudentAffair { AffairsUserId = affairsId, EmployeeNumber = "EMP-01", JobTitle = "Officer" });

            db.Users.Add(CreateUser(studentId, "stu_req", "Omar Adel", "omar@uniway.test", UserRoles.Student, null, "30505051234567", true));
            db.Students.Add(new Student { StudentUserId = studentId });
            db.FacultyStudents.Add(new FacultyStudent { FacultyStudentUserId = studentId, StudentCode = "STU-REQ-01", StudentAcademic = "2" });

            // 1. Pending request (unassigned — no RequestReviews row yet)
            db.Requests.Add(new Request
            {
                RequestId = "REQ-1",
                TrackingCode = "TRK-REQ-001",
                TypeName = "Enrollment Proof",
                Status = "Pending",
                Details = "Need Arabic enrollment proof",
                Price = 50.00m,
                CreatedAt = new DateTime(2026, 12, 10, 10, 0, 0, DateTimeKind.Utc)
            });

            // 2. Approved request with review & 2 documents
            db.Requests.Add(new Request
            {
                RequestId = "REQ-2",
                TrackingCode = "TRK-REQ-002",
                TypeName = "Transcript",
                Status = "Approved",
                Price = 100.00m,
                CreatedAt = new DateTime(2026, 12, 11, 10, 0, 0, DateTimeKind.Utc),
                UpdatedAt = new DateTime(2026, 12, 12, 12, 0, 0, DateTimeKind.Utc)
            });
            db.RequestReviews.Add(new RequestReview
            {
                RequestId = "REQ-2",
                FacultyStudentUserId = studentId,
                AffairsUserId = affairsId
            });
            db.RequestDocuments.Add(new RequestDocument
            {
                RequestDocumentId = "RDOC-1",
                RequestId = "REQ-2",
                FileUrl = "uploads/requests/secret-doc-1.pdf",
                ReviewStatus = "Approved",
                UploadedAt = new DateTime(2026, 12, 11, 10, 5, 0, DateTimeKind.Utc)
            });
            db.RequestDocuments.Add(new RequestDocument
            {
                RequestDocumentId = "RDOC-2",
                RequestId = "REQ-2",
                FileUrl = "uploads/requests/secret-doc-2.pdf",
                ReviewStatus = "Approved",
                UploadedAt = new DateTime(2026, 12, 11, 10, 6, 0, DateTimeKind.Utc)
            });

            // 3. Rejected request with rejection reason
            db.Requests.Add(new Request
            {
                RequestId = "REQ-3",
                TrackingCode = "TRK-REQ-003",
                TypeName = "Military Deferment",
                Status = "Rejected",
                RejectionReason = "Missing stamped receipt",
                Price = 25.00m,
                CreatedAt = new DateTime(2026, 12, 12, 10, 0, 0, DateTimeKind.Utc),
                UpdatedAt = new DateTime(2026, 12, 12, 15, 0, 0, DateTimeKind.Utc)
            });
            db.RequestReviews.Add(new RequestReview
            {
                RequestId = "REQ-3",
                FacultyStudentUserId = studentId,
                AffairsUserId = affairsId
            });
        });

        using var adminClient = factory.CreateAuthenticatedClient(adminId, UserRoles.Admin);
        var resp = await adminClient.GetAsync("/api/admin/requests");
        var rawJson = await resp.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.DoesNotContain("secret-doc-1.pdf", rawJson, StringComparison.OrdinalIgnoreCase);

        var requests = JsonSerializer.Deserialize<List<AdminRequestListItemDto>>(rawJson, JsonOptions);
        Assert.NotNull(requests);
        Assert.Equal(3, requests.Count);

        var pending = Assert.Single(requests, r => r.RequestId == "REQ-1");
        Assert.Equal("Pending", pending.Status);
        Assert.Null(pending.StudentUserId);
        Assert.Null(pending.ReviewerUserId);
        Assert.Equal(0, pending.DocumentCount);

        var approved = Assert.Single(requests, r => r.RequestId == "REQ-2");
        Assert.Equal("Approved", approved.Status);
        Assert.Equal(studentId, approved.StudentUserId);
        Assert.Equal("Omar Adel", approved.StudentName);
        Assert.Equal("STU-REQ-01", approved.StudentCode);
        Assert.Equal(affairsId, approved.ReviewerUserId);
        Assert.Equal("Mona Affairs", approved.ReviewerName);
        Assert.Equal(2, approved.DocumentCount);

        var rejected = Assert.Single(requests, r => r.RequestId == "REQ-3");
        Assert.Equal("Rejected", rejected.Status);
        Assert.Equal("Missing stamped receipt", rejected.RejectionReason);
    }

    [Fact]
    public async Task GetAllAdmissionApplications_Admin_ReturnsPendingApprovedAndRejectedApplications()
    {
        await using var factory = new AdminReadTestWebApplicationFactory();
        var adminId = Guid.NewGuid().ToString();
        var affairsId = Guid.NewGuid().ToString();
        var app1User = Guid.NewGuid().ToString();
        var app2User = Guid.NewGuid().ToString();
        var app3User = Guid.NewGuid().ToString();

        await factory.SeedAsync(db =>
        {
            db.Users.Add(CreateUser(adminId, "admin_adm", "Admin", "admin_adm@uniway.test", UserRoles.Admin, null, "NID-AA-1", true));

            db.Users.Add(CreateUser(affairsId, "affairs_adm", "Salma Affairs", "affairs_adm@uniway.test", UserRoles.Affairs, null, "NID-AA-2", true));
            db.StudentAffairs.Add(new StudentAffair { AffairsUserId = affairsId, EmployeeNumber = "EMP-ADM-01", JobTitle = "Officer" });

            SeedAdmission(db, app1User, "APP-1", "Applicant Pending", "30701011234567", "UNI-2026-PEND0001", AdmissionConstants.StatusPending, AdmissionConstants.DocumentStatusPending, null);
            SeedAdmission(db, app2User, "APP-2", "Applicant Approved", "30702021234567", "UNI-2026-APPR0002", AdmissionConstants.StatusApproved, AdmissionConstants.DocumentStatusApproved, affairsId);
            SeedAdmission(db, app3User, "APP-3", "Applicant Rejected", "30703031234567", "UNI-2026-REJC0003", AdmissionConstants.StatusRejected, AdmissionConstants.DocumentStatusRejected, affairsId);
        });

        using var adminClient = factory.CreateAuthenticatedClient(adminId, UserRoles.Admin);
        var resp = await adminClient.GetAsync("/api/admin/admissions/applications");
        var rawJson = await resp.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.DoesNotContain("30701011234567", rawJson, StringComparison.Ordinal);
        Assert.DoesNotContain("uploads/", rawJson, StringComparison.OrdinalIgnoreCase);

        var applications = JsonSerializer.Deserialize<List<AdminAdmissionApplicationListItemDto>>(rawJson, JsonOptions);
        Assert.NotNull(applications);
        Assert.Equal(3, applications.Count);

        var pending = Assert.Single(applications, a => a.ApplicationId == "APP-1");
        Assert.Equal(AdmissionConstants.StatusPending, pending.Status);
        Assert.False(pending.IsClaimed);
        Assert.Null(pending.ReviewerUserId);
        Assert.True(pending.HasNominationCard);

        var approved = Assert.Single(applications, a => a.ApplicationId == "APP-2");
        Assert.Equal(AdmissionConstants.StatusApproved, approved.Status);
        Assert.True(approved.IsClaimed);
        Assert.Equal(affairsId, approved.ReviewerUserId);
        Assert.Equal("Salma Affairs", approved.ReviewerName);

        var rejected = Assert.Single(applications, a => a.ApplicationId == "APP-3");
        Assert.Equal(AdmissionConstants.StatusRejected, rejected.Status);
        Assert.Equal(AdmissionConstants.DocumentStatusRejected, rejected.DocumentReviewStatus);
        Assert.True(rejected.IsClaimed);
    }

    [Fact]
    public async Task GetAllCourses_Admin_ReturnsAllCoursesRegardlessOfOfferingsOrDoctorAssignment()
    {
        await using var factory = new AdminReadTestWebApplicationFactory();
        var adminId = Guid.NewGuid().ToString();

        await factory.SeedAsync(db =>
        {
            db.Users.Add(CreateUser(adminId, "admin_crs", "Admin", "admin_crs@uniway.test", UserRoles.Admin, null, "NID-CRS-1", true));

            // Course with 2 offerings (no assigned doctor)
            db.Courses.Add(new Course
            {
                CourseId = "CRS-1",
                CourseCode = "COMP 101",
                CourseName = "Introduction to Computer Science",
                BelongTo = "CS",
                CreditHours = 3.0m,
                Oral = 10.00m,
                Coursework = 20.00m,
                Final = 60.00m,
                Lab = 10.00m
            });
            db.CourseOfferings.Add(new CourseOffering { OfferingId = "OFF-1", CourseId = "CRS-1", DoctorUserId = null, Term = "Term 1" });
            db.CourseOfferings.Add(new CourseOffering { OfferingId = "OFF-2", CourseId = "CRS-1", DoctorUserId = null, Term = "Term 2" });

            // Course with 0 offerings and nullable fields
            db.Courses.Add(new Course
            {
                CourseId = "CRS-2",
                CourseCode = "MATH 204",
                CourseName = "Linear Algebra",
                BelongTo = null,
                CreditHours = 3.0m,
                Oral = null,
                Coursework = 30.00m,
                Final = 70.00m,
                Lab = null
            });
        });

        using var adminClient = factory.CreateAuthenticatedClient(adminId, UserRoles.Admin);
        var resp = await adminClient.GetAsync("/api/admin/courses");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);

        var courses = await resp.Content.ReadFromJsonAsync<List<AdminCourseListItemDto>>(JsonOptions);
        Assert.NotNull(courses);
        Assert.Equal(2, courses.Count);

        var comp = Assert.Single(courses, c => c.CourseId == "CRS-1");
        Assert.Equal("COMP 101", comp.CourseCode);
        Assert.Equal("Introduction to Computer Science", comp.CourseName);
        Assert.Equal("CS", comp.BelongTo);
        Assert.Equal(3.0m, comp.CreditHours);
        Assert.Equal(10.00m, comp.Oral);
        Assert.Equal(20.00m, comp.Coursework);
        Assert.Equal(60.00m, comp.Final);
        Assert.Equal(10.00m, comp.Lab);
        Assert.Equal(2, comp.OfferingsCount);

        var math = Assert.Single(courses, c => c.CourseId == "CRS-2");
        Assert.Equal("MATH 204", math.CourseCode);
        Assert.Null(math.BelongTo);
        Assert.Null(math.Oral);
        Assert.Null(math.Lab);
        Assert.Equal(0, math.OfferingsCount);
    }

    private static void SeedAdmission(
        UniWayDbContext db,
        string applicantUserId,
        string applicationId,
        string fullName,
        string nationalId,
        string trackingCode,
        string status,
        string docStatus,
        string? reviewerUserId)
    {
        db.Users.Add(new User
        {
            UserId = applicantUserId,
            FullName = fullName,
            NationalId = nationalId,
            Role = UserRoles.ApplicantStudent,
            IsActive = false,
            CreatedAt = DateTime.UtcNow
        });
        db.Students.Add(new Student { StudentUserId = applicantUserId });
        db.Applicants.Add(new Applicant { ApplicantUserId = applicantUserId });
        db.ApplicantApplications.Add(new ApplicantApplication
        {
            ApplicationId = applicationId,
            ApplicantUserId = applicantUserId,
            TrackingCode = trackingCode,
            Status = status,
            SubmittedAt = DateTime.UtcNow
        });
        db.ApplicationDocuments.Add(new ApplicationDocument
        {
            ApplicationDocumentId = $"DOC-{applicationId}",
            ApplicationId = applicationId,
            DocumentType = AdmissionConstants.NominationCardDocumentType,
            FileUrl = $"uploads/admissions/nomination-cards/{applicationId}.pdf",
            ReviewStatus = docStatus,
            UploadedAt = DateTime.UtcNow
        });

        if (reviewerUserId is not null)
        {
            db.ApplicationReviews.Add(new ApplicationReview
            {
                ApplicationId = applicationId,
                ApplicantUserId = applicantUserId,
                ReviewerUserId = reviewerUserId
            });
        }
    }

    private static User CreateUser(
        string userId,
        string username,
        string fullName,
        string? email,
        string role,
        string? phone,
        string nationalId,
        bool isActive) => new()
    {
        UserId = userId,
        Username = username,
        FullName = fullName,
        Email = email,
        Role = role,
        Phone = phone,
        NationalId = nationalId,
        PasswordHash = "HASHED-VALUE-NEVER-EXPOSED",
        IsActive = isActive,
        CreatedAt = DateTime.UtcNow
    };

    private sealed class AdminReadTestWebApplicationFactory : WebApplicationFactory<Program>
    {
        private readonly string _databaseName = $"UniWayAdminReadTests_{Guid.NewGuid():N}";

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("Jwt:Secret", TestJwtSecret);
            builder.UseSetting("Jwt:Issuer", "UniWay");
            builder.UseSetting("Jwt:Audience", "UniWayClients");
            builder.UseSetting("Jwt:AccessTokenMinutes", "15");
            builder.UseSetting("RefreshToken:LifetimeDays", "30");
            builder.UseSetting("SeedDevAccounts", "false");

            builder.ConfigureAppConfiguration((_, configBuilder) =>
            {
                configBuilder.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Jwt:Secret"] = TestJwtSecret,
                    ["Jwt:Issuer"] = "UniWay",
                    ["Jwt:Audience"] = "UniWayClients",
                    ["Jwt:AccessTokenMinutes"] = "15",
                    ["RefreshToken:LifetimeDays"] = "30",
                    ["SeedDevAccounts"] = "false"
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

        public HttpClient CreateAuthenticatedClient(string userId, string role)
        {
            using var scope = Services.CreateScope();
            var jwtService = scope.ServiceProvider.GetRequiredService<IJwtTokenService>();
            var token = jwtService.GenerateAccessToken(userId, role).Token;

            var client = CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return client;
        }
    }
}
