using WorkSpace.Models;

namespace WorkSpace.DTO;

public record CreateProjectRequest(string Name, string Code, string? Description);

/// <summary>Status bỏ trống thì giữ nguyên.</summary>
public record UpdateProjectRequest(string Name, string? Description, ProjectStatus? Status);

public record ProjectResponse(Guid Id, string Name, string Code, string? Description, ProjectStatus Status);

public record SetProjectMemberRequest(ProjectRole? Role);

public record ProjectMemberResponse(Guid UserId, string Email, string FullName, ProjectRole Role);
