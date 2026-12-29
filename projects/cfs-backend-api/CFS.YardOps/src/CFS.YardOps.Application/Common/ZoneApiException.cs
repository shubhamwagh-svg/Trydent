namespace CFS.YardOps.Application.Common;

public sealed class ZoneApiException(
    int statusCode,
    string message,
    IReadOnlyDictionary<string, string[]>? errors = null,
    int? zoneCount = null) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
    public IReadOnlyDictionary<string, string[]>? Errors { get; } = errors;
    public int? ZoneCount { get; } = zoneCount;

    public static ZoneApiException Validation(string message, IReadOnlyDictionary<string, string[]> errors) =>
        new(400, message, errors);

    public static ZoneApiException NotFound(string message) =>
        new(404, message);

    public static ZoneApiException Conflict(string message, string field, string fieldError) =>
        new(409, message, new Dictionary<string, string[]> { [field] = [fieldError] });

    public static ZoneApiException CategoryInUse(string categoryName, int zoneCount) =>
        new(409, $"Category {categoryName} is used by {zoneCount} {(zoneCount == 1 ? "zone" : "zones")}", zoneCount: zoneCount);
}
