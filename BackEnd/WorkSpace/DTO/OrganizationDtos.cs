using WorkSpace.Models;

namespace WorkSpace.DTO;

public record CreateOrganizationRequest(string Name);

public record OrganizationResponse(Guid Id, string Name, string Slug, OrganizationRole MyRole);

public record MemberResponse(
    Guid UserId,
    string Email,
    string FullName,
    OrganizationRole Role,
    MemberStatus Status,
    DateTime JoinedAt);

/// <summary>Role: Admin hoặc Member; bỏ trống là Member.</summary>
public record InviteMemberRequest(string Email, OrganizationRole? Role);

public record InvitationResponse(Guid Id, string Email, OrganizationRole Role, DateTime ExpiresAt);

public record AcceptInvitationRequest(string Token);

public record InvitationPreviewResponse(string OrganizationName, OrganizationRole Role);

public record ChangeRoleRequest(OrganizationRole? Role);
