/**
 * The alerts from "CFS portal alerts: backend requirements by module" (PN 120 + proposed), so Settings > Alert Triggers
 * shows every alert even before the alerts service answers. Codes match the backend's AlertCatalog; its module names too.
 * [code, module, title, level, raised when, system action]
 */
type Row = [string, string, string, string, string, string];

const ROWS: Row[] = [
  // 1. Gate in
  ['GATE_IN_CONTAINER_MISMATCH', 'GATE_IN', 'Container no. mismatch', 'HIGH', 'Container number read differs from the authorised transaction', 'Block gate in, security hold'],
  ['GATE_IN_TRUCK_MISMATCH', 'GATE_IN', 'Truck no. mismatch', 'HIGH', 'Truck number read differs from the authorised transaction', 'Block gate in, security hold'],
  ['GATE_IN_HOLD_OR_SCAN', 'GATE_IN', 'Hold or scan list at gate in', 'HIGH', 'Container has an active hold, is on the scan list, or the scan list is awaited', 'Apply scan hold'],
  ['GATE_OCR_NOT_READ', 'GATE_IN', 'OCR could not read', 'MEDIUM', 'Camera could not read the container or truck number', 'Gate user enters it against the image'],
  ['GATE_OCR_LOW_CONFIDENCE', 'GATE_IN', 'OCR low confidence', 'MEDIUM', 'OCR confidence is below the limit (90%)', 'Send to review'],
  ['GATE_MANUAL_ENTRY', 'GATE_IN', 'Manual gate entry', 'MEDIUM', 'Gate in was done by manual or emergency entry', 'Save reason, user and approver'],
  ['GATE_CONTAINER_DAMAGED', 'GATE_IN', 'Container damaged', 'MEDIUM', 'Damage is flagged at gate in', 'Send to review'],
  // 2. Gate out
  ['GATE_OUT_MISMATCH', 'GATE_OUT', 'Container or truck mismatch', 'CRITICAL', 'Container or truck differs from the gate-in record', 'Block gate pass and exit'],
  ['GATE_OUT_SEAL_MISMATCH', 'GATE_OUT', 'Seal mismatch', 'CRITICAL', 'Seal number differs from the system record', 'Block gate pass and exit'],
  ['GATE_OUT_ACTIVE_HOLD', 'GATE_OUT', 'Active hold at gate out', 'CRITICAL', 'A hold is active, even if it came after the gate pass', 'Block exit, cancel the gate pass'],
  ['GATE_OUT_TASK_MISSING', 'GATE_OUT', 'Task missing', 'HIGH', 'Required task is missing or not completed', 'Block gate pass'],
  ['GATE_OUT_DOCUMENT_MISSING', 'GATE_OUT', 'Document missing', 'HIGH', 'Gate pass, release or supporting document is missing', 'Block gate pass'],
  ['GATE_OUT_OPEN_ALERT', 'GATE_OUT', 'Open critical alert', 'HIGH', 'Container still has an unresolved Critical alert', 'Block gate pass and exit'],
  ['GATE_OUT_STATUS_UNKNOWN', 'GATE_OUT', 'Status cannot be checked', 'HIGH', 'Live status cannot be checked because a system is down', 'Keep the truck at the gate'],
  // 3. Tasks
  ['TASK_WRONG_DESTINATION', 'TASKS', 'Wrong destination', 'CRITICAL', "Drop slot differs from the task's planned destination", 'Save actual slot, security hold'],
  ['TASK_EXPIRED_USED', 'TASKS', 'Expired task used', 'CRITICAL', 'A container is moved on an expired task', 'Security hold'],
  ['TASK_HELD_CONTAINER', 'TASKS', 'Task for held container', 'HIGH', 'A delivery or loading task is tried for a held container', 'Reject the task'],
  ['TASK_DESTINATION_PENDING', 'TASKS', 'Destination pending', 'MEDIUM', 'Auto gate-in task has no destination after the set time', 'Do not allow Start'],
  ['TASK_OVERDUE', 'TASKS', 'Task overdue', 'MEDIUM', 'Task passed its due time', ''],
  ['TASK_DUE_SOON', 'TASKS', 'Task due soon', 'LOW', 'Task is close to its due time', ''],
  ['TASK_DESTINATION_OVERRIDDEN', 'TASKS', 'Destination changed', 'LOW', 'Planner changed the suggested destination', 'Save old value, new value, reason and user'],
  // 4. Yard
  ['YARD_MOVE_WITHOUT_TASK', 'YARD', 'Move without task', 'CRITICAL', 'Pick or drop matches no active task and is not a valid shuffle', 'Save real location, security hold'],
  ['YARD_SHUFFLE_OUTSIDE_BLOCK', 'YARD', 'Shuffle outside block', 'HIGH', 'Shuffled container is dropped outside its block without its own task', 'Security hold until verified'],
  ['YARD_POSITION_MISMATCH', 'YARD', 'Position mismatch', 'HIGH', 'Actual block, bay, row or tier differs from the recorded position', 'Ask for a physical check'],
  ['YARD_RESTRICTED_AREA', 'YARD', 'Restricted area', 'HIGH', 'Container is moved to a secluded, dark or restricted zone', 'Ask for a physical check'],
  ['YARD_AFTER_HOURS_MOVE', 'YARD', 'After-hours move', 'HIGH', 'High-risk container moves at night or on a holiday without approval', 'Security hold'],
  ['YARD_PICK_NOT_DROPPED', 'YARD', 'Picked, not dropped', 'MEDIUM', 'Pick event has no drop event within the set time', 'Mark location unverified'],
  ['YARD_UNKNOWN_LOCATION', 'YARD', 'Unknown location', 'MEDIUM', 'Drop GPS point matches no slot', 'Save GPS and nearest slot'],
  ['YARD_CONTAINER_UNVERIFIED', 'YARD', 'Container unverified', 'MEDIUM', 'OCR is low, check digit fails, or the number differs from the slot record', 'Supervisor confirms from the image'],
  // 5. Stacker operator
  ['OPERATOR_HELD_CONTAINER', 'OPERATOR', 'Held container handled', 'CRITICAL', 'Operator tries to handle a container on any hold', 'Block; save operator, equipment, time'],
  ['OPERATOR_WRONG_CONTAINER', 'OPERATOR', 'Wrong container picked', 'CRITICAL', 'Picked container is not the one on the task', 'Stop the task, tell the supervisor'],
  ['OPERATOR_MOVE_REQUEST', 'OPERATOR', 'Manual move request', 'MEDIUM', 'Operator asks for a manual move', 'Send for approval'],
  ['OPERATOR_WRONG_EQUIPMENT', 'OPERATOR', 'Wrong equipment', 'MEDIUM', 'Equipment or operator differs from the one assigned', 'Ask for reassignment'],
  // 6. Customs holds
  ['HOLD_RELEASE_DENIED', 'HOLDS', 'Hold release denied', 'CRITICAL', 'User without the release role tries to release, or the Customs reference is missing', 'Reject; save user and action'],
  ['HOLD_MOVE_ATTEMPT', 'HOLDS', 'Held container moved', 'CRITICAL', 'Held container is moved without proper authority', 'Block or security hold'],
  ['HOLD_PLACED', 'HOLDS', 'Hold placed', 'HIGH', 'A new Regulatory Hold is placed', 'Stop open tasks, cancel gate passes'],
  ['HOLD_NOT_IN_ZONE', 'HOLDS', 'Not in Hold Zone', 'HIGH', 'Seized, detained or high-risk container is outside the Hold Zone', 'Ask for a task to the Hold Zone'],
  ['HOLD_RELEASED', 'HOLDS', 'Hold released', 'LOW', 'A hold is released', 'Tell yard and gate users'],
  // 7. Inventory and dwell
  ['DWELL_OVER_30_DAYS', 'INVENTORY', 'Dwell over 30 days', 'HIGH', 'Container is in the CFS for more than 30 days', 'Security hold'],
  ['INVENTORY_MOVE_NO_TASK', 'INVENTORY', 'Location edited without task', 'HIGH', 'Location is edited in Inventory without a task or approved reason', 'Reject the change'],
  ['INVENTORY_DUPLICATE', 'INVENTORY', 'Duplicate container', 'HIGH', 'Same container is shown in two places', 'Ask for a physical check'],
  ['INVENTORY_RECORD_EDITED', 'INVENTORY', 'Record edited after validation', 'MEDIUM', 'Container, seal or hold value is changed after validation', 'Save old and new value'],
  ['DWELL_NEAR_30_DAYS', 'INVENTORY', 'Dwell near 30 days', 'LOW', 'Container is close to 30 days (day 25)', ''],
  // 8. Equipment and sensors
  ['DEVICE_GATE_CAMERA_OFFLINE', 'DEVICES', 'Gate camera offline', 'HIGH', 'Gate ANPR or OCR camera goes offline', 'Gate user verifies manually'],
  ['DEVICE_EDGE_BOX_OFFLINE', 'DEVICES', 'Edge box offline', 'HIGH', 'Stacker edge box goes offline', "Mark that stacker's moves unverified"],
  ['DEVICE_GPS_OFFLINE', 'DEVICES', 'GPS offline', 'HIGH', 'Stacker RTK GPS sends no position', 'Mark drop locations unverified'],
  ['DEVICE_STACKER_CAMERA_OFFLINE', 'DEVICES', 'Stacker camera offline', 'HIGH', 'Bullet or dome camera goes offline', 'Ask for manual container check'],
  ['DEVICE_SENSOR_OFFLINE', 'DEVICES', 'Sensor offline', 'HIGH', 'Inclination or proximity sensor or IO master sends no data', 'Mark pick, drop and tier unverified'],
  ['DEVICE_CCTV_OFFLINE', 'DEVICES', 'CCTV offline', 'HIGH', 'A CCTV camera goes offline', 'Tell the control room'],
  ['DEVICE_NETWORK_DOWN', 'DEVICES', 'Network down', 'HIGH', 'Several devices at one gate or stacker go offline together', 'One alert for the group'],
  ['DEVICE_SWITCHED_OFF', 'DEVICES', 'Device switched off', 'HIGH', 'A device is turned off during working hours', 'Save user and reason'],
  ['DEVICE_OFF_DURING_TASK', 'DEVICES', 'Device off during task', 'CRITICAL', 'Stacker device goes offline while a task is in progress', 'Tell the supervisor'],
  ['DEVICE_FLAPPING', 'DEVICES', 'Device flapping', 'MEDIUM', 'Device goes on and off repeatedly (3 times in 30 minutes)', 'One alert, not one per change'],
  ['DEVICE_MAINTENANCE_OVERDUE', 'DEVICES', 'Maintenance overdue', 'MEDIUM', 'Device is still in maintenance after its planned end time', ''],
  ['DEVICE_BACK_ONLINE', 'DEVICES', 'Device back online', 'LOW', 'Device recovers', 'Close the offline alert'],
  ['DEVICE_CAMERA_BLOCKED', 'DEVICES', 'Camera blocked', 'HIGH', 'Camera is blocked, moved, dark or blurred', 'Tell the control room'],
  ['DEVICE_RECORDER_FAILED', 'DEVICES', 'Recorder failed', 'HIGH', 'CCTV recorder stops or storage fails', 'Tell the control room'],
  ['DEVICE_STORAGE_LOW', 'DEVICES', 'Storage low', 'HIGH', 'Storage is nearly full or cannot keep 180 days', 'Tell the control room'],
  ['DEVICE_LOW_FRAME_RATE', 'DEVICES', 'Low frame rate', 'MEDIUM', 'Camera frame rate is below the limit', ''],
  ['DEVICE_EDGE_BOX_HEALTH', 'DEVICES', 'Edge box health', 'MEDIUM', 'Edge box CPU, memory, disk or temperature is above the limit', ''],
  ['DEVICE_GPS_POOR_FIX', 'DEVICES', 'GPS poor fix', 'MEDIUM', 'GPS has no RTK fix or accuracy is worse than the limit', 'Mark drop locations unverified'],
  ['DEVICE_SENSOR_BAD_READING', 'DEVICES', 'Sensor bad reading', 'MEDIUM', 'Sensor value is stuck, missing or out of range', 'Ask for a sensor check'],
  ['DEVICE_TIME_NOT_SYNCED', 'DEVICES', 'Clock not synced', 'MEDIUM', 'Device clock differs from server time by more than the limit', 'Flag its events'],
  // 9. Users, roles and system
  ['SYSTEM_INTERFACE_DOWN', 'SECURITY', 'Interface down', 'HIGH', 'Gate, yard, hold or Parking AI interface fails', 'Log the failure, retry'],
  ['AUTH_REPEATED_FAILURE', 'SECURITY', 'Repeated failed logins', 'MEDIUM', 'Repeated failed logins for one user', 'Lock by policy'],
  ['AUTH_BLOCKED_ACTION', 'SECURITY', 'Blocked action attempts', 'MEDIUM', 'User repeatedly tries actions their role does not allow', 'Log the attempts'],
  ['ROLE_CHANGED', 'SECURITY', 'Role changed', 'LOW', "A user's role or permission is changed", 'Save old and new value'],
  ['PATTERN_REPEATED_EXCEPTION', 'SECURITY', 'Repeated exceptions', 'MEDIUM', 'The same operator, equipment, customer or gate user keeps appearing in exceptions', 'Send to the senior reviewer'],
  // 10. Modules not built yet
  ['SEAL_MISMATCH', 'SEAL_EXAM', 'Seal mismatch at examination', 'CRITICAL', 'Seal differs from the record before cutting, or shows tampering', 'Stop cutting, security hold'],
  ['SEAL_NEW_MISSING', 'SEAL_EXAM', 'New seal missing', 'HIGH', 'Container leaves examination without a new seal number and photo', ''],
  ['EIR_CFS_MISMATCH', 'EIR', 'EIR CFS mismatch', 'HIGH', 'Destination CFS or CFS code on the EIR is not ours', 'Block gate in'],
  ['EIR_UNCLEAR', 'EIR', 'EIR unclear', 'MEDIUM', 'EIR value or scan stamp is missing or unreadable', ''],
  ['LCL_PACKAGE_VARIANCE', 'LCL_WAREHOUSE', 'Package count variance', 'HIGH', 'Package count differs', 'Stop the next task'],
  ['EXPORT_NO_LEO', 'EXPORT', 'No Let Export Order', 'HIGH', 'Gate out is tried without a Let Export Order', ''],
  ['EXPORT_PACKAGE_MISMATCH', 'EXPORT', 'Package mismatch', 'HIGH', 'Packages received differ from the Shipping Bill', ''],
  ['TRANSIT_DEVIATION', 'PORT_TRANSIT', 'Transit deviation', 'HIGH', 'Route deviation, long stop, delay or lost tracking', ''],
];

/** Modules of the doc that are not built yet. */
export const FUTURE_MODULES = ['SEAL_EXAM', 'EIR', 'LCL_WAREHOUSE', 'EXPORT', 'PORT_TRANSIT'];

/** Module names as the app's menu calls them. */
export const MODULE_LABELS: Record<string, string> = {
  GATE_IN: 'Gate In',
  GATE_OUT: 'Gate Out',
  TASKS: 'Tasks',
  YARD: 'Yard Map & Events',
  OPERATOR: 'Stacker Operator',
  HOLDS: 'Customs Holds',
  INVENTORY: 'Inventory & Dwell',
  DEVICES: 'Equipment & Sensors',
  SECURITY: 'Users & System',
  SEAL_EXAM: 'Seal & Examination',
  EIR: 'EIR',
  LCL_WAREHOUSE: 'LCL & Warehouse',
  EXPORT: 'Export',
  PORT_TRANSIT: 'Port to CFS',
};

export interface CatalogEntry {
  code: string;
  module: string;
  title: string;
  level: string;
  raiseWhen: string;
  action: string;
}

export const ALERT_CATALOG: CatalogEntry[] = ROWS.map(([code, module, title, level, raiseWhen, action]) => ({ code, module, title, level, raiseWhen, action }));
