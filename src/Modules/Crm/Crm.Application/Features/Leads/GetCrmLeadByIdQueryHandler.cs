using BuildingBlocks.Messaging;
using Crm.Contracts.Leads;
using Crm.Domain;
using Crm.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Crm.Application.Features.Leads;

internal sealed class GetCrmLeadByIdQueryHandler(CrmDbContext db) : IQueryHandler<GetCrmLeadByIdQuery, CrmLeadResponse>
{
    public async Task<Result<CrmLeadResponse>> HandleAsync(GetCrmLeadByIdQuery query, CancellationToken ct = default)
    {
        LeadRow? row = await db.CrmLeads.AsNoTracking().Where(l => l.Id == query.LeadId).WithIntake(db).FirstOrDefaultAsync(ct);
        if (row is null)
        {
            return Result.Failure<CrmLeadResponse>(CrmLeadErrors.NotFound);
        }

        return row.ToResponse();
    }
}
