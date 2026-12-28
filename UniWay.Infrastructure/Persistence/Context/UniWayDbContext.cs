using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore;
using UniWay.Domain.Entities.Identity;
using UniWay.Infrastructure.Persistence.Entities;

namespace UniWay.Infrastructure.Persistence.Context;

public partial class UniWayDbContext : DbContext
{
    public UniWayDbContext(DbContextOptions<UniWayDbContext> options)
        : base(options)
    {
    }

    public virtual DbSet<Admin> Admins { get; set; }

    public virtual DbSet<Announcement> Announcements { get; set; }

    public virtual DbSet<Applicant> Applicants { get; set; }

    public virtual DbSet<ApplicantApplication> ApplicantApplications { get; set; }

    public virtual DbSet<ApplicationDocument> ApplicationDocuments { get; set; }

    public virtual DbSet<ApplicationReview> ApplicationReviews { get; set; }

    public virtual DbSet<Conversation> Conversations { get; set; }

    public virtual DbSet<Course> Courses { get; set; }

    public virtual DbSet<CourseOffering> CourseOfferings { get; set; }

    public virtual DbSet<Discussion> Discussions { get; set; }

    public virtual DbSet<Doctor> Doctors { get; set; }

    public virtual DbSet<Enrollment> Enrollments { get; set; }

    public virtual DbSet<FacultyStudent> FacultyStudents { get; set; }

    public virtual DbSet<Faqentry> Faqentries { get; set; }

    public virtual DbSet<Message> Messages { get; set; }

    public virtual DbSet<Notification> Notifications { get; set; }

    public virtual DbSet<OfferingLecture> OfferingLectures { get; set; }

    public virtual DbSet<Program> Programs { get; set; }

    public virtual DbSet<Request> Requests { get; set; }

    public virtual DbSet<RequestDocument> RequestDocuments { get; set; }

    public virtual DbSet<RequestReview> RequestReviews { get; set; }

    public virtual DbSet<RequiredDocument> RequiredDocuments { get; set; }

    public virtual DbSet<Student> Students { get; set; }

    public virtual DbSet<StudentAcademicHistory> StudentAcademicHistories { get; set; }

    public virtual DbSet<StudentAffair> StudentAffairs { get; set; }

    public virtual DbSet<User> Users { get; set; }

    public virtual DbSet<RefreshToken> RefreshTokens { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Admin>(entity =>
        {
            entity.HasKey(e => e.AdminUserId);

            entity.Property(e => e.AdminUserId).HasColumnName("AdminUserID");

            entity.HasOne(d => d.AdminUser).WithOne(p => p.Admin)
                .HasForeignKey<Admin>(d => d.AdminUserId)
                .HasConstraintName("FK_Admins_Users");
        });

        modelBuilder.Entity<Announcement>(entity =>
        {
            entity.HasIndex(e => e.CreatedByUserId, "IX_Announcements_CreatedByUserID");

            entity.Property(e => e.AnnouncementId).HasColumnName("AnnouncementID");
            entity.Property(e => e.CreatedByUserId).HasColumnName("CreatedByUserID");
            entity.Property(e => e.ExpiresAt).HasPrecision(0);
            entity.Property(e => e.PublishedAt).HasPrecision(0);
            entity.Property(e => e.Status).HasMaxLength(50);
            entity.Property(e => e.Title).HasMaxLength(250);

            entity.HasOne(d => d.CreatedByUser).WithMany(p => p.Announcements)
                .HasForeignKey(d => d.CreatedByUserId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Announcements_Users");
        });

        modelBuilder.Entity<Applicant>(entity =>
        {
            entity.HasKey(e => e.ApplicantUserId);

            entity.Property(e => e.ApplicantUserId).HasColumnName("ApplicantUserID");

            entity.HasOne(d => d.ApplicantUser).WithOne(p => p.Applicant)
                .HasForeignKey<Applicant>(d => d.ApplicantUserId)
                .HasConstraintName("FK_Applicants_Students");
        });

        modelBuilder.Entity<ApplicantApplication>(entity =>
        {
            entity.HasKey(e => e.ApplicationId);

            entity.HasIndex(e => e.ApplicantUserId, "UQ_ApplicantApplications_ApplicantUserID").IsUnique();

            entity.HasIndex(e => e.TrackingCode, "UQ_ApplicantApplications_TrackingCode").IsUnique();

            entity.Property(e => e.ApplicationId).HasColumnName("ApplicationID");
            entity.Property(e => e.ApplicantUserId)
                .HasMaxLength(450)
                .HasColumnName("ApplicantUserID");
            entity.Property(e => e.Status).HasMaxLength(50);
            entity.Property(e => e.SubmittedAt)
                .HasPrecision(0)
                .HasDefaultValueSql("(sysutcdatetime())", "DF_ApplicantApplications_SubmittedAt");
            entity.Property(e => e.TrackingCode).HasMaxLength(100);

            entity.HasOne(d => d.ApplicantUser).WithOne(p => p.ApplicantApplication)
                .HasForeignKey<ApplicantApplication>(d => d.ApplicantUserId)
                .OnDelete(DeleteBehavior.NoAction)
                .HasConstraintName("FK_ApplicantApplications_Applicants");
        });

        modelBuilder.Entity<ApplicationDocument>(entity =>
        {
            entity.HasIndex(e => e.ApplicationId, "IX_ApplicationDocuments_ApplicationID");

            entity.Property(e => e.ApplicationDocumentId).HasColumnName("ApplicationDocumentID");
            entity.Property(e => e.ApplicationId)
                .HasMaxLength(450)
                .HasColumnName("ApplicationID");
            entity.Property(e => e.DocumentType).HasMaxLength(100);
            entity.Property(e => e.FileUrl)
                .HasMaxLength(2048)
                .HasColumnName("FileURL");
            entity.Property(e => e.RejectionReason).HasMaxLength(1000);
            entity.Property(e => e.ReviewStatus).HasMaxLength(50);
            entity.Property(e => e.UploadedAt)
                .HasPrecision(0)
                .HasDefaultValueSql("(sysutcdatetime())", "DF_ApplicationDocuments_UploadedAt");

            entity.HasOne(d => d.Application).WithMany(p => p.ApplicationDocuments)
                .HasForeignKey(d => d.ApplicationId)
                .HasConstraintName("FK_ApplicationDocuments_Applications");
        });

        modelBuilder.Entity<ApplicationReview>(entity =>
        {
            entity.HasKey(e => new { e.ApplicationId, e.ApplicantUserId, e.ReviewerUserId });

            entity.HasIndex(e => e.ApplicationId, "UQ_ApplicationReviews_ApplicationID").IsUnique();

            entity.Property(e => e.ApplicationId).HasColumnName("ApplicationID");
            entity.Property(e => e.ApplicantUserId).HasColumnName("ApplicantUserID");
            entity.Property(e => e.ReviewerUserId).HasColumnName("ReviewerUserID");

            entity.HasOne(d => d.ApplicantUser).WithMany(p => p.ApplicationReviews)
                .HasForeignKey(d => d.ApplicantUserId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_ApplicationReviews_Applicants");

            entity.HasOne(d => d.Application).WithMany(p => p.ApplicationReviews)
                .HasForeignKey(d => d.ApplicationId)
                .HasConstraintName("FK_ApplicationReviews_Applications");

            entity.HasOne(d => d.ReviewerUser).WithMany(p => p.ApplicationReviews)
                .HasForeignKey(d => d.ReviewerUserId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_ApplicationReviews_StudentAffairs");
        });

        modelBuilder.Entity<Conversation>(entity =>
        {
            entity.Property(e => e.ConversationId).HasColumnName("ConversationID");
            entity.Property(e => e.ConversationType).HasMaxLength(50);
            entity.Property(e => e.CreatedAt)
                .HasPrecision(0)
                .HasDefaultValueSql("(sysutcdatetime())", "DF_Conversations_CreatedAt");
        });

        modelBuilder.Entity<Course>(entity =>
        {
            entity.HasIndex(e => e.CourseCode, "UQ_Courses_CourseCode").IsUnique();

            entity.Property(e => e.CourseId).HasColumnName("CourseID");
            entity.Property(e => e.BelongTo).HasMaxLength(200);
            entity.Property(e => e.CourseCode).HasMaxLength(50);
            entity.Property(e => e.CourseName).HasMaxLength(200);
            entity.Property(e => e.Coursework).HasColumnType("decimal(6, 2)");
            entity.Property(e => e.CreditHours).HasColumnType("decimal(4, 1)");
            entity.Property(e => e.Final).HasColumnType("decimal(6, 2)");
            entity.Property(e => e.Lab).HasColumnType("decimal(6, 2)");
            entity.Property(e => e.Oral).HasColumnType("decimal(6, 2)");
        });

        modelBuilder.Entity<CourseOffering>(entity =>
        {
            entity.HasKey(e => e.OfferingId);

            entity.HasIndex(e => e.CourseId, "IX_CourseOfferings_CourseID");

            entity.HasIndex(e => e.DoctorUserId, "IX_CourseOfferings_DoctorUserID");

            entity.Property(e => e.OfferingId).HasColumnName("OfferingID");
            entity.Property(e => e.CourseId).HasColumnName("CourseID");
            entity.Property(e => e.DoctorUserId).HasColumnName("DoctorUserID");
            entity.Property(e => e.Term).HasMaxLength(50);

            entity.HasOne(d => d.Course).WithMany(p => p.CourseOfferings)
                .HasForeignKey(d => d.CourseId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_CourseOfferings_Courses");

            entity.HasOne(d => d.DoctorUser).WithMany(p => p.CourseOfferings)
                .HasForeignKey(d => d.DoctorUserId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_CourseOfferings_Doctors");
        });

        modelBuilder.Entity<Discussion>(entity =>
        {
            entity.HasKey(e => new { e.FacultyStudentUserId, e.DoctorUserId, e.ConversationId, e.OfferingId });

            entity.Property(e => e.FacultyStudentUserId).HasColumnName("FacultyStudentUserID");
            entity.Property(e => e.DoctorUserId).HasColumnName("DoctorUserID");
            entity.Property(e => e.ConversationId).HasColumnName("ConversationID");
            entity.Property(e => e.OfferingId).HasColumnName("OfferingID");

            entity.HasOne(d => d.Conversation).WithMany(p => p.Discussions)
                .HasForeignKey(d => d.ConversationId)
                .HasConstraintName("FK_Discussions_Conversations");

            entity.HasOne(d => d.DoctorUser).WithMany(p => p.Discussions)
                .HasForeignKey(d => d.DoctorUserId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Discussions_Doctors");

            entity.HasOne(d => d.FacultyStudentUser).WithMany(p => p.Discussions)
                .HasForeignKey(d => d.FacultyStudentUserId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Discussions_FacultyStudents");

            entity.HasOne(d => d.Offering).WithMany(p => p.Discussions)
                .HasForeignKey(d => d.OfferingId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Discussions_CourseOfferings");
        });

        modelBuilder.Entity<Doctor>(entity =>
        {
            entity.HasKey(e => e.DoctorUserId);

            entity.HasIndex(e => e.DoctorCode, "UQ_Doctors_DoctorCode").IsUnique();

            entity.Property(e => e.DoctorUserId).HasColumnName("DoctorUserID");
            entity.Property(e => e.DoctorCode).HasMaxLength(50);
            entity.Property(e => e.Specialization).HasMaxLength(150);

            entity.HasOne(d => d.DoctorUser).WithOne(p => p.Doctor)
                .HasForeignKey<Doctor>(d => d.DoctorUserId)
                .HasConstraintName("FK_Doctors_Users");
        });

        modelBuilder.Entity<Enrollment>(entity =>
        {
            entity.HasKey(e => new { e.FacultyStudentUserId, e.OfferingId });

            entity.Property(e => e.FacultyStudentUserId).HasColumnName("FacultyStudentUserID");
            entity.Property(e => e.OfferingId).HasColumnName("OfferingID");
            entity.Property(e => e.Oral).HasColumnType("decimal(6, 2)");
            entity.Property(e => e.Coursework).HasColumnType("decimal(6, 2)");
            entity.Property(e => e.Final).HasColumnType("decimal(6, 2)");
            entity.Property(e => e.Lab).HasColumnType("decimal(6, 2)");
            entity.Property(e => e.TotalGrade)
                .HasColumnType("decimal(9, 2)")
                .HasComputedColumnSql(
                    "(((isnull([Oral],(0))+isnull([Coursework],(0)))+isnull([Final],(0)))+isnull([Lab],(0)))",
                    stored: false)
                .ValueGeneratedOnAddOrUpdate();
            entity.Property(e => e.UpdatedAt).HasPrecision(0);
            entity.Property(e => e.GradeLetter).HasMaxLength(5);

            entity.HasOne(d => d.FacultyStudentUser).WithMany(p => p.Enrollments)
                .HasForeignKey(d => d.FacultyStudentUserId)
                .HasConstraintName("FK_Enrollments_FacultyStudents");

            entity.HasOne(d => d.Offering).WithMany(p => p.Enrollments)
                .HasForeignKey(d => d.OfferingId)
                .HasConstraintName("FK_Enrollments_CourseOfferings");
        });

        modelBuilder.Entity<FacultyStudent>(entity =>
        {
            entity.HasKey(e => e.FacultyStudentUserId);

            entity.HasIndex(e => e.StudentCode, "UQ_FacultyStudents_StudentCode").IsUnique();

            entity.Property(e => e.FacultyStudentUserId).HasColumnName("FacultyStudentUserID");
            entity.Property(e => e.StudentAcademic).HasMaxLength(150);
            entity.Property(e => e.StudentCode).HasMaxLength(50);
            entity.Property(e => e.AcademicRecordPath).HasMaxLength(500);

            entity.HasOne(d => d.FacultyStudentUser).WithOne(p => p.FacultyStudent)
                .HasForeignKey<FacultyStudent>(d => d.FacultyStudentUserId)
                .HasConstraintName("FK_FacultyStudents_Students");
        });

        modelBuilder.Entity<Faqentry>(entity =>
        {
            entity.HasKey(e => e.Faqid);

            entity.ToTable("FAQEntries");

            entity.Property(e => e.Faqid).HasColumnName("FAQID");
            entity.Property(e => e.ManagedByAdminId)
                .HasMaxLength(450)
                .HasColumnName("ManagedByAdminID");
            entity.Property(e => e.Question).HasMaxLength(1000);

            entity.HasOne(d => d.ManagedByAdmin).WithMany(p => p.Faqentries)
                .HasForeignKey(d => d.ManagedByAdminId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_FAQEntries_Admins");
        });

        modelBuilder.Entity<Message>(entity =>
        {
            entity.HasIndex(e => e.ConversationId, "IX_Messages_ConversationID");

            entity.Property(e => e.MessageId).HasColumnName("MessageID");
            entity.Property(e => e.ConversationId).HasColumnName("ConversationID");
            entity.Property(e => e.SentAt)
                .HasPrecision(0)
                .HasDefaultValueSql("(sysutcdatetime())", "DF_Messages_SentAt");

            entity.HasOne(d => d.Conversation).WithMany(p => p.Messages)
                .HasForeignKey(d => d.ConversationId)
                .HasConstraintName("FK_Messages_Conversations");
        });

        modelBuilder.Entity<Notification>(entity =>
        {
            entity.Property(e => e.NotificationId).HasColumnName("NotificationID");
            entity.Property(e => e.CreatedAt)
                .HasPrecision(0)
                .HasDefaultValueSql("(sysutcdatetime())", "DF_Notifications_CreatedAt");
            entity.Property(e => e.NotificationType).HasMaxLength(100);
            entity.Property(e => e.Title).HasMaxLength(250);
        });

        modelBuilder.Entity<OfferingLecture>(entity =>
        {
            entity.HasKey(e => e.LectureId);

            entity.Property(e => e.LectureId).HasColumnName("LectureID");
            entity.Property(e => e.FileUrl)
                .HasMaxLength(2048)
                .HasColumnName("FileURL");
            entity.Property(e => e.OfferingId)
                .HasMaxLength(450)
                .HasColumnName("OfferingID");
            entity.Property(e => e.UploadedAt)
                .HasPrecision(0)
                .HasDefaultValueSql("(sysutcdatetime())", "DF_OfferingLectures_UploadedAt");

            entity.HasOne(d => d.Offering).WithMany(p => p.OfferingLectures)
                .HasForeignKey(d => d.OfferingId)
                .HasConstraintName("FK_OfferingLectures_CourseOfferings");
        });

        modelBuilder.Entity<Program>(entity =>
        {
            entity.ToTable("Program");

            entity.HasIndex(e => e.DoctorUserId, "IX_Program_DoctorUserID");

            entity.Property(e => e.ProgramId).HasColumnName("ProgramID");
            entity.Property(e => e.Description).HasMaxLength(1000);
            entity.Property(e => e.DoctorUserId).HasColumnName("DoctorUserID");
            entity.Property(e => e.ProgramName).HasMaxLength(200);

            entity.HasOne(d => d.DoctorUser).WithMany(p => p.Programs)
                .HasForeignKey(d => d.DoctorUserId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Program_Doctors");
        });

        modelBuilder.Entity<Request>(entity =>
        {
            entity.HasIndex(e => e.TrackingCode, "UQ_Requests_TrackingCode").IsUnique();

            entity.Property(e => e.RequestId).HasColumnName("RequestID");
            entity.Property(e => e.CreatedAt)
                .HasPrecision(0)
                .HasDefaultValueSql("(sysutcdatetime())", "DF_Requests_CreatedAt");
            entity.Property(e => e.RejectionReason).HasMaxLength(1000);
            entity.Property(e => e.Status).HasMaxLength(50);
            entity.Property(e => e.TrackingCode).HasMaxLength(100);
            entity.Property(e => e.TypeName).HasMaxLength(100);
            entity.Property(e => e.UpdatedAt).HasPrecision(0);
            entity.Property(e => e.Price).HasColumnType("decimal(10, 2)");
        });

        modelBuilder.Entity<RequestDocument>(entity =>
        {
            entity.Property(e => e.RequestDocumentId).HasColumnName("RequestDocumentID");
            entity.Property(e => e.FileUrl)
                .HasMaxLength(2048)
                .HasColumnName("FileURL");
            entity.Property(e => e.RequestId)
                .HasMaxLength(450)
                .HasColumnName("RequestID");
            entity.Property(e => e.ReviewStatus).HasMaxLength(50);
            entity.Property(e => e.UploadedAt)
                .HasPrecision(0)
                .HasDefaultValueSql("(sysutcdatetime())", "DF_RequestDocuments_UploadedAt");

            entity.HasOne(d => d.Request).WithMany(p => p.RequestDocuments)
                .HasForeignKey(d => d.RequestId)
                .HasConstraintName("FK_RequestDocuments_Requests");
        });

        modelBuilder.Entity<RequestReview>(entity =>
        {
            entity.HasKey(e => new { e.RequestId, e.FacultyStudentUserId });

            entity.HasIndex(e => e.RequestId, "UQ_RequestReviews_RequestID").IsUnique();

            entity.Property(e => e.RequestId).HasColumnName("RequestID");
            entity.Property(e => e.FacultyStudentUserId).HasColumnName("FacultyStudentUserID");
            entity.Property(e => e.AffairsUserId)
                .HasMaxLength(450)
                .HasColumnName("AffairsUserID");

            entity.HasOne(d => d.AffairsUser).WithMany(p => p.RequestReviews)
                .HasForeignKey(d => d.AffairsUserId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_RequestReviews_StudentAffairs");

            entity.HasOne(d => d.FacultyStudentUser).WithMany(p => p.RequestReviews)
                .HasForeignKey(d => d.FacultyStudentUserId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_RequestReviews_FacultyStudents");

            entity.HasOne(d => d.Request).WithMany(p => p.RequestReviews)
                .HasForeignKey(d => d.RequestId)
                .HasConstraintName("FK_RequestReviews_Requests");
        });

        modelBuilder.Entity<RequiredDocument>(entity =>
        {
            entity.Property(e => e.RequiredDocumentId).HasColumnName("RequiredDocumentID");
            entity.Property(e => e.Description).HasMaxLength(1000);
            entity.Property(e => e.DocumentName).HasMaxLength(200);
            entity.Property(e => e.ManagedByAdminId)
                .HasMaxLength(450)
                .HasColumnName("ManagedByAdminID");
            entity.Property(e => e.Type).HasMaxLength(100);

            entity.HasOne(d => d.ManagedByAdmin).WithMany(p => p.RequiredDocuments)
                .HasForeignKey(d => d.ManagedByAdminId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_RequiredDocuments_Admins");
        });

        modelBuilder.Entity<Student>(entity =>
        {
            entity.HasKey(e => e.StudentUserId);

            entity.Property(e => e.StudentUserId).HasColumnName("StudentUserID");

            entity.HasOne(d => d.StudentUser).WithOne(p => p.Student)
                .HasForeignKey<Student>(d => d.StudentUserId)
                .HasConstraintName("FK_Students_Users");
        });

        modelBuilder.Entity<StudentAcademicHistory>(entity =>
        {
            entity.HasKey(e => e.HistoryId);

            entity.ToTable("StudentAcademicHistory");

            entity.HasIndex(e => e.ProgramId, "IX_StudentAcademicHistory_ProgramID");

            entity.Property(e => e.HistoryId).HasColumnName("HistoryID");
            entity.Property(e => e.AcademicYear).HasMaxLength(30);
            entity.Property(e => e.FacultyStudentUserId)
                .HasMaxLength(450)
                .HasColumnName("FacultyStudentUserID");
            entity.Property(e => e.ProgramId).HasColumnName("ProgramID");

            entity.HasOne(d => d.FacultyStudentUser).WithMany(p => p.StudentAcademicHistories)
                .HasForeignKey(d => d.FacultyStudentUserId)
                .HasConstraintName("FK_StudentAcademicHistory_FacultyStudents");

            entity.HasOne(d => d.Program).WithMany(p => p.StudentAcademicHistories)
                .HasForeignKey(d => d.ProgramId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_StudentAcademicHistory_Program");
        });

        modelBuilder.Entity<StudentAffair>(entity =>
        {
            entity.HasKey(e => e.AffairsUserId);

            entity.HasIndex(e => e.EmployeeNumber, "UQ_StudentAffairs_EmployeeNumber").IsUnique();

            entity.Property(e => e.AffairsUserId).HasColumnName("AffairsUserID");
            entity.Property(e => e.EmployeeNumber).HasMaxLength(50);
            entity.Property(e => e.JobTitle).HasMaxLength(100);

            entity.HasOne(d => d.AffairsUser).WithOne(p => p.StudentAffair)
                .HasForeignKey<StudentAffair>(d => d.AffairsUserId)
                .HasConstraintName("FK_StudentAffairs_Users");
        });

        modelBuilder.Entity<User>(entity =>
        {
            entity.HasIndex(e => e.Email, "UQ_Users_Email")
                .IsUnique()
                .HasFilter("[Email] IS NOT NULL");

            entity.HasIndex(e => e.NationalId, "UQ_Users_NationalID").IsUnique();

            entity.HasIndex(e => e.Username, "UQ_Users_Username")
                .IsUnique()
                .HasFilter("[Username] IS NOT NULL");

            entity.Property(e => e.UserId).HasColumnName("UserID");
            entity.Property(e => e.Address).HasMaxLength(500);
            entity.Property(e => e.CreatedAt)
                .HasPrecision(0)
                .HasDefaultValueSql("(sysutcdatetime())", "DF_Users_CreatedAt");
            entity.Property(e => e.Email).HasMaxLength(256);
            entity.Property(e => e.FullName).HasMaxLength(200);
            entity.Property(e => e.Gender).HasMaxLength(20);
            entity.Property(e => e.IsActive)
                .HasColumnName("IsActive")
                .HasDefaultValue(true);
            entity.Property(e => e.NationalId)
                .HasMaxLength(30)
                .HasColumnName("NationalID");
            entity.Property(e => e.PasswordHash).HasMaxLength(500);
            entity.Property(e => e.Phone).HasMaxLength(30);
            entity.Property(e => e.Role).HasMaxLength(50);
            entity.Property(e => e.Username).HasMaxLength(100);

            entity.HasMany(d => d.Notifications).WithMany(p => p.Users)
                .UsingEntity<Dictionary<string, object>>(
                    "UserNotification",
                    r => r.HasOne<Notification>().WithMany()
                        .HasForeignKey("NotificationId")
                        .HasConstraintName("FK_UserNotifications_Notifications"),
                    l => l.HasOne<User>().WithMany()
                        .HasForeignKey("UserId")
                        .HasConstraintName("FK_UserNotifications_Users"),
                    j =>
                    {
                        j.HasKey("UserId", "NotificationId");
                        j.ToTable("UserNotifications");
                        j.IndexerProperty<string>("UserId").HasColumnName("UserID");
                        j.IndexerProperty<string>("NotificationId").HasColumnName("NotificationID");
                    });
        });

        modelBuilder.Entity<RefreshToken>(entity =>
        {
            entity.ToTable("RefreshTokens");

            entity.HasKey(e => e.TokenId);

            entity.HasIndex(e => e.TokenHash, "UQ_RefreshTokens_TokenHash").IsUnique();
            entity.HasIndex(e => e.UserId, "IX_RefreshTokens_UserID");

            entity.Property(e => e.TokenId)
                .HasColumnName("TokenID")
                .ValueGeneratedNever();
            entity.Property(e => e.UserId)
                .HasMaxLength(450)
                .HasColumnName("UserID")
                .IsRequired();
            entity.Property(e => e.TokenHash)
                .HasMaxLength(128)
                .HasColumnName("TokenHash")
                .IsRequired();
            entity.Property(e => e.CreatedAtUtc)
                .HasPrecision(0)
                .HasColumnName("CreatedAt");
            entity.Property(e => e.ExpiresAtUtc)
                .HasPrecision(0)
                .HasColumnName("ExpiresAt");
            entity.Property(e => e.RevokedAtUtc)
                .HasPrecision(0)
                .HasColumnName("RevokedAt");
            entity.Property(e => e.ReplacedByTokenId)
                .HasColumnName("ReplacedByTokenID");
            entity.Property(e => e.RowVersion)
                .IsRowVersion()
                .HasColumnName("RowVersion");

            entity.HasOne<User>()
                .WithMany()
                .HasForeignKey(d => d.UserId)
                .OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("FK_RefreshTokens_Users");
        });

        OnModelCreatingPartial(modelBuilder);
    }

    partial void OnModelCreatingPartial(ModelBuilder modelBuilder);
}
