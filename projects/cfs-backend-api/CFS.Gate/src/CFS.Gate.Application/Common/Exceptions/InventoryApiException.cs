namespace CFS.Gate.Application.Common.Exceptions;

public sealed class InventoryApiException(
    int statusCode,
    string message,
    IReadOnlyDictionary<string, string[]>? errors = null) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
    public IReadOnlyDictionary<string, string[]>? Errors { get; } = errors;

    public static InventoryApiException Validation(string message, IReadOnlyDictionary<string, string[]> errors) =>
        new(400, message, errors);

    public static InventoryApiException Validation(string message, string field, string fieldError) =>
        new(400, message, new Dictionary<string, string[]> { [field] = [fieldError] });

    public static InventoryApiException NotFound(string message) =>
        new(404, message);

    public static InventoryApiException Conflict(string message) =>
        new(409, message);

    public static InventoryApiException Forbidden(string message) =>
        new(403, message);
}
