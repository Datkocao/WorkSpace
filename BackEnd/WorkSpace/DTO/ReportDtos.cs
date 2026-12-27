namespace WorkSpace.DTO;

public record CountItem(string Name, int Count);

public record AssigneeCount(Guid? UserId, string Name, int Total, int Completed, int Overdue);

public record ProjectReportResponse(
    int Total, int Completed, int Overdue,
    List<CountItem> ByColumn, List<CountItem> ByPriority, List<AssigneeCount> ByAssignee);
