namespace WorkSpace.DTO;

public record AttachmentResponse(Guid Id, string FileName, long SizeBytes, Guid UploadedByUserId, DateTime CreatedAt);

public record FileDownload(Stream Content, string FileName);
