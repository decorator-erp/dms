using BuildingBlocks;
using Crm.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Crm.Infrastructure.Persistence.Configurations;

/// <summary>CRM-R1: a lead's history, read newest first per lead.</summary>
internal sealed class CrmLeadActivityConfiguration : IEntityTypeConfiguration<CrmLeadActivity>
{
    public void Configure(EntityTypeBuilder<CrmLeadActivity> builder)
    {
        builder.ToTable("crm_lead_activities");
        builder.ConfigureEntityConventions();

        builder.Property(a => a.Kind).HasConversion<int>();
        builder.Property(a => a.FromStatus).HasConversion<int?>();
        builder.Property(a => a.ToStatus).HasConversion<int?>();
        builder.Property(a => a.Body).HasMaxLength(CrmLeadActivity.BodyMaxLength);

        builder.HasOne<CrmLead>().WithMany().HasForeignKey(a => a.LeadId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(a => new { a.LeadId, a.CreatedAtUtc });
    }
}
