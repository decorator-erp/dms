using BuildingBlocks.Messaging;
using BuildingBlocks.Pagination;

namespace Crm.Contracts.Leads;

/// <summary>CRM-R1 appended <see cref="CreatedAtUtc"/> onwards: the lost reason, next follow-up, the project
/// the lead became, and the intake's sector and how many of its six core answers are filled
/// (<see cref="IntakeAnswered"/> of <see cref="IntakeQuestionCount"/>).</summary>
public sealed record CrmLeadResponse(
    Guid Id, string FirstName, string LastName, string? Email, string? Phone, LeadSource Source,
    LeadStatus Status, Guid? OwnerId, string? Notes, Guid? ConvertedClientId, DateTime? ConvertedAtUtc,
    DateTime CreatedAtUtc = default, string? LostReason = null, DateTime? NextFollowUpAtUtc = null,
    Guid? ConvertedProjectId = null, ProjectSector? Sector = null, int IntakeAnswered = 0)
{
    /// <summary>How many core intake questions <see cref="IntakeAnswered"/> counts out of.</summary>
    public const int IntakeQuestionCount = 6;
}

public sealed record CrmLeadActivityResponse(
    Guid Id, LeadActivityKind Kind, string? Body, LeadStatus? FromStatus, LeadStatus? ToStatus,
    DateTime? FollowUpAtUtc, Guid? ActorEmployeeId, DateTime CreatedAtUtc);

/// <summary>CRM-R1: what an unfinished conversion has already created.</summary>
public sealed record CrmLeadConversionProgressResponse(
    Guid LeadId, Guid? ClientId, Guid? ProjectId, bool ScopeConfirmed, Guid? SiteId);

public sealed record CrmLeadIntakeResidentialData(
    UnitType? UnitType = null, UnitCondition? UnitCondition = null, bool? IsLicensed = null,
    bool? IsRented = null, FinishingPurpose? FinishingPurpose = null);

public sealed record CrmLeadIntakeData(
    string? JobTitle = null,
    string? ClientAddress = null,
    ProjectSector? Sector = null,
    string? UnitAddress = null,
    decimal? AreaSqm = null,
    bool? UsedDesignerBefore = null,
    PastExperience? DesignerExperience = null,
    string? DesignerExperienceReason = null,
    CrmLeadIntakeResidentialData? Residential = null);

public sealed record CrmLeadIntakeResponse(Guid LeadId, CrmLeadIntakeData Data);

/// <summary>LI-1: <see cref="OwnerId"/> is optional - null leaves the lead unassigned.</summary>
public sealed record CreateCrmLeadCommand(
    string FirstName, string LastName, LeadSource Source, Guid? OwnerId,
    string? Email = null, string? Phone = null, string? Notes = null) : ICommand<Guid>;

public sealed record UpdateCrmLeadCommand(
    Guid LeadId, string FirstName, string LastName, LeadSource Source, Guid? OwnerId,
    string? Email, string? Phone, string? Notes) : ICommand;

/// <summary>LI-1: the anonymous public intake form's submission. Stored as a <see cref="LeadSource.Website"/>
/// lead with no owner, plus the client's own project answers (<see cref="Intake"/>, optional) as the lead's
/// intake, in one transaction - a submission with an invalid intake saves nothing.</summary>
public sealed record SubmitPublicLeadCommand(
    string FirstName, string LastName, string? Email = null, string? Phone = null, string? Notes = null,
    CrmLeadIntakeData? Intake = null) : ICommand<Guid>;

/// <summary>CRM-R1: <see cref="LostReason"/> is required when <see cref="Status"/> is Unqualified ("Lost").
/// The change is written to the lead's activity log as <see cref="ActorEmployeeId"/>.</summary>
public sealed record ChangeCrmLeadStatusCommand(
    Guid LeadId, LeadStatus Status, string? LostReason = null, Guid? ActorEmployeeId = null) : ICommand;

/// <summary>CRM-R1: sets (or, with null, clears) when to contact the lead next.</summary>
public sealed record SetCrmLeadFollowUpCommand(Guid LeadId, DateTime? AtUtc, Guid? ActorEmployeeId = null) : ICommand;

/// <summary>CRM-R1: logs a note, call or meeting on a lead. Returns the activity id.</summary>
public sealed record AddCrmLeadActivityCommand(
    Guid LeadId, LeadActivityKind Kind, string Body, Guid? ActorEmployeeId = null) : ICommand<Guid>;

/// <summary>CRM-R1: newest first.</summary>
public sealed record GetCrmLeadActivitiesQuery(Guid LeadId) : IQuery<IReadOnlyList<CrmLeadActivityResponse>>;

/// <summary>CRM-R1: records what a running conversion created, so a retry from any browser resumes it.</summary>
public sealed record SaveCrmLeadConversionProgressCommand(
    Guid LeadId, Guid? ClientId, Guid? ProjectId, bool ScopeConfirmed, Guid? SiteId) : ICommand;

public sealed record GetCrmLeadConversionProgressQuery(Guid LeadId) : IQuery<CrmLeadConversionProgressResponse>;

/// <summary>v1 requires an existing client — same trade the backend made (a
/// <c>// TODO: v2 — accept CreateClientRequest</c> marks new-client-on-convert as unimplemented
/// there too, so this port doesn't invent it). Publishes <c>LeadConvertedIntegrationEvent</c> +
/// <c>ClientCreatedIntegrationEvent</c> is NOT implied here — conversion only fires
/// <c>LeadConvertedIntegrationEvent</c>; <c>ClientCreatedIntegrationEvent</c> fires only when the
/// client row is actually created, which is <c>CreateClientCommand</c> alone.
///
/// <para>Worth stating for whoever builds v2: creating a client now also provisions its portal login,
/// so "accept a CreateClientRequest on convert" means provisioning an account inside the conversion
/// transaction — go through <c>CreateClientCommand</c>'s handler rather than reimplementing the
/// ordering it documents.</para>
///
/// <para>D-9 (C-F1): client-scoped on the target client — a caller who can't see
/// <see cref="ExistingClientId"/> gets 404 <c>crm.clients.NotFound</c>, so convert can't fill an unseen
/// client's blanks or probe which client ids exist.</para></summary>
public sealed record ConvertCrmLeadCommand(
    Guid LeadId, Guid ExistingClientId, string UserId, Guid? ProjectId = null, Guid? ActorEmployeeId = null)
    : ICommand<Guid>, ICrmClientScoped
{
    CrmClientScopeTarget ICrmClientScoped.ScopeTarget => CrmClientScopeTarget.Client(ExistingClientId);
}

public sealed record SaveCrmLeadIntakeCommand(Guid LeadId, CrmLeadIntakeData Data) : ICommand;

public sealed record GetCrmLeadByIdQuery(Guid LeadId) : IQuery<CrmLeadResponse>;

/// <summary>Paged, newest first (then by id, so pages are stable). Every filter is optional and they
/// combine: <see cref="Status"/>, <see cref="OwnerId"/>, and <see cref="Search"/> — a case-insensitive
/// contains-match on first name, last name, email and phone, with <c>%</c>/<c>_</c> taken literally.</summary>
///
/// <para>CRM-R1 filters: <see cref="Statuses"/> (any of; combined with <see cref="Status"/> when both are sent),
/// <see cref="Unassigned"/> (no owner), <see cref="Source"/>, <see cref="Sector"/> (the intake's),
/// <see cref="FollowUpDueBeforeUtc"/> (an open lead whose next follow-up is at or before it) and
/// <see cref="ConvertedClientId"/>.</para>
public sealed record GetCrmLeadsQuery(
    int PageNumber = 1, int PageSize = 50, LeadStatus? Status = null, Guid? OwnerId = null, string? Search = null,
    IReadOnlyList<LeadStatus>? Statuses = null, bool Unassigned = false, LeadSource? Source = null,
    ProjectSector? Sector = null, DateTime? FollowUpDueBeforeUtc = null, Guid? ConvertedClientId = null)
    : IQuery<PagedResult<CrmLeadResponse>>
{
    public LeadListFilter Filter => new(OwnerId, Search, Unassigned, Source, Sector, FollowUpDueBeforeUtc, ConvertedClientId);
}

/// <summary>CRM-R1: the filters the lead list and its status counts share (everything but status).</summary>
public sealed record LeadListFilter(
    Guid? OwnerId = null, string? Search = null, bool Unassigned = false, LeadSource? Source = null,
    ProjectSector? Sector = null, DateTime? FollowUpDueBeforeUtc = null, Guid? ConvertedClientId = null);

/// <summary>How many leads are in each status, under the same owner and search filters as
/// <see cref="GetCrmLeadsQuery"/> (there is no status filter: the counts are per status).
/// <see cref="Total"/> is the sum.</summary>
public sealed record CrmLeadStatusCountsResponse(int Total, int New, int Contacted, int Qualified, int Unqualified, int Converted);

public sealed record GetCrmLeadStatusCountsQuery(Guid? OwnerId = null, string? Search = null, LeadListFilter? Filter = null)
    : IQuery<CrmLeadStatusCountsResponse>
{
    public LeadListFilter EffectiveFilter => Filter ?? new LeadListFilter(OwnerId, Search);
}

public sealed record GetCrmLeadIntakeQuery(Guid LeadId) : IQuery<CrmLeadIntakeResponse>;
