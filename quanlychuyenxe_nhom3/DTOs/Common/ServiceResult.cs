namespace quanlychuyenxe_nhom3.DTOs.Common;

public enum ServiceErrorType
{
    None = 0,
    Validation = 1,
    NotFound = 2,
    Conflict = 3
}

public class ServiceResult<T>
{
    public bool IsSuccess { get; private init; }
    public string Message { get; private init; } = string.Empty;
    public ServiceErrorType ErrorType { get; private init; } = ServiceErrorType.None;
    public T? Data { get; private init; }

    public static ServiceResult<T> Ok(T data, string message = "Thành công") => new()
    {
        IsSuccess = true,
        Data = data,
        Message = message,
        ErrorType = ServiceErrorType.None
    };

    public static ServiceResult<T> ValidationError(string message) => new()
    {
        IsSuccess = false,
        Message = message,
        ErrorType = ServiceErrorType.Validation
    };

    public static ServiceResult<T> NotFound(string message) => new()
    {
        IsSuccess = false,
        Message = message,
        ErrorType = ServiceErrorType.NotFound
    };

    public static ServiceResult<T> Conflict(string message) => new()
    {
        IsSuccess = false,
        Message = message,
        ErrorType = ServiceErrorType.Conflict
    };
}
