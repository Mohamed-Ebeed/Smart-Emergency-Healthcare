
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartEmergency.Domain.Entities;
using SmartEmergency.Infrastructure.Identity;

namespace SmartEmergency.Infrastructure.Data.Configurations
{
    public class EmergencyHospitalAssignmentConfiguration
        : IEntityTypeConfiguration<EmergencyHospitalAssignment>
    {
        public void Configure(EntityTypeBuilder<EmergencyHospitalAssignment> builder)
        {
            builder.HasOne(x => x.Hospital)
                .WithMany(h => h.EmergencyHospitalAssignments)
                .HasForeignKey(x => x.HospitalId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.Property(x => x.AssignedByOperatorId)
                .HasMaxLength(450);

            builder.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(x => x.AssignedByOperatorId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.Property(x => x.AssignmentStatus)
                .HasConversion<string>()
                .HasMaxLength(50);

            builder.Property<long>("ActiveEmergencyRequestId")
                .HasComputedColumnSql(
                    "CASE WHEN [AssignmentStatus] IN (N'Pending', N'Accepted') " +
                    "THEN [EmergencyRequestId] " +
                    "ELSE -[EmergencyHospitalAssignmentId] END",
                    stored: true);

            builder.HasIndex("ActiveEmergencyRequestId")
                .IsUnique();
        }
    }
}
