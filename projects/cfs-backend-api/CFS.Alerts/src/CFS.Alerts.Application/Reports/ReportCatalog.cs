using System.Collections.ObjectModel;

namespace CFS.Alerts.Application.Reports;

public sealed record ReportColumnDefinition(
    string Key,
    string Label,
    string Kind,
    string SqlExpr);

public sealed record ReportSourceDefinition(
    string SourceId,
    string Title,
    string DatabaseKey,
    string BaseFromClause,
    string ScopeWhereSql,
    string? DefaultDateColumnSql,
    string DefaultSortKey,
    bool DefaultAsc,
    IReadOnlyList<ReportColumnDefinition> Columns)
{
    private IReadOnlyDictionary<string, ReportColumnDefinition>? _columnMap;
    public IReadOnlyDictionary<string, ReportColumnDefinition> ColumnMap =>
        _columnMap ??= new ReadOnlyDictionary<string, ReportColumnDefinition>(
            Columns.ToDictionary(c => c.Key, StringComparer.OrdinalIgnoreCase));
}

public sealed record InbuiltReportDefinition(
    string CatalogKey,
    string Title,
    string SourceId);

/// <summary>
/// Authoritative catalog of all 17 custom report sources and 25 inbuilt report routes.
/// Column keys map strictly to whitelisted SQL expressions to prevent SQL injection.
/// </summary>
public static class ReportCatalog
{
    public const string DbGate = "Gate";
    public const string DbYardOps = "YardOps";
    public const string DbAlerts = "Alerts";
    public const string DbAdmin = "Admin";

    private static readonly IReadOnlyList<ReportSourceDefinition> SourcesList =
    [
        new(
            "gate",
            "Gate Operations",
            DbGate,
            """
            FROM public.gate_events e
            INNER JOIN public.visits v ON v.id = e.visit_id
            LEFT JOIN LATERAL (
                SELECT gec.detected_container_number, gec.detected_container_confidence, gec.detected_container_size, vc.damage_flag
                FROM public.gate_event_containers gec
                LEFT JOIN public.visit_containers vc
                  ON vc.visit_id = v.id
                 AND UPPER(TRIM(vc.container_number)) = UPPER(TRIM(gec.detected_container_number))
                WHERE gec.gate_event_id = e.id
                ORDER BY gec.created_at ASC
                LIMIT 1
            ) c ON true
            """,
            "e.client_id = @clientId AND e.site_id = @siteId",
            "COALESCE(e.captured_at, e.received_at)",
            "at",
            false,
            [
                new("at", "Created Date / Time", "date", "COALESCE(e.captured_at, e.received_at)"),
                new("cycle", "Cycle", "text", "CASE WHEN e.event_type = 'GATE_IN' THEN 'Gate In' ELSE 'Gate Out' END"),
                new("direction", "Direction", "text", "CASE WHEN e.event_type = 'GATE_IN' THEN 'IN' ELSE 'OUT' END"),
                new("truck", "Truck No", "text", "COALESCE(NULLIF(v.truck_number, ''), e.detected_truck_number, '')"),
                new("container", "Container No", "text", "COALESCE(NULLIF(c.detected_container_number, ''), NULLIF(e.detected_container_number, ''), v.container_number, '')"),
                new("size", "Size", "text", "COALESCE(NULLIF(c.detected_container_size, ''), NULLIF(e.detected_container_size, ''), v.container_size, '')"),
                new("ocrResult", "OCR Result", "text", "COALESCE(NULLIF(e.raw_ocr_container_number, ''), NULLIF(c.detected_container_number, ''), e.detected_container_number, '')"),
                new("ocr", "OCR Confidence", "number", "ROUND(COALESCE(c.detected_container_confidence, e.detected_container_confidence, 0) * 100.0, 1)"),
                new("status", "Status", "text", "CASE WHEN COALESCE(e.is_gate_pass_created, false) THEN 'Verified' ELSE 'Pending' END"),
                new("damage", "Damage", "text", "CASE WHEN COALESCE(c.damage_flag, false) THEN 'Yes' ELSE 'No' END"),
                new("visitNumber", "Visit No", "text", "v.visit_number"),
                new("deviceId", "Device", "text", "e.device_id")
            ]),

        new(
            "executive-kpis",
            "Executive KPI Summary",
            DbAlerts,
            """
            FROM (
                SELECT
                    NOW() AS snapshot_at,
                    (SELECT COUNT(*) FROM public.alerts a WHERE a.client_id = @clientId AND a.site_id = @siteId) AS total_alerts,
                    (SELECT COUNT(*) FROM public.alerts a WHERE a.client_id = @clientId AND a.site_id = @siteId AND a.status IN ('OPEN', 'ACKNOWLEDGED', 'ESCALATED')) AS open_alerts,
                    (SELECT COUNT(*) FROM public.alerts a WHERE a.client_id = @clientId AND a.site_id = @siteId AND a.level = 'CRITICAL' AND a.status IN ('OPEN', 'ACKNOWLEDGED', 'ESCALATED')) AS critical_alerts,
                    (SELECT COUNT(*) FROM public.device_statuses d WHERE d.client_id = @clientId AND d.site_id = @siteId AND UPPER(d.status) = 'ONLINE') AS devices_online,
                    (SELECT COUNT(*) FROM public.device_statuses d WHERE d.client_id = @clientId AND d.site_id = @siteId AND UPPER(d.status) <> 'ONLINE') AS devices_offline,
                    (SELECT COUNT(*) FROM public.system_security_holds s WHERE s.client_id = @clientId AND s.site_id = @siteId AND s.status = 'ACTIVE') AS active_security_holds
            ) kpi
            """,
            "1 = 1",
            "kpi.snapshot_at",
            "snapshotAt",
            false,
            [
                new("snapshotAt", "Snapshot Time", "date", "kpi.snapshot_at"),
                new("totalAlerts", "Total Alerts", "number", "kpi.total_alerts"),
                new("openAlerts", "Open Alerts", "number", "kpi.open_alerts"),
                new("criticalAlerts", "Critical Alerts", "number", "kpi.critical_alerts"),
                new("devicesOnline", "Devices Online", "number", "kpi.devices_online"),
                new("devicesOffline", "Devices Offline", "number", "kpi.devices_offline"),
                new("activeSecurityHolds", "Active Security Holds", "number", "kpi.active_security_holds")
            ]),

        new(
            "inventory",
            "Yard Inventory & Dwell Aging",
            DbGate,
            "FROM public.inventory_containers ic",
            "ic.client_id = @clientId AND ic.site_id = @siteId",
            "COALESCE(ic.gate_in_at, ic.created_at)",
            "gateInAt",
            false,
            [
                new("containerNo", "Container No", "text", "ic.container_no"),
                new("sizeType", "Size / Type", "text", "ic.size_type"),
                new("line", "Shipping Line", "text", "ic.line"),
                new("fullEmpty", "Full / Empty", "text", "ic.full_empty"),
                new("cargoType", "Cargo Type", "text", "ic.cargo_type"),
                new("status", "Status", "text", "ic.status"),
                new("yardStatus", "Yard Status", "text", "ic.yard_status"),
                new("currentLocation", "Location", "text", "ic.current_location"),
                new("block", "Block", "text", "COALESCE(ic.block, '')"),
                new("customerName", "Customer", "text", "COALESCE(ic.customer_name, '')"),
                new("hazardous", "Hazardous", "text", "CASE WHEN ic.hazardous THEN 'Yes' ELSE 'No' END"),
                new("damageFlag", "Damage", "text", "CASE WHEN ic.damage_flag THEN 'Yes' ELSE 'No' END"),
                new("gateInAt", "Gate In At", "date", "COALESCE(ic.gate_in_at, ic.created_at)"),
                new("gateOutAt", "Gate Out At", "date", "ic.gate_out_at"),
                new("dwellDays", "Dwell (Days)", "number", "ROUND(EXTRACT(EPOCH FROM (COALESCE(ic.gate_out_at, NOW()) - COALESCE(ic.gate_in_at, ic.created_at))) / 86400.0, 1)")
            ]),

        new(
            "tasks",
            "Yard Tasks",
            DbYardOps,
            "FROM public.yard_tasks t",
            "t.client_id = @clientId AND t.site_id = @siteId AND t.is_deleted = false",
            "t.created_at",
            "createdAt",
            false,
            [
                new("id", "Task ID", "text", "t.id"),
                new("type", "Type", "text", "t.type"),
                new("priority", "Priority", "text", "t.priority"),
                new("status", "Status", "text", "t.status"),
                new("containerNo", "Container No", "text", "t.container_no"),
                new("containerSize", "Size", "text", "COALESCE(t.container_size, '')"),
                new("cycle", "Cycle", "text", "COALESCE(t.cycle, '')"),
                new("source", "Source", "text", "t.source"),
                new("destination", "Destination", "text", "t.destination"),
                new("equipmentId", "Equipment", "text", "COALESCE(t.equipment_id, '')"),
                new("operatorName", "Operator", "text", "COALESCE(t.operator_name, t.operator_id, '')"),
                new("sla", "SLA", "text", "t.sla"),
                new("aiScore", "AI Score", "number", "t.ai_score"),
                new("createdAt", "Created At", "date", "t.created_at"),
                new("completedAt", "Completed At", "date", "t.completed_at")
            ]),

        new(
            "yard",
            "Yard Movements",
            DbYardOps,
            "FROM public.yard_events ye",
            "ye.client_id = @clientId AND ye.site_id = @siteId",
            "COALESCE(ye.event_timestamp, ye.captured_at)",
            "eventAt",
            false,
            [
                new("eventAt", "Event Time", "date", "COALESCE(ye.event_timestamp, ye.captured_at)"),
                new("visitId", "Visit ID", "text", "ye.visit_id"),
                new("eventType", "Event Type", "text", "ye.event_type"),
                new("containerNo", "Container No", "text", "ye.container_number"),
                new("parkingSpot", "Parking Spot", "text", "COALESCE(ye.parking_spot_name, '')"),
                new("tier", "Tier", "text", "COALESCE(ye.tier, '')"),
                new("taskId", "Task ID", "text", "COALESCE(ye.task_id, '')"),
                new("machineId", "Equipment", "text", "COALESCE(ye.machine_id, ye.device_id, '')"),
                new("confidence", "Confidence %", "number", "ROUND(ye.container_confidence * 100.0, 1)")
            ]),

        new(
            "gate-passes",
            "Gate Passes",
            DbGate,
            "FROM public.gate_passes gp",
            "gp.client_id = @clientId AND gp.site_id = @siteId AND COALESCE(gp.is_deleted, false) = false",
            "gp.created_at",
            "createdAt",
            false,
            [
                new("gatePassNumber", "Gate Pass No", "text", "gp.gate_pass_number"),
                new("containerNumber", "Container No", "text", "gp.container_number"),
                new("containerSize", "Size", "text", "COALESCE(gp.container_size, '')"),
                new("cargoStatus", "Cargo Status", "text", "COALESCE(gp.cargo_status, '')"),
                new("cycleType", "Cycle Type", "text", "COALESCE(gp.cycle_type, '')"),
                new("gateType", "Gate Type", "text", "gp.gate_type"),
                new("status", "Status", "text", "gp.status"),
                new("containerType", "Container Type", "text", "COALESCE(gp.container_type, '')"),
                new("movementCategory", "Movement Category", "text", "COALESCE(gp.movement_category, '')"),
                new("specialHandling", "Special Handling", "text", "COALESCE(gp.special_handling, '')"),
                new("sender", "Sender", "text", "COALESCE(gp.sender, '')"),
                new("receiver", "Receiver", "text", "COALESCE(gp.receiver, '')"),
                new("createdAt", "Created At", "date", "gp.created_at")
            ]),

        new(
            "alerts",
            "Alerts & Exceptions",
            DbAlerts,
            "FROM public.alerts a",
            "a.client_id = @clientId AND a.site_id = @siteId",
            "a.raised_at",
            "raisedAt",
            false,
            [
                new("alertNumber", "Alert No", "text", "a.alert_number"),
                new("code", "Code", "text", "a.code"),
                new("module", "Module", "text", "a.module"),
                new("level", "Severity", "text", "a.level"),
                new("status", "Status", "text", "a.status"),
                new("title", "Title", "text", "a.title"),
                new("containerNo", "Container No", "text", "COALESCE(a.container_no, '')"),
                new("taskId", "Task ID", "text", "COALESCE(a.task_id, '')"),
                new("deviceId", "Device ID", "text", "COALESCE(a.device_id, '')"),
                new("assignedTo", "Assigned To", "text", "COALESCE(a.assigned_to, '')"),
                new("raisedAt", "Raised At", "date", "a.raised_at"),
                new("dueAt", "Due At", "date", "a.due_at"),
                new("resolvedAt", "Resolved At", "date", "a.resolved_at")
            ]),

        new(
            "gate-exceptions",
            "Gate Exceptions",
            DbGate,
            """
            FROM public.gate_events e
            INNER JOIN public.visits v ON v.id = e.visit_id
            LEFT JOIN LATERAL (
                SELECT vc.damage_flag, vc.on_hold
                FROM public.visit_containers vc
                WHERE vc.visit_id = v.id
                ORDER BY vc.created_at ASC
                LIMIT 1
            ) vc ON true
            """,
            "e.client_id = @clientId AND e.site_id = @siteId AND (COALESCE(e.is_gate_pass_created, false) = false OR COALESCE(vc.damage_flag, false) = true OR COALESCE(vc.on_hold, false) = true OR UPPER(COALESCE(v.review_status, '')) = 'PENDING_REVIEW')",
            "COALESCE(e.captured_at, e.received_at)",
            "at",
            false,
            [
                new("at", "Event Time", "date", "COALESCE(e.captured_at, e.received_at)"),
                new("visitNumber", "Visit No", "text", "v.visit_number"),
                new("eventType", "Event Type", "text", "e.event_type"),
                new("container", "Container No", "text", "COALESCE(e.detected_container_number, v.container_number, '')"),
                new("truck", "Truck No", "text", "COALESCE(v.truck_number, e.detected_truck_number, '')"),
                new("ocr", "OCR Confidence", "number", "ROUND(COALESCE(e.detected_container_confidence, 0) * 100.0, 1)"),
                new("gatePassStatus", "Gate Pass", "text", "CASE WHEN COALESCE(e.is_gate_pass_created, false) THEN 'Verified' ELSE 'Missing' END"),
                new("damage", "Damage", "text", "CASE WHEN COALESCE(vc.damage_flag, false) THEN 'Yes' ELSE 'No' END"),
                new("reviewStatus", "Review Status", "text", "COALESCE(v.review_status, 'NONE')")
            ]),

        new(
            "holds",
            "Container Holds",
            DbGate,
            "FROM public.inventory_holds h",
            "h.client_id = @clientId AND h.site_id = @siteId",
            "h.created_at",
            "createdAt",
            false,
            [
                new("containerNo", "Container No", "text", "h.container_no"),
                new("ref", "Hold Ref", "text", "h.ref"),
                new("type", "Hold Type", "text", "h.type"),
                new("reason", "Reason", "text", "h.reason"),
                new("status", "Status", "text", "h.status"),
                new("createdBy", "Placed By", "text", "h.created_by"),
                new("createdAt", "Placed At", "date", "h.created_at"),
                new("releasedBy", "Released By", "text", "COALESCE(h.released_by, '')"),
                new("releasedAt", "Released At", "date", "h.released_at")
            ]),

        new(
            "yard-utilization",
            "Yard Utilization by Block",
            DbYardOps,
            """
            FROM (
                SELECT
                    ps.bay AS block_name,
                    COUNT(DISTINCT ps.id) AS total_spots,
                    SUM(ps.max_tier) AS total_capacity,
                    COUNT(DISTINCT pc.id) AS occupied_cells,
                    ROUND(CASE WHEN SUM(ps.max_tier) = 0 THEN 0 ELSE (COUNT(DISTINCT pc.id)::numeric * 100.0 / SUM(ps.max_tier)) END, 1) AS utilization_pct
                FROM public.parking_spots ps
                LEFT JOIN public.placement_cells pc ON pc.parking_spot_id = ps.id AND pc.released_at IS NULL
                WHERE ps.client_id = @clientId AND ps.site_id = @siteId AND ps.is_active = true
                GROUP BY ps.bay
            ) u
            """,
            "1 = 1",
            null,
            "block",
            true,
            [
                new("block", "Bay / Block", "text", "u.block_name"),
                new("totalSpots", "Ground Spots", "number", "u.total_spots"),
                new("totalCapacity", "Total Tier Capacity", "number", "u.total_capacity"),
                new("occupiedCells", "Occupied Cells", "number", "u.occupied_cells"),
                new("utilizationPct", "Utilization %", "number", "u.utilization_pct")
            ]),

        new(
            "location-list",
            "Yard Location List",
            DbYardOps,
            """
            FROM (
                SELECT
                    ps.name,
                    ps.bay,
                    ps.row_code,
                    ps.stack_number,
                    ps.max_tier,
                    COUNT(pc.id) AS occupied_tiers,
                    CASE WHEN COUNT(pc.id) >= ps.max_tier THEN 'Full' WHEN COUNT(pc.id) = 0 THEN 'Empty' ELSE 'Partial' END AS availability
                FROM public.parking_spots ps
                LEFT JOIN public.placement_cells pc ON pc.parking_spot_id = ps.id AND pc.released_at IS NULL
                WHERE ps.client_id = @clientId AND ps.site_id = @siteId AND ps.is_active = true
                GROUP BY ps.id, ps.name, ps.bay, ps.row_code, ps.stack_number, ps.max_tier
            ) loc
            """,
            "1 = 1",
            null,
            "name",
            true,
            [
                new("name", "Spot Name", "text", "loc.name"),
                new("bay", "Bay", "text", "loc.bay"),
                new("row", "Row", "text", "loc.row_code"),
                new("stack", "Stack", "number", "loc.stack_number"),
                new("maxTier", "Max Tier", "number", "loc.max_tier"),
                new("occupiedTiers", "Occupied Tiers", "number", "loc.occupied_tiers"),
                new("availability", "Availability", "text", "loc.availability")
            ]),

        new(
            "equipment",
            "Equipment Register",
            DbYardOps,
            "FROM public.yard_equipment eq",
            "eq.client_id = @clientId AND eq.site_id = @siteId",
            null,
            "equipmentId",
            true,
            [
                new("equipmentId", "Equipment ID", "text", "eq.equipment_id"),
                new("type", "Type", "text", "eq.type"),
                new("makeModel", "Make / Model", "text", "COALESCE(eq.make_model, '')"),
                new("status", "Status", "text", "eq.status"),
                new("serialNumber", "Serial No", "text", "COALESCE(eq.serial_number, '')"),
                new("assignedOperator", "Assigned Operator", "text", "COALESCE(eq.assigned_operator, '')"),
                new("currentLocation", "Current Location", "text", "COALESCE(eq.current_location, '')")
            ]),

        new(
            "gate-master",
            "Gate Master",
            DbGate,
            "FROM public.gate_devices gd",
            "gd.client_id = @clientId AND gd.site_id = @siteId",
            "gd.created_at",
            "deviceId",
            true,
            [
                new("deviceId", "Device ID", "text", "gd.device_id"),
                new("name", "Gate / Device Name", "text", "gd.name"),
                new("status", "Status", "text", "CASE WHEN gd.is_active THEN 'Active' ELSE 'Inactive' END"),
                new("createdAt", "Created At", "date", "gd.created_at"),
                new("updatedAt", "Updated At", "date", "gd.updated_at")
            ]),

        new(
            "sensor-master",
            "Sensor & Device Master",
            DbAlerts,
            "FROM public.device_statuses ds",
            "ds.client_id = @clientId AND ds.site_id = @siteId",
            "ds.last_seen_at",
            "deviceId",
            true,
            [
                new("deviceId", "Device ID", "text", "ds.device_id"),
                new("name", "Device Name", "text", "ds.name"),
                new("type", "Type", "text", "ds.type"),
                new("gateOrEquipment", "Gate / Equipment", "text", "ds.gate_or_equipment"),
                new("status", "Status", "text", "ds.status"),
                new("health", "Health", "text", "ds.health"),
                new("lastSeenAt", "Last Seen At", "date", "ds.last_seen_at"),
                new("reason", "Reason", "text", "COALESCE(ds.reason, '')")
            ]),

        new(
            "container-history",
            "Container History & Audits",
            DbGate,
            "FROM public.inventory_audits ia",
            "ia.client_id = @clientId AND ia.site_id = @siteId",
            "ia.at",
            "at",
            false,
            [
                new("at", "Timestamp", "date", "ia.at"),
                new("containerNo", "Container No", "text", "ia.container_no"),
                new("action", "Action", "text", "ia.action"),
                new("actor", "Actor", "text", "ia.actor"),
                new("details", "Details", "text", "ia.text"),
                new("previousContainerNo", "Previous Container", "text", "COALESCE(ia.previous_container_no, '')"),
                new("reason", "Reason", "text", "COALESCE(ia.reason, '')")
            ]),

        new(
            "task-audit",
            "Task Audit Log",
            DbYardOps,
            "FROM public.task_audit_logs tal",
            "tal.client_id = @clientId AND tal.site_id = @siteId",
            "tal.performed_at",
            "performedAt",
            false,
            [
                new("performedAt", "Performed At", "date", "tal.performed_at"),
                new("taskId", "Task ID", "text", "COALESCE(tal.task_id, '')"),
                new("entity", "Entity", "text", "tal.entity"),
                new("action", "Action", "text", "tal.action"),
                new("details", "Details", "text", "tal.details"),
                new("performedBy", "Performed By", "text", "tal.performed_by")
            ]),

        new(
            "alert-settings-changes",
            "Alert Settings Changes",
            DbAlerts,
            "FROM public.alert_rule_history arh",
            "arh.client_id = @clientId AND arh.site_id = @siteId",
            "arh.changed_at",
            "changedAt",
            false,
            [
                new("changedAt", "Changed At", "date", "arh.changed_at"),
                new("code", "Rule Code", "text", "arh.code"),
                new("module", "Module", "text", "arh.module"),
                new("changedBy", "Changed By", "text", "arh.changed_by"),
                new("changes", "Changes JSON", "text", "arh.changes_json")
            ]),

        // Additional inbuilt catalog sources
        new(
            "customs-cha",
            "Customs & CHA",
            DbGate,
            """
            FROM public.inventory_customs cus
            LEFT JOIN public.inventory_containers ic
              ON ic.client_id = cus.client_id AND ic.site_id = cus.site_id AND UPPER(ic.container_no) = UPPER(cus.container_no)
            """,
            "cus.client_id = @clientId AND cus.site_id = @siteId",
            "ic.gate_in_at",
            "containerNo",
            true,
            [
                new("containerNo", "Container No", "text", "cus.container_no"),
                new("customsStatus", "Customs Status", "text", "cus.customs_status"),
                new("billOfEntry", "Bill of Entry", "text", "COALESCE(cus.bill_of_entry, ic.boe_no, '')"),
                new("cha", "CHA", "text", "COALESCE(ic.cha, '')"),
                new("customerName", "Customer", "text", "COALESCE(ic.customer_name, '')"),
                new("gateInAt", "Gate In At", "date", "ic.gate_in_at")
            ]),

        new(
            "task-exceptions",
            "Task Exceptions",
            DbYardOps,
            "FROM public.yard_tasks t",
            "t.client_id = @clientId AND t.site_id = @siteId AND t.is_deleted = false AND (t.sla IN ('AT_RISK', 'BREACHED') OR t.status IN ('FAILED', 'CANCELLED') OR t.override_reason IS NOT NULL)",
            "t.created_at",
            "createdAt",
            false,
            [
                new("id", "Task ID", "text", "t.id"),
                new("type", "Type", "text", "t.type"),
                new("status", "Status", "text", "t.status"),
                new("sla", "SLA", "text", "t.sla"),
                new("containerNo", "Container No", "text", "t.container_no"),
                new("overrideReason", "Override Reason", "text", "COALESCE(t.override_reason, '')"),
                new("createdAt", "Created At", "date", "t.created_at")
            ]),

        new(
            "yard-exceptions",
            "Yard Exceptions",
            DbAlerts,
            "FROM public.alerts a",
            "a.client_id = @clientId AND a.site_id = @siteId AND a.module IN ('YARD', 'YARD_OPS', 'INVENTORY')",
            "a.raised_at",
            "raisedAt",
            false,
            [
                new("alertNumber", "Alert No", "text", "a.alert_number"),
                new("code", "Code", "text", "a.code"),
                new("level", "Severity", "text", "a.level"),
                new("status", "Status", "text", "a.status"),
                new("title", "Title", "text", "a.title"),
                new("containerNo", "Container No", "text", "COALESCE(a.container_no, '')"),
                new("raisedAt", "Raised At", "date", "a.raised_at")
            ]),

        new(
            "operator-exceptions",
            "Operator Exceptions",
            DbAlerts,
            "FROM public.alerts a",
            "a.client_id = @clientId AND a.site_id = @siteId AND (a.operator_id IS NOT NULL OR a.module = 'OPERATOR')",
            "a.raised_at",
            "raisedAt",
            false,
            [
                new("alertNumber", "Alert No", "text", "a.alert_number"),
                new("operatorId", "Operator", "text", "COALESCE(a.operator_id, '')"),
                new("code", "Code", "text", "a.code"),
                new("level", "Severity", "text", "a.level"),
                new("status", "Status", "text", "a.status"),
                new("title", "Title", "text", "a.title"),
                new("raisedAt", "Raised At", "date", "a.raised_at")
            ]),

        new(
            "inventory-exceptions",
            "Inventory Exceptions",
            DbGate,
            "FROM public.inventory_containers ic",
            "ic.client_id = @clientId AND ic.site_id = @siteId AND (ic.damage_flag = true OR ic.hazardous = true OR ic.current_location IS NULL OR ic.current_location = '')",
            "COALESCE(ic.gate_in_at, ic.created_at)",
            "gateInAt",
            false,
            [
                new("containerNo", "Container No", "text", "ic.container_no"),
                new("status", "Status", "text", "ic.status"),
                new("currentLocation", "Location", "text", "COALESCE(ic.current_location, '')"),
                new("damageFlag", "Damage", "text", "CASE WHEN ic.damage_flag THEN 'Yes' ELSE 'No' END"),
                new("hazardous", "Hazardous", "text", "CASE WHEN ic.hazardous THEN 'Yes' ELSE 'No' END"),
                new("conditionNote", "Condition Note", "text", "COALESCE(ic.condition_note, '')"),
                new("gateInAt", "Gate In At", "date", "COALESCE(ic.gate_in_at, ic.created_at)")
            ]),

        new(
            "device-exceptions",
            "Device Exceptions",
            DbAlerts,
            "FROM public.device_statuses ds",
            "ds.client_id = @clientId AND ds.site_id = @siteId AND (UPPER(ds.status) <> 'ONLINE' OR UPPER(ds.health) <> 'GOOD')",
            "ds.last_seen_at",
            "lastSeenAt",
            false,
            [
                new("deviceId", "Device ID", "text", "ds.device_id"),
                new("name", "Device Name", "text", "ds.name"),
                new("type", "Type", "text", "ds.type"),
                new("status", "Status", "text", "ds.status"),
                new("health", "Health", "text", "ds.health"),
                new("reason", "Reason", "text", "COALESCE(ds.reason, '')"),
                new("lastSeenAt", "Last Seen At", "date", "ds.last_seen_at")
            ]),

        new(
            "security-exceptions",
            "Security Holds & Exceptions",
            DbAlerts,
            "FROM public.system_security_holds ssh",
            "ssh.client_id = @clientId AND ssh.site_id = @siteId",
            "ssh.placed_at",
            "placedAt",
            false,
            [
                new("containerNo", "Container No", "text", "ssh.container_no"),
                new("holdType", "Hold Type", "text", "ssh.hold_type"),
                new("triggerAlertCode", "Trigger Code", "text", "ssh.trigger_alert_code"),
                new("reason", "Reason", "text", "ssh.reason"),
                new("status", "Status", "text", "ssh.status"),
                new("placedAt", "Placed At", "date", "ssh.placed_at"),
                new("releasedAt", "Released At", "date", "ssh.released_at")
            ])
    ];

    private static readonly IReadOnlyList<InbuiltReportDefinition> InbuiltList =
    [
        new("yard/executive", "Executive KPI Summary", "executive-kpis"),
        new("yard/gate-operations", "Gate Operations", "gate"),
        new("yardmap/yard-utilization", "Yard Utilization", "yard-utilization"),
        new("yardmap/location-list", "Location List", "location-list"),
        new("yardmap/movement-trend", "Movement Trend", "yard"),
        new("tasks/task-list", "Task List", "tasks"),
        new("equipment/equipment-register", "Equipment Register", "equipment"),
        new("equipment/gate-master", "Gate Master", "gate-master"),
        new("equipment/sensor-master", "Sensor Master", "sensor-master"),
        new("gate/gate-passes", "Gate Passes", "gate-passes"),
        new("gate/gate-pass-list", "Gate Pass List", "gate-passes"),
        new("containers/dwell-aging", "Dwell Time & Aging", "inventory"),
        new("customs/customs-cha", "Customs & CHA", "customs-cha"),
        new("exceptions/alerts", "Alerts", "alerts"),
        new("exceptions/gate-exceptions", "Gate Exceptions", "gate-exceptions"),
        new("exceptions/task-exceptions", "Task Exceptions", "task-exceptions"),
        new("exceptions/yard-exceptions", "Yard Exceptions", "yard-exceptions"),
        new("exceptions/operator-exceptions", "Operator Exceptions", "operator-exceptions"),
        new("exceptions/hold-exceptions", "Hold Exceptions", "holds"),
        new("exceptions/inventory-exceptions", "Inventory Exceptions", "inventory-exceptions"),
        new("exceptions/device-exceptions", "Device Exceptions", "device-exceptions"),
        new("exceptions/security-exceptions", "Security Exceptions", "security-exceptions"),
        new("audit/container-history", "Container History", "container-history"),
        new("audit/task-audit", "Task Audit", "task-audit"),
        new("audit/alert-settings-changes", "Alert Settings Changes", "alert-settings-changes")
    ];

    public static readonly IReadOnlySet<string> CustomBuilderSourceIds = new HashSet<string>(
        [
            "gate", "executive-kpis", "inventory", "tasks", "yard", "gate-passes", "alerts",
            "gate-exceptions", "holds", "yard-utilization", "location-list", "equipment",
            "gate-master", "sensor-master", "container-history", "task-audit", "alert-settings-changes"
        ],
        StringComparer.OrdinalIgnoreCase);

    private static readonly Dictionary<string, ReportSourceDefinition> SourcesById =
        SourcesList.ToDictionary(s => s.SourceId, StringComparer.OrdinalIgnoreCase);

    private static readonly Dictionary<string, InbuiltReportDefinition> InbuiltByKey =
        InbuiltList.ToDictionary(r => r.CatalogKey, StringComparer.OrdinalIgnoreCase);

    public static ReportSourceDefinition? TryGetSource(string? sourceId)
        => string.IsNullOrWhiteSpace(sourceId) ? null : SourcesById.GetValueOrDefault(sourceId.Trim());

    public static InbuiltReportDefinition? TryGetInbuilt(string? catalogKey)
        => string.IsNullOrWhiteSpace(catalogKey) ? null : InbuiltByKey.GetValueOrDefault(catalogKey.Trim());
}
