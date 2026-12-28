using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using UniWay.Application.Common.Interfaces;
using UniWay.Application.Features.Academic.AcademicRecords.Interfaces;
using UniWay.Application.Features.Academic.AcademicRecords.Services;
using UniWay.Application.Features.Admin.Interfaces;
using UniWay.Application.Features.Admin.Services;
using UniWay.Application.Features.Admissions.Applications.Interfaces;
using UniWay.Application.Features.Admissions.Applications.Services;
using UniWay.Application.Features.Admissions.Tracking.Interfaces;
using UniWay.Application.Features.Admissions.Tracking.Services;
using UniWay.Application.Features.Announcements.Interfaces;
using UniWay.Application.Features.Announcements.Services;
using UniWay.Application.Features.Authentication.Interfaces;
using UniWay.Application.Features.Authentication.Services;
using UniWay.Application.Features.Departments.Interfaces;
using UniWay.Application.Features.Departments.Services;
using UniWay.Application.Features.FAQs.Interfaces;
using UniWay.Application.Features.FAQs.Services;
using UniWay.Application.Features.StudentAffairs.Documents.Interfaces;
using UniWay.Application.Features.StudentAffairs.Documents.Services;
using UniWay.Application.Features.StudentAffairs.Requests.Interfaces;
using UniWay.Application.Features.StudentAffairs.Requests.Services;
using UniWay.Application.Features.Students.Interfaces;
using UniWay.Application.Features.Students.Services;
using UniWay.Application.Features.Users.Interfaces;
using UniWay.Application.Features.Users.Services;
using UniWay.Infrastructure.FileStorage;
using UniWay.Infrastructure.Identity;
using UniWay.Infrastructure.Persistence.Context;
using UniWay.Infrastructure.Persistence.Repositories;
using UniWay.Infrastructure.Persistence.Seed;

namespace UniWay.Infrastructure;

/// <summary>
/// Single registration entry point for infrastructure. WebApi will call
/// AddInfrastructure(configuration) in Phase D; implementations never live in Application.
/// </summary>
public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddDbContext<UniWayDbContext>(options =>
            options.UseSqlServer(configuration.GetConnectionString("DefaultConnection")));

        services.Configure<JwtOptions>(configuration.GetSection(JwtOptions.SectionName));
        services.Configure<RefreshTokenOptions>(configuration.GetSection(RefreshTokenOptions.SectionName));
        services.Configure<AcademicRecordStorageOptions>(configuration.GetSection(AcademicRecordStorageOptions.SectionName));
        services.Configure<AdmissionDocumentStorageOptions>(configuration.GetSection(AdmissionDocumentStorageOptions.SectionName));
        services.Configure<RequestDocumentStorageOptions>(configuration.GetSection(RequestDocumentStorageOptions.SectionName));

        services.AddScoped<IUserAccountRepository, UserAccountRepository>();
        services.AddScoped<IUserProfileRepository, UserProfileRepository>();
        services.AddScoped<IAdminUsersRepository, AdminUsersRepository>();
        services.AddScoped<IAdminReadRepository, AdminReadRepository>();
        services.AddScoped<IAdminCourseRepository, AdminCourseRepository>();
        services.AddScoped<IAdminProgramRepository, AdminProgramRepository>();
        services.AddScoped<IAdminDepartmentsRepository, AdminDepartmentsRepository>();
        services.AddScoped<IAcademicRecordRepository, AcademicRecordRepository>();
        services.AddScoped<IAdmissionApplicationRepository, AdmissionApplicationRepository>();
        services.AddScoped<IAnnouncementRepository, AnnouncementRepository>();
        services.AddScoped<IFaqRepository, FaqRepository>();
        services.AddScoped<IRequiredDocumentRepository, RequiredDocumentRepository>();
        services.AddScoped<IRequestDocumentRepository, RequestDocumentRepository>();
        services.AddScoped<IAffairsRequestsRepository, AffairsRequestsRepository>();
        services.AddScoped<IAffairsStudentsRepository, AffairsStudentsRepository>();
        services.AddSingleton<IAcademicRecordFileStorage, LocalAcademicRecordFileStorage>();
        services.AddSingleton<IAdmissionDocumentFileStorage, LocalAdmissionDocumentFileStorage>();
        services.AddSingleton<IRequestDocumentFileStorage, LocalRequestDocumentFileStorage>();
        services.AddScoped<IPasswordHashService, PasswordHashService>();
        services.AddScoped<IJwtTokenService, JwtTokenService>();
        services.AddScoped<IRefreshTokenService, RefreshTokenService>();
        services.AddScoped<IAuthenticationService, AuthenticationService>();
        services.AddScoped<IUserProfileService, UserProfileService>();
        services.AddScoped<IAdminUsersService, AdminUsersService>();
        services.AddScoped<IAdminReadService, AdminReadService>();
        services.AddScoped<IAdminCourseService, AdminCourseService>();
        services.AddScoped<IAdminProgramService, AdminProgramService>();
        services.AddScoped<IAdminDepartmentsService, AdminDepartmentsService>();
        services.AddScoped<IAcademicRecordService, AcademicRecordService>();
        services.AddScoped<IAdmissionApplicationService, AdmissionApplicationService>();
        services.AddScoped<IApplicationTrackingService, ApplicationTrackingService>();
        services.AddScoped<IAnnouncementService, AnnouncementService>();
        services.AddScoped<IFaqService, FaqService>();
        services.AddScoped<IRequiredDocumentService, RequiredDocumentService>();
        services.AddScoped<IRequestDocumentService, RequestDocumentService>();
        services.AddScoped<IAffairsRequestsService, AffairsRequestsService>();
        services.AddScoped<IAffairsStudentsService, AffairsStudentsService>();
        services.AddScoped<IDevAccountSeeder, DevAccountSeeder>();

        return services;
    }
}
