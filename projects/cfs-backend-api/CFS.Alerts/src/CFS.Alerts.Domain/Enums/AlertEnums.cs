namespace CFS.Alerts.Domain.Enums;

public enum AlertLevel
{
    LOW = 1,
    MEDIUM = 2,
    HIGH = 3,
    CRITICAL = 4
}

public enum AlertStatus
{
    OPEN = 1,
    ACKNOWLEDGED = 2,
    IN_PROGRESS = 3,
    RESOLVED = 4
}

public enum AlertModule
{
    GATE_IN,
    GATE_OUT,
    TASKS,
    YARD,
    OPERATOR,
    HOLDS,
    INVENTORY,
    DEVICES,
    SECURITY,
    SEAL_EXAM,
    EIR,
    LCL_WAREHOUSE,
    EXPORT,
    PORT_TRANSIT
}

public enum AlertBasis
{
    PN_120,
    PN_120_CRITICAL,
    PROPOSED
}

public enum DeviceStatus
{
    Online = 1,
    Degraded = 2,
    Offline = 3,
    SwitchedOff = 4,
    Maintenance = 5
}

public enum DeviceHealth
{
    Good = 1,
    Warning = 2,
    Critical = 3
}

public enum DeviceType
{
    GateAnprCamera,
    GateOcrCamera,
    StackerEdgeBox,
    StackerRtkGps,
    StackerBulletCamera,
    StackerDomeCamera,
    InclinationSensor,
    ProximitySensor,
    IoMaster,
    CctvCamera,
    CctvRecorder,
    CctvStorage,
    NetworkLink
}

public enum SecurityHoldStatus
{
    ACTIVE = 1,
    RELEASED = 2
}
