using BuildingBlocks.Messaging;
using Crm.Contracts.Leads;
using Crm.Domain;
using Crm.Infrastructure.Persistence;
using FluentValidation;
using SharedKernel;

namespace Crm.Application.Features.Leads;

internal sealed class ChangeCrmLeadStatusCommandValidator : AbstractValidator<ChangeCrmLeadStatusCommand>
{
    public ChangeCrmLeadStatusCommandValidator()
    {
        RuleFor(x => x.LeadId).NotEmpty();

        // Conversion happens only through the convert operation, which links the client back.
        RuleFor(x => x.Status).IsInEnum().NotEqual(Contracts.LeadStatus.Converted);
        RuleFor(x => x.LostReason).MaximumLength(CrmLeadValidationRules.LostReasonMaxLength);
    }
}

internal sealed class ChangeCrmLeadStatusCommandHandler(CrmDbContext db) : ICommandHandler<ChangeCrmLeadStatusCommand>
{
    public async Task<Result> HandleAsync(ChangeCrmLeadStatusCommand command, CancellationToken ct = default)
    {
        CrmLead? lead = await db.CrmLeads.FindAsync([command.LeadId], ct);
        if (lead is null)
        {
            return CrmLeadErrors.NotFound;
        }

        LeadStatus from = lead.Status;
        Result result = lead.ChangeStatus(CrmEnumMapping.ToDomain(command.Status), command.LostReason);
        if (result.IsFailure)
        {
            return result;
        }

        // CRM-R1: every status change lands in the lead's history.
        db.CrmLeadActivities.Add(CrmLeadActivity.StatusChanged(lead.Id, from, lead.Status, lead.LostReason, command.ActorEmployeeId));

        return await LeadWrites.SaveAsync(db, ct);
    }
}
