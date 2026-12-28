namespace CFS.YardOps.Application.Common;

public sealed record TaskFieldError(string Field, string Code, string Message);

public sealed class TaskApiException : Exception
{
    public int StatusCode { get; }
    public string Code { get; }
    public IReadOnlyList<TaskFieldError>? FieldErrors { get; }
    public object? Hold { get; }

    public TaskApiException(
        int statusCode,
        string code,
        string message,
        IReadOnlyList<TaskFieldError>? fieldErrors = null,
        object? hold = null)
        : base(message)
    {
        StatusCode = statusCode;
        Code = code;
        FieldErrors = fieldErrors;
        Hold = hold;
    }

    public static TaskApiException ContainerNotFound(string containerNo) =>
        new(404, "CONTAINER_NOT_FOUND", $"Container {containerNo} was not found in gate events or yard inventory.");

    public static TaskApiException ContainerOnHold(string containerNo, string type, string reason) =>
        new(422, "CONTAINER_ON_HOLD", $"Container {containerNo} is on active {type} hold and cannot be moved without approval.",
            hold: new { type, reason });

    public static TaskApiException GateHoldConflict(string containerNo, string type, string holdRef) =>
        new(409, "CONTAINER_ON_HOLD", $"{containerNo} is on {type} ({holdRef}).",
            hold: new { type, @ref = holdRef });

    public static TaskApiException DueInvalid() =>
        new(400, "DUE_INVALID", "Due date and time missing or not in the future.",
            fieldErrors: [new("due", "DUE_INVALID", "Due date must be in the future.")]);

    public static TaskApiException OperatorRequired() =>
        new(400, "OPERATOR_REQUIRED", "Status ASSIGNED or IN_PROGRESS requires an assigned operator.",
            fieldErrors: [new("operatorId", "OPERATOR_REQUIRED", "Operator is required when task is assigned or in progress.")]);

    public static TaskApiException OverrideReasonRequired() =>
        new(400, "OVERRIDE_REASON_REQUIRED", "Destination override without a reason, or reason exceeds 200 characters.",
            fieldErrors: [new("overrideReason", "OVERRIDE_REASON_REQUIRED", "Override reason is required (up to 200 characters).")]);

    public static TaskApiException SlotInvalid(string slot, string? customMessage = null) =>
        new(400, "SLOT_INVALID", customMessage ?? $"Override or destination '{slot}' is not a valid, available slot.",
            fieldErrors: [new("destination", "SLOT_INVALID", customMessage ?? $"Slot '{slot}' is not available or valid.")]);

    public static TaskApiException SameLocation() =>
        new(400, "SAME_LOCATION", "Source and destination locations cannot be the same.",
            fieldErrors: [new("destination", "SAME_LOCATION", "Source and destination are identical.")]);

    public static TaskApiException EquipmentUnknown(string equipmentId) =>
        new(400, "EQUIPMENT_UNKNOWN", $"Equipment '{equipmentId}' is not registered in the system.",
            fieldErrors: [new("equipmentId", "EQUIPMENT_UNKNOWN", $"Equipment '{equipmentId}' not found.")]);

    public static TaskApiException EquipmentTypeInvalid(string message) =>
        new(422, "EQUIPMENT_TYPE_INVALID", message,
            fieldErrors: [new("equipmentId", "EQUIPMENT_TYPE_INVALID", message)]);

    public static TaskApiException DependencyPending(string taskId) =>
        new(409, "DEPENDENCY_PENDING", $"Cannot start or complete task '{taskId}' while its dependency tasks are not COMPLETED.");

    public static TaskApiException TaskFinal(string taskId) =>
        new(409, "TASK_FINAL", $"Task '{taskId}' is already COMPLETED or CANCELLED and cannot be modified or cancelled.");

    public static TaskApiException WeightsInvalid() =>
        new(400, "WEIGHTS_INVALID", "Rehandle strategy weights must total exactly 100.",
            fieldErrors: [new("weights", "WEIGHTS_INVALID", "Total of all weights must equal 100.")]);
}

