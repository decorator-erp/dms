using BuildingBlocks;
using BuildingBlocks.Messaging;
using BuildingBlocks.Web;
using BuildingBlocks.Web.Authorization;
using BuildingBlocks.Web.Results;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Projects.Contracts;
using Projects.Contracts.Tasks;
using SharedKernel;

namespace Projects.Infrastructure.Endpoints;

/// <summary>The caller's own open tasks across projects ("My work").</summary>
internal sealed class MyTaskEndpoints : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/api/tasks/mine", async (
            ICurrentUser currentUser,
            IQueryHandler<GetMyTasksQuery, IReadOnlyList<MyTaskResponse>> handler, CancellationToken ct) =>
        {
            Result<IReadOnlyList<MyTaskResponse>> result = await handler.HandleAsync(new GetMyTasksQuery(currentUser.UserId!), ct);
            return result.Match(Results.Ok, r => r.ToProblem());
        }).WithTags("ProjectTasks").RequirePermission(ProjectsPermissions.StageTasks.Read);
}
