using BuildingBlocks.Messaging;
using BuildingBlocks.Pagination;
using Crm.Contracts;
using Crm.Contracts.Leads;
using Microsoft.Extensions.DependencyInjection;
using SharedKernel;
using Xunit;
using CrmLeadErrors = Crm.Domain.CrmLeadErrors;

namespace Crm.Application.Tests;

public sealed partial class LeadIntakeReviewTests
{
    // --- CRM-R1: status map + activity log, follow-ups, richer list, server-side conversion progress ---

    [Fact]
    public async Task R1_status_changes_and_logged_work_land_in_the_activity_log_newest_first()
    {
        await using AsyncServiceScope scope = fixture.CreateScope();
        IServiceProvider sp = scope.ServiceProvider;
        Guid owner = await SeedEmployeeAsync(sp);
        Guid leadId = await CreateLeadAsync(sp, "Activity", $"act{Guid.NewGuid():N}", owner);

        Assert.True((await StatusAsync(sp, new ChangeCrmLeadStatusCommand(leadId, LeadStatus.Contacted, ActorEmployeeId: owner))).IsSuccess);
        Result<Guid> call = await sp.GetRequiredService<ICommandHandler<AddCrmLeadActivityCommand, Guid>>()
            .HandleAsync(new AddCrmLeadActivityCommand(leadId, LeadActivityKind.Call, "  Wants a modern villa  ", owner));
        Assert.True(call.IsSuccess);
        Assert.True((await StatusAsync(sp, new ChangeCrmLeadStatusCommand(leadId, LeadStatus.Unqualified, "Budget too low"))).IsSuccess);

        IReadOnlyList<CrmLeadActivityResponse> log = await ActivitiesAsync(sp, leadId);

        Assert.Collection(log,
            a => { Assert.Equal(LeadActivityKind.StatusChanged, a.Kind); Assert.Equal(LeadStatus.Unqualified, a.ToStatus); Assert.Equal("Budget too low", a.Body); },
            a => { Assert.Equal(LeadActivityKind.Call, a.Kind); Assert.Equal("Wants a modern villa", a.Body); Assert.Equal(owner, a.ActorEmployeeId); },
            a => { Assert.Equal(LeadStatus.New, a.FromStatus); Assert.Equal(LeadStatus.Contacted, a.ToStatus); });

        CrmLeadResponse lead = await GetLeadAsync(sp, leadId);
        Assert.Equal("Budget too low", lead.LostReason);
    }

    [Fact]
    public async Task R1_a_refused_status_move_or_a_lost_lead_without_reason_logs_nothing()
    {
        await using AsyncServiceScope scope = fixture.CreateScope();
        IServiceProvider sp = scope.ServiceProvider;
        Guid leadId = await CreateLeadAsync(sp, "Refused", $"ref{Guid.NewGuid():N}");

        Assert.Equal(CrmLeadErrors.LostReasonRequired, (await StatusAsync(sp, new ChangeCrmLeadStatusCommand(leadId, LeadStatus.Unqualified))).Error);
        Assert.Equal(CrmLeadErrors.StatusMoveNotAllowed, (await StatusAsync(sp, new ChangeCrmLeadStatusCommand(leadId, LeadStatus.New))).Error);
        Assert.Empty(await ActivitiesAsync(sp, leadId));
    }

    [Fact]
    public async Task R1_follow_up_is_set_logged_and_filters_the_list()
    {
        await using AsyncServiceScope scope = fixture.CreateScope();
        IServiceProvider sp = scope.ServiceProvider;
        string token = $"fu{Guid.NewGuid():N}";
        Guid due = await CreateLeadAsync(sp, "Due", token);
        Guid later = await CreateLeadAsync(sp, "Later", token);
        DateTime now = DateTime.UtcNow;

        ICommandHandler<SetCrmLeadFollowUpCommand> followUp = sp.GetRequiredService<ICommandHandler<SetCrmLeadFollowUpCommand>>();
        Assert.True((await followUp.HandleAsync(new SetCrmLeadFollowUpCommand(due, now.AddHours(-2)))).IsSuccess);
        Assert.True((await followUp.HandleAsync(new SetCrmLeadFollowUpCommand(later, now.AddDays(3)))).IsSuccess);

        PagedResult<CrmLeadResponse> dueList = await ListLeadsAsync(sp, new GetCrmLeadsQuery(PageSize: 200, Search: token, FollowUpDueBeforeUtc: now));
        Assert.Equal([due], dueList.Items.Select(l => l.Id));
        Assert.NotNull(dueList.Items[0].NextFollowUpAtUtc);
        Assert.Equal(LeadActivityKind.FollowUpSet, Assert.Single(await ActivitiesAsync(sp, due)).Kind);
    }

    [Fact]
    public async Task R1_list_filters_by_several_statuses_unassigned_and_sector_and_returns_intake_progress()
    {
        await using AsyncServiceScope scope = fixture.CreateScope();
        IServiceProvider sp = scope.ServiceProvider;
        string token = $"lf{Guid.NewGuid():N}";
        Guid fresh = await CreateLeadAsync(sp, "Fresh", token);
        Guid contacted = await CreateLeadAsync(sp, "Contacted", token);
        Guid qualified = await CreateLeadAsync(sp, "Qualified", token);
        Assert.True((await StatusAsync(sp, new ChangeCrmLeadStatusCommand(contacted, LeadStatus.Contacted))).IsSuccess);
        Assert.True((await StatusAsync(sp, new ChangeCrmLeadStatusCommand(qualified, LeadStatus.Qualified))).IsSuccess);
        Assert.True((await SaveIntakeAsync(sp, contacted, new CrmLeadIntakeData(
            JobTitle: "Engineer", Sector: ProjectSector.Medical, AreaSqm: 120m))).IsSuccess);

        Result<Guid> unowned = await sp.GetRequiredService<ICommandHandler<CreateCrmLeadCommand, Guid>>()
            .HandleAsync(new CreateCrmLeadCommand("Unowned", token, LeadSource.Referral, null));
        Assert.True(unowned.IsSuccess);

        PagedResult<CrmLeadResponse> twoStatuses = await ListLeadsAsync(sp, new GetCrmLeadsQuery(
            PageSize: 200, Search: token, Statuses: [LeadStatus.Contacted, LeadStatus.Qualified]));
        Assert.Equal(new HashSet<Guid> { contacted, qualified }, twoStatuses.Items.Select(l => l.Id).ToHashSet());

        PagedResult<CrmLeadResponse> unassigned = await ListLeadsAsync(sp, new GetCrmLeadsQuery(PageSize: 200, Search: token, Unassigned: true));
        Assert.Equal([unowned.Value], unassigned.Items.Select(l => l.Id));

        PagedResult<CrmLeadResponse> medical = await ListLeadsAsync(sp, new GetCrmLeadsQuery(PageSize: 200, Search: token, Sector: ProjectSector.Medical));
        CrmLeadResponse row = Assert.Single(medical.Items);
        Assert.Equal(contacted, row.Id);
        Assert.Equal(ProjectSector.Medical, row.Sector);
        Assert.Equal(3, row.IntakeAnswered);

        CrmLeadResponse freshRow = (await ListLeadsAsync(sp, new GetCrmLeadsQuery(PageSize: 200, Search: token))).Items.Single(l => l.Id == fresh);
        Assert.Equal(0, freshRow.IntakeAnswered);
        Assert.Null(freshRow.Sector);
        Assert.NotEqual(default, freshRow.CreatedAtUtc);

        CrmLeadStatusCountsResponse counts = await CountsAsync(sp, new GetCrmLeadStatusCountsQuery(
            Filter: new LeadListFilter(Search: token, Sector: ProjectSector.Medical)));
        Assert.Equal(1, counts.Total);
        Assert.Equal(1, counts.Contacted);
    }

    [Fact]
    public async Task R1_conversion_progress_is_kept_on_the_server_and_the_lead_links_its_project()
    {
        await using AsyncServiceScope scope = fixture.CreateScope();
        IServiceProvider sp = scope.ServiceProvider;
        (Guid leadId, Guid clientId) = await SeedLeadAndClientAsync();
        var projectId = Guid.NewGuid();

        ICommandHandler<SaveCrmLeadConversionProgressCommand> save = sp.GetRequiredService<ICommandHandler<SaveCrmLeadConversionProgressCommand>>();
        Assert.True((await save.HandleAsync(new SaveCrmLeadConversionProgressCommand(leadId, clientId, null, false, null))).IsSuccess);
        Assert.True((await save.HandleAsync(new SaveCrmLeadConversionProgressCommand(leadId, clientId, projectId, true, null))).IsSuccess);
        Assert.Equal(CrmLeadErrors.ConversionProgressConflict,
            (await save.HandleAsync(new SaveCrmLeadConversionProgressCommand(leadId, null, Guid.NewGuid(), false, null))).Error);

        Result<CrmLeadConversionProgressResponse> progress = await sp
            .GetRequiredService<IQueryHandler<GetCrmLeadConversionProgressQuery, CrmLeadConversionProgressResponse>>()
            .HandleAsync(new GetCrmLeadConversionProgressQuery(leadId));
        Assert.Equal(new CrmLeadConversionProgressResponse(leadId, clientId, projectId, true, null), progress.Value);

        Assert.Equal(CrmLeadErrors.NotQualified, (await sp.GetRequiredService<ICommandHandler<ConvertCrmLeadCommand, Guid>>()
            .HandleAsync(new ConvertCrmLeadCommand(leadId, clientId, CrmTestAccess.Office(sp)))).Error);

        Assert.True((await ConvertAsync(sp, leadId, clientId)).IsSuccess);
        CrmLeadResponse lead = await GetLeadAsync(sp, leadId);
        Assert.Equal(projectId, lead.ConvertedProjectId);
        Assert.Contains(await ActivitiesAsync(sp, leadId), a => a.Kind == LeadActivityKind.Converted);

        PagedResult<CrmLeadResponse> byClient = await ListLeadsAsync(sp, new GetCrmLeadsQuery(PageSize: 200, ConvertedClientId: clientId));
        Assert.Contains(byClient.Items, l => l.Id == leadId);
    }

    private static Task<Result> StatusAsync(IServiceProvider sp, ChangeCrmLeadStatusCommand command) =>
        sp.GetRequiredService<ICommandHandler<ChangeCrmLeadStatusCommand>>().HandleAsync(command);

    private static async Task<IReadOnlyList<CrmLeadActivityResponse>> ActivitiesAsync(IServiceProvider sp, Guid leadId)
    {
        Result<IReadOnlyList<CrmLeadActivityResponse>> result = await sp
            .GetRequiredService<IQueryHandler<GetCrmLeadActivitiesQuery, IReadOnlyList<CrmLeadActivityResponse>>>()
            .HandleAsync(new GetCrmLeadActivitiesQuery(leadId));
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.ToString() : null);
        return result.Value!;
    }
}
