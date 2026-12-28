namespace CFS.YardOps.Domain.Enums;

public enum TaskType
{
    PICKUP,
    DROP,
    REHANDLE,
    CASCADING,
    EMPTY
}

public enum TaskPriority
{
    HIGH,
    MEDIUM,
    LOW
}

// Renamed from TaskStatus to YardTaskStatus to prevent ambiguity with System.Threading.Tasks.TaskStatus
public enum YardTaskStatus
{
    UNASSIGNED,
    ASSIGNED,
    IN_PROGRESS,
    ARRIVED_AT_PICKUP,
    PICKUP_DONE,
    IN_REVIEW,
    WAITING,
    ON_HOLD,
    COMPLETED,
    FAILED,
    CANCELLED
}

public enum SlaState
{
    ON_TRACK,
    IN_TIME,
    AT_RISK,
    OVERDUE
}

public enum StepState
{
    PENDING,
    IN_PROGRESS,
    COMPLETED
}

public enum RehandleMode
{
    MINIMIZE_REHANDLES,
    BALANCE_DISTANCE_VS_REHANDLES,
    CUSTOM_RULES
}

public enum ApprovalStatus
{
    PENDING,
    APPROVED,
    REJECTED
}
