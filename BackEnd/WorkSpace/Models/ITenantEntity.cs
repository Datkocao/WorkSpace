namespace WorkSpace.Models;

/// <summary>
/// Thực thể thuộc một tổ chức (tenant). Mọi bảng nghiệp vụ đều có OrganizationId để lọc cô lập dữ liệu.
/// </summary>
public interface ITenantEntity
{
    Guid OrganizationId { get; set; }
}
