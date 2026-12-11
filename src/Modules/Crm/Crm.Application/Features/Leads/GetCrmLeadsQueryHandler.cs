using BuildingBlocks.Messaging;
using BuildingBlocks.Pagination;
using Crm.Contracts.Leads;
using Crm.Domain;
using Crm.Infrastructure.Persistence;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Crm.Application.Features.Leads;

internal sealed class GetCrmLeadsQueryValidator : AbstractValidator<GetCrmLeadsQuery>
{
    public GetCrmLeadsQueryValidator()
    {
        RuleFor(x => x.PageNumber).InclusiveBetween(1, CrmPaging.MaxPageNumber);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 200);
        RuleFor(x => x.Status).IsInEnum();
        RuleFor(x => x.Search).MaximumLength(200);
        RuleForEach(x => x.Statuses).IsInEnum();
        RuleFor(x => x.Statuses).Must(s => s is null || s.Count <= 5);
        RuleFor(x => x.Source).IsInEnum();
        RuleFor(x => x.Sector).IsInEnum();
        RuleFor(x => x).Must(x => !(x.Unassigned && x.OwnerId is not null))
            .WithMessage("Filter by an owner or by unassigned, not both.");
    }
}

internal sealed class GetCrmLeadsQueryHandler(CrmDbContext db)
    : IQueryHandler<GetCrmLeadsQuery, PagedResult<CrmLeadResponse>>
{
    public async Task<Result<PagedResult<CrmLeadResponse>>> HandleAsync(GetCrmLeadsQuery query, CancellationToken ct = default)
    {
        IQueryable<CrmLead> leads = db.CrmLeads.AsNoTracking();

        // CRM-R1: `status` (one) and `statuses` (any of) both narrow; sent together they must both hold.
        if (query.Status is { } status)
        {
            LeadStatus domainStatus = CrmEnumMapping.ToDomain(status);
            leads = leads.Where(l => l.Status == domainStatus);
        }

        if (query.Statuses is { Count: > 0 } statuses)
        {
            var domainStatuses = statuses.Select(CrmEnumMapping.ToDomain).Distinct().ToList();
            leads = leads.Where(l => domainStatuses.Contains(l.Status));
        }

        leads = LeadFilters.Apply(leads, db, query.Filter);

        int totalCount = await leads.CountAsync(ct);

        List<LeadRow> rows = await leads
            .OrderByDescending(l => l.CreatedAtUtc)
            .ThenBy(l => l.Id)
            .Skip((query.PageNumber - 1) * query.PageSize)
            .Take(query.PageSize)
            .WithIntake(db)
            .ToListAsync(ct);

        return new PagedResult<CrmLeadResponse>(
            rows.Select(r => r.ToResponse()).ToList(), query.PageNumber, query.PageSize, totalCount);
    }
}

internal sealed class GetCrmLeadStatusCountsQueryValidator : AbstractValidator<GetCrmLeadStatusCountsQuery>
{
    public GetCrmLeadStatusCountsQueryValidator()
    {
        RuleFor(x => x.Search).MaximumLength(200);
        RuleFor(x => x.EffectiveFilter.Search).MaximumLength(200);
    }
}

/// <summary>One <c>GROUP BY</c> over the same owner and search filters as the paged list
/// (<see cref="LeadFilters"/>), so the counts and the list's totals always agree.</summary>
internal sealed class GetCrmLeadStatusCountsQueryHandler(CrmDbContext db)
    : IQueryHandler<GetCrmLeadStatusCountsQuery, CrmLeadStatusCountsResponse>
{
    public async Task<Result<CrmLeadStatusCountsResponse>> HandleAsync(GetCrmLeadStatusCountsQuery query, CancellationToken ct = default)
    {
        Dictionary<LeadStatus, int> counts = await LeadFilters.Apply(db.CrmLeads.AsNoTracking(), db, query.EffectiveFilter)
            .GroupBy(l => l.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Status, g => g.Count, ct);

        return new CrmLeadStatusCountsResponse(
            counts.Values.Sum(),
            counts.GetValueOrDefault(LeadStatus.New),
            counts.GetValueOrDefault(LeadStatus.Contacted),
            counts.GetValueOrDefault(LeadStatus.Qualified),
            counts.GetValueOrDefault(LeadStatus.Unqualified),
            counts.GetValueOrDefault(LeadStatus.Converted));
    }
}

/// <summary>The owner and search filters shared by the paged lead list and the status counts. Search is a
/// case-insensitive contains on first name, last name, email and phone, with <c>%</c> and <c>_</c> taken
/// literally.</summary>
internal static class LeadFilters
{
    public static IQueryable<CrmLead> Apply(IQueryable<CrmLead> leads, CrmDbContext db, LeadListFilter filter)
    {
        if (filter.OwnerId is { } owner)
        {
            leads = leads.Where(l => l.OwnerId == owner);
        }

        if (filter.Unassigned)
        {
            leads = leads.Where(l => l.OwnerId == null);
        }

        if (filter.Source is { } source)
        {
            LeadSource domainSource = CrmEnumMapping.ToDomain(source);
            leads = leads.Where(l => l.Source == domainSource);
        }

        if (filter.Sector is { } sector)
        {
            Domain.ProjectSector domainSector = CrmEnumMapping.ToDomain(sector);
            leads = leads.Where(l => db.CrmLeadIntakes.Any(i => i.LeadId == l.Id && i.Sector == domainSector));
        }

        if (filter.FollowUpDueBeforeUtc is { } due)
        {
            leads = leads.Where(l => l.NextFollowUpAtUtc != null && l.NextFollowUpAtUtc <= due
                && l.Status != LeadStatus.Converted && l.Status != LeadStatus.Unqualified);
        }

        if (filter.ConvertedClientId is { } clientId)
        {
            leads = leads.Where(l => l.ConvertedClientId == clientId);
        }

        string? search = filter.Search;
        if (!string.IsNullOrWhiteSpace(search))
        {
            string pattern = $"%{EscapeLike(search.Trim())}%";
            leads = leads.Where(l =>
                EF.Functions.ILike(l.FirstName, pattern, @"\")
                || EF.Functions.ILike(l.LastName, pattern, @"\")
                || EF.Functions.ILike(l.Email!, pattern, @"\")
                || EF.Functions.ILike(l.Phone!, pattern, @"\"));
        }

        return leads;
    }

    private static string EscapeLike(string value) =>
        value.Replace(@"\", @"\\", StringComparison.Ordinal)
            .Replace("%", @"\%", StringComparison.Ordinal)
            .Replace("_", @"\_", StringComparison.Ordinal);
}
