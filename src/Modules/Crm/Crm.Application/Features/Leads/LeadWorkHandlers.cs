using BuildingBlocks.Messaging;
using Crm.Contracts.Leads;
using Crm.Domain;
using Crm.Infrastructure.Persistence;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Crm.Application.Features.Leads;

// CRM-R1: follow-ups, the activity log and server-side conversion progress for a lead.

internal sealed class SetCrmLeadFollowUpCommandValidator : AbstractValidator<SetCrmLeadFollowUpCommand>
{
    public SetCrmLeadFollowUpCommandValidator() => RuleFor(x => x.LeadId).NotEmpty();
}

internal sealed class SetCrmLeadFollowUpCommandHandler(CrmDbContext db) : ICommandHandler<SetCrmLeadFollowUpCommand>
{
    public async Task<Result> HandleAsync(SetCrmLeadFollowUpCommand command, CancellationToken ct = default)
    {
        CrmLead? lead = await db.CrmLeads.FindAsync([command.LeadId], ct);
        if (lead is null)
        {
            return CrmLeadErrors.NotFound;
        }

        DateTime? atUtc = command.AtUtc is { } at ? DateTime.SpecifyKind(at.ToUniversalTime(), DateTimeKind.Utc) : null;
        Result result = lead.SetFollowUp(atUtc);
        if (result.IsFailure)
        {
            return result;
        }

        db.CrmLeadActivities.Add(CrmLeadActivity.FollowUpSet(lead.Id, atUtc, command.ActorEmployeeId));
        return await LeadWrites.SaveAsync(db, ct);
    }
}

internal sealed class AddCrmLeadActivityCommandValidator : AbstractValidator<AddCrmLeadActivityCommand>
{
    public AddCrmLeadActivityCommandValidator()
    {
        RuleFor(x => x.LeadId).NotEmpty();
        RuleFor(x => x.Kind).Must(k => k is Contracts.LeadActivityKind.Note or Contracts.LeadActivityKind.Call
            or Contracts.LeadActivityKind.Meeting).WithMessage("Only a note, call or meeting can be logged.");
        RuleFor(x => x.Body).NotEmpty().MaximumLength(CrmLeadActivity.BodyMaxLength);
    }
}

internal sealed class AddCrmLeadActivityCommandHandler(CrmDbContext db) : ICommandHandler<AddCrmLeadActivityCommand, Guid>
{
    public async Task<Result<Guid>> HandleAsync(AddCrmLeadActivityCommand command, CancellationToken ct = default)
    {
        bool exists = await db.CrmLeads.AnyAsync(l => l.Id == command.LeadId, ct);
        if (!exists)
        {
            return Result.Failure<Guid>(CrmLeadErrors.NotFound);
        }

        Result<CrmLeadActivity> activity = CrmLeadActivity.Logged(
            command.LeadId, CrmEnumMapping.ToDomain(command.Kind), command.Body, command.ActorEmployeeId);
        if (activity.IsFailure)
        {
            return Result.Failure<Guid>(activity.Error);
        }

        db.CrmLeadActivities.Add(activity.Value!);
        Result saved = await LeadWrites.SaveAsync(db, ct);
        return saved.IsFailure ? Result.Failure<Guid>(saved.Error) : activity.Value!.Id;
    }
}

internal sealed class GetCrmLeadActivitiesQueryHandler(CrmDbContext db)
    : IQueryHandler<GetCrmLeadActivitiesQuery, IReadOnlyList<CrmLeadActivityResponse>>
{
    public async Task<Result<IReadOnlyList<CrmLeadActivityResponse>>> HandleAsync(GetCrmLeadActivitiesQuery query, CancellationToken ct = default)
    {
        bool exists = await db.CrmLeads.AnyAsync(l => l.Id == query.LeadId, ct);
        if (!exists)
        {
            return Result.Failure<IReadOnlyList<CrmLeadActivityResponse>>(CrmLeadErrors.NotFound);
        }

        List<CrmLeadActivity> rows = await db.CrmLeadActivities.AsNoTracking()
            .Where(a => a.LeadId == query.LeadId)
            .OrderByDescending(a => a.CreatedAtUtc).ThenByDescending(a => a.Id)
            .Take(500)
            .ToListAsync(ct);

        return rows.Select(a => new CrmLeadActivityResponse(
            a.Id, CrmEnumMapping.ToContracts(a.Kind), a.Body,
            a.FromStatus is { } f ? CrmEnumMapping.ToContracts(f) : null,
            a.ToStatus is { } t ? CrmEnumMapping.ToContracts(t) : null,
            a.FollowUpAtUtc, a.ActorEmployeeId, a.CreatedAtUtc)).ToList();
    }
}

internal sealed class SaveCrmLeadConversionProgressCommandValidator : AbstractValidator<SaveCrmLeadConversionProgressCommand>
{
    public SaveCrmLeadConversionProgressCommandValidator()
    {
        RuleFor(x => x.LeadId).NotEmpty();
        RuleFor(x => x.ClientId).NotEqual(Guid.Empty);
        RuleFor(x => x.ProjectId).NotEqual(Guid.Empty);
        RuleFor(x => x.SiteId).NotEqual(Guid.Empty);
    }
}

internal sealed class SaveCrmLeadConversionProgressCommandHandler(CrmDbContext db)
    : ICommandHandler<SaveCrmLeadConversionProgressCommand>
{
    public async Task<Result> HandleAsync(SaveCrmLeadConversionProgressCommand command, CancellationToken ct = default)
    {
        CrmLead? lead = await db.CrmLeads.FindAsync([command.LeadId], ct);
        if (lead is null)
        {
            return CrmLeadErrors.NotFound;
        }

        Result result = lead.SaveConversionProgress(command.ClientId, command.ProjectId, command.ScopeConfirmed, command.SiteId);
        return result.IsFailure ? result : await LeadWrites.SaveAsync(db, ct);
    }
}

internal sealed class GetCrmLeadConversionProgressQueryHandler(CrmDbContext db)
    : IQueryHandler<GetCrmLeadConversionProgressQuery, CrmLeadConversionProgressResponse>
{
    public async Task<Result<CrmLeadConversionProgressResponse>> HandleAsync(GetCrmLeadConversionProgressQuery query, CancellationToken ct = default)
    {
        CrmLeadConversionProgressResponse? progress = await db.CrmLeads.AsNoTracking()
            .Where(l => l.Id == query.LeadId)
            .Select(l => new CrmLeadConversionProgressResponse(
                l.Id, l.ConversionClientId, l.ConversionProjectId, l.ConversionScopeConfirmed, l.ConversionSiteId))
            .FirstOrDefaultAsync(ct);

        return progress is null
            ? Result.Failure<CrmLeadConversionProgressResponse>(CrmLeadErrors.NotFound)
            : progress;
    }
}
