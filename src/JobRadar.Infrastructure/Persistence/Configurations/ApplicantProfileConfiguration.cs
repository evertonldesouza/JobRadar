using JobRadar.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace JobRadar.Infrastructure.Persistence.Configurations;

public sealed class ApplicantProfileConfiguration : IEntityTypeConfiguration<ApplicantProfile>
{
    public void Configure(EntityTypeBuilder<ApplicantProfile> builder)
    {
        builder.HasKey(x => x.UserId);
        builder.Property(x => x.Headline).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Skills).HasMaxLength(1000).IsRequired();
        builder.Property(x => x.PreferredRoles).HasMaxLength(1000).IsRequired();
        builder.Property(x => x.PreferredLocations).HasMaxLength(1000).IsRequired();
        builder.Property(x => x.WorkMode).HasMaxLength(20).IsRequired();
        builder.Property(x => x.EmploymentType).HasMaxLength(20).IsRequired();
        builder.Property(x => x.SalaryCurrency).HasMaxLength(3).IsRequired();

        builder.HasOne<User>()
            .WithOne()
            .HasForeignKey<ApplicantProfile>(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
