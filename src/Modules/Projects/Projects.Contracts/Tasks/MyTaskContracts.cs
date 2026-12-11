using BuildingBlocks.Messaging;

namespace Projects.Contracts.Tasks;

/// <summary>One task on the caller's "My work" list: the task, where it sits (project and stage) and how far its
/// required sub-tasks are, so the list needs no second call per project.</summary>
public sealed record MyTaskResponse(
    Guid Id, Guid ProjectId, string ProjectCode, string ProjectName, Guid? ProjectStageId, string? StageName,
    string Name, ProjectTaskStatus Status, TaskPriority Priority, DateTime? DueDate,
    int CompletedSubTasks, int TotalSubTasks);

/// <summary>The caller's open work across every project: tasks assigned to their employee record that are not
/// completed or cancelled, on projects that are not completed or cancelled. Due date first, undated last.
/// A user with no employee record gets an empty list.</summary>
public sealed record GetMyTasksQuery(string UserId) : IQuery<IReadOnlyList<MyTaskResponse>>;
