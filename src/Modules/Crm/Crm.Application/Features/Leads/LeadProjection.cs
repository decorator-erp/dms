using Crm.Contracts.Leads;
using Crm.Domain;
using Crm.Infrastructure.Persistence;

namespace Crm.Application.Features.Leads;

/// <summary>CRM-R1: one lead with the two intake facts the list shows — the sector and how many of the six core
/// questions (job title, residence, sector, unit address, area, used a designer before) are answered — read in
/// the same query as the lead.</summary>
internal sealed record LeadRow(CrmLead Lead, Domain.ProjectSector? Sector, int? Answered);

internal static class LeadProjection
{
    public static IQueryable<LeadRow> WithIntake(this IQueryable<CrmLead> leads, CrmDbContext db) =>
        leads.Select(l => new LeadRow(
            l,
            db.CrmLeadIntakes.Where(i => i.LeadId == l.Id).Select(i => i.Sector).FirstOrDefault(),
            db.CrmLeadIntakes.Where(i => i.LeadId == l.Id).Select(i =>
                (int?)((i.JobTitle != null ? 1 : 0) + (i.ClientAddress != null ? 1 : 0) + (i.Sector != null ? 1 : 0)
                + (i.UnitAddress != null ? 1 : 0) + (i.AreaSqm != null ? 1 : 0) + (i.UsedDesignerBefore != null ? 1 : 0)))
                .FirstOrDefault()));

    public static CrmLeadResponse ToResponse(this LeadRow row) => ToResponse(row.Lead, row.Sector, row.Answered ?? 0);

    public static CrmLeadResponse ToResponse(CrmLead l, Domain.ProjectSector? sector, int answered) => new(
        l.Id, l.FirstName, l.LastName, l.Email, l.Phone, CrmEnumMapping.ToContracts(l.Source),
        CrmEnumMapping.ToContracts(l.Status), l.OwnerId, l.Notes, l.ConvertedClientId, l.ConvertedAtUtc,
        l.CreatedAtUtc, l.LostReason, l.NextFollowUpAtUtc, l.ConvertedProjectId,
        sector is { } s ? CrmEnumMapping.ToContracts(s) : null, answered);
}
