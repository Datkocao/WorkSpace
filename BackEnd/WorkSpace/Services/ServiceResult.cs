namespace WorkSpace.Services;

/// <summary>Loại lỗi nghiệp vụ; ApiControllerBase đổi thành mã HTTP.</summary>
public enum ServiceError
{
    Validation,
    Unauthorized,
    Forbidden,
    NotFound,
    Conflict,
    Unavailable,
}

public class ServiceResult<T>
{
    public T? Value { get; private init; }

    public ServiceError? Error { get; private init; }

    public string? Message { get; private init; }

    public static ServiceResult<T> Ok(T value) => new() { Value = value };

    public static ServiceResult<T> Fail(ServiceError error, string message) => new() { Error = error, Message = message };
}
