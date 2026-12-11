using BuildingBlocks.Messaging;
using Hr.Contracts;
using Microsoft.EntityFrameworkCore;
using Projects.Contracts.Tasks;
using Projects.Infrastructure.Persistence;
using SharedKernel;
using Domain = Projects.Domain;

namespace Projects.Application.Features.Tasks;

/// <summary>"My work". Replaces the dashboard's scan of one task call per project with one query. Only the
/// caller's own assigned tasks are returned, which they may already execute (R1-1), so no project scope check
/// is needed beyond the route's <c>stage_tasks.read</c>.</summary>
internal sealed class GetMyTasksQueryHandler(ProjectsDbContext db, IHrDirectory hrDirectory)
    : IQueryHandler<GetMyTasksQuery, IReadOnlyList<MyTaskResponse>>
{
    /// <summary>A ceiling, not a page: a person with more open tasks than this has a planning problem, not a
    /// paging one.</summary>
    public const int Limit = 200;

    public async Task<Result<IReadOnlyList<MyTaskResponse>>> HandleAsync(GetMyTasksQuery query, CancellationToken ct = default)
    {
        Guid? employeeId = await hrDirectory.ResolveEmployeeIdAsync(query.UserId, ct);
        if (employeeId is null)
        {
            return Result.Success<IReadOnlyList<MyTaskResponse>>([]);
        }

        List<MyTaskResponse> tasks = await (
                from t in db.ProjectTasks.AsNoTracking()
                join p in db.Projects.AsNoTracking() on t.ProjectId equals p.Id
                join s in db.ProjectStages.AsNoTracking() on t.ProjectStageId equals s.Id into stages
                from s in stages.DefaultIfEmpty()
                where t.AssignedToId == employeeId
                    && t.Status != Domain.ProjectTaskStatus.Completed && t.Status != Domain.ProjectTaskStatus.Cancelled
                    && p.Status != Domain.ProjectStatus.Completed && p.Status != Domain.ProjectStatus.Cancelled
                orderby t.DueDate == null, t.DueDate, p.Name, t.Order
                select new MyTaskResponse(
                    t.Id, t.ProjectId, p.Code, p.Name, t.ProjectStageId, s == null ? null : s.Name,
                    t.Name, ProjectsEnumMapping.ToContracts(t.Status), ProjectsEnumMapping.ToContracts(t.Priority), t.DueDate,
                    t.CompletedSubTasks, t.TotalSubTasks))
            .Take(Limit)
            .ToListAsync(ct);

        return Result.Success<IReadOnlyList<MyTaskResponse>>(tasks);
    }
}
