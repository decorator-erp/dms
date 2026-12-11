using SharedKernel;

namespace Crm.Domain;

/// <summary>
/// CRM-R1: one entry in a lead's history — a note, call or meeting someone logged, or a status change,
/// follow-up or conversion the lead's own commands recorded. Append-only: never edited or deleted.
/// </summary>
internal sealed class CrmLeadActivity : Entity, IAuditable
{
    public const int BodyMaxLength = 2000;

    public Guid LeadId { get; private set; }
    public LeadActivityKind Kind { get; private set; }
    public string? Body { get; private set; }
    public LeadStatus? FromStatus { get; private set; }
    public LeadStatus? ToStatus { get; private set; }
    public DateTime? FollowUpAtUtc { get; private set; }

    /// <summary>The employee who did it; null for a caller with no employee profile.</summary>
    public Guid? ActorEmployeeId { get; private set; }

    private CrmLeadActivity() { }

    public static Result<CrmLeadActivity> Logged(Guid leadId, LeadActivityKind kind, string? body, Guid? actorEmployeeId)
    {
        if (kind is not (LeadActivityKind.Note or LeadActivityKind.Call or LeadActivityKind.Meeting))
        {
            return CrmLeadErrors.ActivityBodyRequired;
        }

        if (string.IsNullOrWhiteSpace(body))
        {
            return CrmLeadErrors.ActivityBodyRequired;
        }

        return new CrmLeadActivity
        {
            LeadId = leadId,
            Kind = kind,
            Body = body.Trim(),
            ActorEmployeeId = actorEmployeeId,
        };
    }

    public static CrmLeadActivity StatusChanged(Guid leadId, LeadStatus from, LeadStatus to, string? reason, Guid? actorEmployeeId) =>
        new()
        {
            LeadId = leadId,
            Kind = LeadActivityKind.StatusChanged,
            FromStatus = from,
            ToStatus = to,
            Body = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim(),
            ActorEmployeeId = actorEmployeeId,
        };

    public static CrmLeadActivity FollowUpSet(Guid leadId, DateTime? atUtc, Guid? actorEmployeeId) =>
        new() { LeadId = leadId, Kind = LeadActivityKind.FollowUpSet, FollowUpAtUtc = atUtc, ActorEmployeeId = actorEmployeeId };

    public static CrmLeadActivity Converted(Guid leadId, Guid? actorEmployeeId) =>
        new() { LeadId = leadId, Kind = LeadActivityKind.Converted, FromStatus = LeadStatus.Qualified, ToStatus = LeadStatus.Converted, ActorEmployeeId = actorEmployeeId };
}
