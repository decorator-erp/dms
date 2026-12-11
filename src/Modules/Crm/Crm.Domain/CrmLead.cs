using SharedKernel;

namespace Crm.Domain;

/// <summary>
/// Ported from <c>../backend/Domain/Entities/CrmLead.cs</c>. Slim lead intake; conversion creates a
/// <see cref="Client"/> (+ contacts) and links back.
///
/// <para><b>Bug fixed on port:</b> the backend's <c>Convert(Guid clientId)</c> accepted any Guid with
/// no validation at all — safe only because its one caller (<c>ConvertLeadCommandHandler</c>)
/// independently checked the client existed first. That is an invariant the domain layer left
/// unenforced: any other caller could set a dangling <see cref="ConvertedClientId"/>. This port closes
/// the cheap half of that gap here — <see cref="Convert"/> now rejects <c>Guid.Empty"</c> — and leaves
/// the expensive half (does this id name a real client row?) to <c>Crm.Application</c>'s
/// <c>ConvertCrmLeadCommandHandler</c> (G9-09), which has database access this Domain project
/// deliberately does not. Recorded as a deliberate divergence in this task's PROGRESS.md entry, not
/// silently "fixed."</para>
///
/// <para>LI-1: <see cref="OwnerId"/> is optional. A lead from the public intake form arrives unassigned;
/// whoever works it assigns an owner later. When set, it names an active employee (checked in
/// <c>Crm.Application</c>, which can read HR).</para>
/// </summary>
internal sealed class CrmLead : Entity, IAuditable
{
    public string FirstName { get; private set; } = string.Empty;
    public string LastName { get; private set; } = string.Empty;
    public string? Email { get; private set; }
    public string? Phone { get; private set; }
    public LeadSource Source { get; private set; }
    public LeadStatus Status { get; private set; }
    public Guid? OwnerId { get; private set; }
    public string? Notes { get; private set; }
    public Guid? ConvertedClientId { get; private set; }
    public DateTime? ConvertedAtUtc { get; private set; }

    /// <summary>CRM-R1: the project the lead became, when the conversion made one. Set by
    /// <see cref="Convert"/> from the conversion progress.</summary>
    public Guid? ConvertedProjectId { get; private set; }

    /// <summary>CRM-R1: why the lead was lost. Required on the move to <see cref="LeadStatus.Unqualified"/>
    /// (shown as "Lost"), cleared when it is reopened.</summary>
    public string? LostReason { get; private set; }

    /// <summary>CRM-R1: when someone should next contact the lead. Null = nothing planned.</summary>
    public DateTime? NextFollowUpAtUtc { get; private set; }

    /// <summary>CRM-R1: what a lead conversion that has not finished yet already created, kept on the server so a
    /// retry from any browser or user resumes instead of creating a second client or project.</summary>
    public Guid? ConversionClientId { get; private set; }
    public Guid? ConversionProjectId { get; private set; }
    public bool ConversionScopeConfirmed { get; private set; }
    public Guid? ConversionSiteId { get; private set; }

    /// <summary>CRM-R1: the moves a plain status change may make. Converted is reached only through
    /// <see cref="Convert"/>, and only from Qualified. A lost lead (Unqualified) can be reopened to Contacted.</summary>
    private static readonly Dictionary<LeadStatus, LeadStatus[]> Transitions = new()
    {
        [LeadStatus.New] = [LeadStatus.Contacted, LeadStatus.Qualified, LeadStatus.Unqualified],
        [LeadStatus.Contacted] = [LeadStatus.New, LeadStatus.Qualified, LeadStatus.Unqualified],
        [LeadStatus.Qualified] = [LeadStatus.Contacted, LeadStatus.Unqualified],
        [LeadStatus.Unqualified] = [LeadStatus.Contacted],
    };

    public static bool CanMove(LeadStatus from, LeadStatus to) =>
        Transitions.TryGetValue(from, out LeadStatus[]? targets) && targets.Contains(to);

    private CrmLead() { }

    public static Result<CrmLead> Create(
        string firstName,
        string lastName,
        LeadSource source,
        Guid? ownerId,
        string? email = null,
        string? phone = null,
        string? notes = null)
    {
        if (string.IsNullOrWhiteSpace(firstName) || string.IsNullOrWhiteSpace(lastName))
        {
            return CrmLeadErrors.NameRequired;
        }

        return new CrmLead
        {
            FirstName = firstName,
            LastName = lastName,
            Source = source,
            Status = LeadStatus.New,
            OwnerId = ownerId,
            Email = BlankToNull(email),
            Phone = BlankToNull(phone),
            Notes = notes,
        };
    }

    public Result Update(
        string firstName, string lastName, LeadSource source, Guid? ownerId,
        string? email, string? phone, string? notes)
    {
        if (Status == LeadStatus.Converted)
        {
            return CrmLeadErrors.AlreadyConverted;
        }

        if (string.IsNullOrWhiteSpace(firstName) || string.IsNullOrWhiteSpace(lastName))
        {
            return CrmLeadErrors.NameRequired;
        }

        FirstName = firstName;
        LastName = lastName;
        Source = source;
        OwnerId = ownerId;
        Email = BlankToNull(email);
        Phone = BlankToNull(phone);
        Notes = notes;
        return Result.Success();
    }

    public Result ChangeStatus(LeadStatus status, string? lostReason = null)
    {
        if (Status == LeadStatus.Converted)
        {
            return CrmLeadErrors.AlreadyConverted;
        }

        // Conversion happens only through Convert(), which links the client back.
        if (status == LeadStatus.Converted)
        {
            return CrmLeadErrors.InvalidStatusTransition;
        }

        if (!CanMove(Status, status))
        {
            return CrmLeadErrors.StatusMoveNotAllowed;
        }

        if (status == LeadStatus.Unqualified)
        {
            if (string.IsNullOrWhiteSpace(lostReason))
            {
                return CrmLeadErrors.LostReasonRequired;
            }

            LostReason = lostReason.Trim();
            NextFollowUpAtUtc = null;
        }
        else
        {
            LostReason = null;
        }

        Status = status;
        return Result.Success();
    }

    public Result SetFollowUp(DateTime? atUtc)
    {
        if (Status is LeadStatus.Converted or LeadStatus.Unqualified)
        {
            return CrmLeadErrors.FollowUpOnClosedLead;
        }

        NextFollowUpAtUtc = atUtc;
        return Result.Success();
    }

    /// <summary>CRM-R1: records what a running conversion has created so far. Each id, once set, stays: a
    /// different id for a step that already has one is refused, so two browsers cannot attach two projects.</summary>
    public Result SaveConversionProgress(Guid? clientId, Guid? projectId, bool scopeConfirmed, Guid? siteId)
    {
        if (Status == LeadStatus.Converted)
        {
            return CrmLeadErrors.AlreadyConverted;
        }

        if (Conflicts(ConversionClientId, clientId) || Conflicts(ConversionProjectId, projectId)
            || Conflicts(ConversionSiteId, siteId))
        {
            return CrmLeadErrors.ConversionProgressConflict;
        }

        ConversionClientId ??= clientId;
        ConversionProjectId ??= projectId;
        ConversionSiteId ??= siteId;
        ConversionScopeConfirmed |= scopeConfirmed;
        return Result.Success();
    }

    private static bool Conflicts(Guid? stored, Guid? incoming) =>
        stored is { } s && incoming is { } i && s != i;

    public Result Convert(Guid clientId, DateTime? nowUtc = null, Guid? projectId = null)
    {
        if (Status == LeadStatus.Converted)
        {
            return CrmLeadErrors.AlreadyConverted;
        }

        if (Status != LeadStatus.Qualified)
        {
            return CrmLeadErrors.NotQualified;
        }

        if (clientId == Guid.Empty)
        {
            return CrmLeadErrors.InvalidClientId;
        }

        Status = LeadStatus.Converted;
        ConvertedClientId = clientId;
        ConvertedProjectId = projectId ?? ConversionProjectId;
        ConvertedAtUtc = nowUtc ?? DateTime.UtcNow;
        NextFollowUpAtUtc = null;
        return Result.Success();
    }

    /// <summary>A form's empty or whitespace-only email/phone means "none": stored as null, never as "".
    /// Anything else is stored trimmed.</summary>
    private static string? BlankToNull(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
