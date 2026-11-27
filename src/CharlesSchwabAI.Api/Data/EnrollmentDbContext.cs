using CharlesSchwabAI.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace CharlesSchwabAI.Api.Data;

public sealed class EnrollmentDbContext(DbContextOptions<EnrollmentDbContext> options)
    : DbContext(options)
{
    public DbSet<Learner> Learners => Set<Learner>();
    public DbSet<Course> Courses => Set<Course>();
    public DbSet<CoursePrerequisite> CoursePrerequisites => Set<CoursePrerequisite>();
    public DbSet<LearnerCourseCompletion> CourseCompletions => Set<LearnerCourseCompletion>();
    public DbSet<CourseOffering> CourseOfferings => Set<CourseOffering>();
    public DbSet<CourseRegistration> Registrations => Set<CourseRegistration>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Learner>(entity =>
        {
            entity.Property(learner => learner.Name).HasMaxLength(100).IsRequired();
        });

        modelBuilder.Entity<Course>(entity =>
        {
            entity.Property(course => course.Code).HasMaxLength(32).IsRequired();
            entity.Property(course => course.Title).HasMaxLength(200).IsRequired();
            entity.HasIndex(course => course.Code).IsUnique();
        });

        modelBuilder.Entity<CoursePrerequisite>(entity =>
        {
            entity.HasKey(prerequisite => new
            {
                prerequisite.CourseId,
                prerequisite.PrerequisiteCourseId
            });
            entity.HasOne(prerequisite => prerequisite.Course)
                .WithMany(course => course.Prerequisites)
                .HasForeignKey(prerequisite => prerequisite.CourseId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Course>()
                .WithMany()
                .HasForeignKey(prerequisite => prerequisite.PrerequisiteCourseId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<LearnerCourseCompletion>(entity =>
        {
            entity.HasKey(completion => new { completion.LearnerId, completion.CourseId });
            entity.HasOne<Course>()
                .WithMany()
                .HasForeignKey(completion => completion.CourseId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<CourseOffering>(entity =>
        {
            entity.ToTable(table => table.HasCheckConstraint("CK_CourseOffering_Capacity", "Capacity > 0"));
            entity.HasOne(offering => offering.Course)
                .WithMany()
                .HasForeignKey(offering => offering.CourseId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<CourseRegistration>(entity =>
        {
            entity.HasIndex(registration => new { registration.OfferingId, registration.LearnerId })
                .IsUnique();
            entity.HasIndex(registration => new
            {
                registration.OfferingId,
                registration.Status,
                registration.Id
            });
            entity.HasOne(registration => registration.Offering)
                .WithMany(offering => offering.Registrations)
                .HasForeignKey(registration => registration.OfferingId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(registration => registration.Learner)
                .WithMany()
                .HasForeignKey(registration => registration.LearnerId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}
