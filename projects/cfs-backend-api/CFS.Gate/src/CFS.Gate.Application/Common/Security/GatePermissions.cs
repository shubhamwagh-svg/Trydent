namespace CFS.Gate.Application.Common.Security;

public static class GatePermissions
{
    public const string GateEventsCreate = "gate.events.create";
    public const string GateEventsRead = "gate.events.read";
    public const string VisitsRead = "gate.visits.read";
    public const string ImagesRead = "gate.images.read";
    public const string DevicesRead = "gate.devices.read";
    public const string DevicesManage = "gate.devices.manage";
    public const string InventoryRead = "inventory.read";
    public const string InventoryWrite = "inventory.write";
    public const string YardInventoryView = "yard-inventory.view";
    public const string YardInventoryManage = "yard-inventory.manage";
    public const string CustomsModuleView = "customs.module.view";
    public const string CustomsHoldCreate = "customs.hold.create";
    public const string CustomsHoldRelease = "customs.hold.release";

    public static bool IsCustomsHoldMutationPermission(string permission) =>
        string.Equals(permission, CustomsHoldCreate, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(permission, CustomsHoldRelease, StringComparison.OrdinalIgnoreCase);

    public static readonly IReadOnlySet<string> All =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            GateEventsCreate,
            GateEventsRead,
            VisitsRead,
            ImagesRead,
            DevicesRead,
            DevicesManage,
            InventoryRead,
            InventoryWrite,
            YardInventoryView,
            YardInventoryManage,
            CustomsModuleView,
            CustomsHoldCreate,
            CustomsHoldRelease
        };
}
