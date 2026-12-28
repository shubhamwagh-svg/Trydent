using System.Globalization;
using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Common;
using CFS.YardOps.Application.Tasks.DTOs;
using CFS.YardOps.Domain.Entities;
using CFS.YardOps.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace CFS.YardOps.Application.Tasks.Services;

public interface IOperatorOperationsService
{
    Task<OperatorProfileDto> GetMyProfileAsync(
        Guid clientId,
        Guid siteId,
        Guid userId,
        string? userName,
        CancellationToken ct);

    Task<OperatorShiftDto> GetShiftAsync(
        Guid clientId,
        Guid siteId,
        Guid userId,
        string? userName,
        string? date,
        CancellationToken ct);

    Task<OperatorShiftDto> StartShiftAsync(
        Guid clientId,
        Guid siteId,
        Guid userId,
        string? userName,
        CancellationToken ct);

    Task<OperatorShiftDto> EndShiftAsync(
        Guid clientId,
        Guid siteId,
        Guid userId,
        string? userName,
        CancellationToken ct);

    Task<OperatorShiftDto> StartBreakAsync(
        Guid clientId,
        Guid siteId,
        Guid userId,
        string? userName,
        CancellationToken ct);

    Task<OperatorShiftDto> EndBreakAsync(
        Guid clientId,
        Guid siteId,
        Guid userId,
        string? userName,
        CancellationToken ct);

    Task<IReadOnlyList<OperatorMoveDto>> GetMyMovesAsync(
        Guid clientId,
        Guid siteId,
        Guid userId,
        string? userName,
        string? date,
        CancellationToken ct);

    Task<IReadOnlyList<OperatorSessionDto>> GetSessionsAsync(
        Guid clientId,
        Guid siteId,
        CancellationToken ct);

    Task<IReadOnlyList<YardOccupancyItemDto>> GetYardOccupancyAsync(
        Guid clientId,
        Guid siteId,
        string? block,
        CancellationToken ct);

    Task<OperatorTaskCountsDto> GetMyTaskCountsAsync(
        Guid clientId,
        Guid siteId,
        Guid userId,
        string? userName,
        string? view,
        bool? mineOnly,
        CancellationToken ct,
        IReadOnlyList<string>? userAliases = null);
}

public sealed class OperatorOperationsService(
    IYardOpsDbContext db,
    IOperatorAlertCountReader? alertCountReader = null,
    IAdminUserAliasReader? adminUserAliasReader = null) : IOperatorOperationsService
{
    private static readonly TimeSpan IstOffset = TimeSpan.FromHours(5.5);

    public async Task<OperatorProfileDto> GetMyProfileAsync(
        Guid clientId,
        Guid siteId,
        Guid userId,
        string? userName,
        CancellationToken ct)
    {
        var userKey = userId != Guid.Empty ? userId.ToString("D") : (userName?.Trim() ?? string.Empty);
        var (matchedOp, idAliases, nameAliases) = await ResolveOperatorIdentityAsync(clientId, siteId, userId, userName, ct);

        var equipment = await FindAssignedEquipmentAsync(clientId, siteId, idAliases, nameAliases, ct);

        if (equipment is null && (idAliases.Count > 0 || nameAliases.Count > 0))
        {
            var eqFromTask = await db.Tasks.AsNoTracking()
                .Where(t => (clientId == Guid.Empty || t.ClientId == clientId)
                         && (siteId == Guid.Empty || t.SiteId == siteId)
                         && !t.IsDeleted
                         && t.EquipmentId != null
                         && t.EquipmentId != ""
                         && ((t.OperatorId != null && idAliases.Contains(t.OperatorId.ToUpper()))
                             || (t.OperatorName != null && nameAliases.Contains(t.OperatorName.ToUpper()))))
                .OrderByDescending(t => t.UpdatedAt)
                .Select(t => t.EquipmentId)
                .FirstOrDefaultAsync(ct);

            if (!string.IsNullOrWhiteSpace(eqFromTask))
            {
                equipment = await db.Equipment.AsNoTracking()
                    .FirstOrDefaultAsync(e => (clientId == Guid.Empty || e.ClientId == clientId) && e.EquipmentId == eqFromTask, ct);
            }
        }

        string? zone = !string.IsNullOrWhiteSpace(equipment?.CurrentLocation) ? equipment!.CurrentLocation : null;
        if (string.IsNullOrWhiteSpace(zone) && (idAliases.Count > 0 || nameAliases.Count > 0))
        {
            var activeSlot = await db.Tasks.AsNoTracking()
                .Where(t => (clientId == Guid.Empty || t.ClientId == clientId)
                         && (siteId == Guid.Empty || t.SiteId == siteId)
                         && !t.IsDeleted
                         && t.Status != YardTaskStatus.COMPLETED
                         && t.Status != YardTaskStatus.CANCELLED
                         && ((t.OperatorId != null && idAliases.Contains(t.OperatorId.ToUpper()))
                             || (t.OperatorName != null && nameAliases.Contains(t.OperatorName.ToUpper()))))
                .OrderByDescending(t => t.UpdatedAt)
                .Select(t => !string.IsNullOrWhiteSpace(t.Destination) ? t.Destination : t.Source)
                .FirstOrDefaultAsync(ct);

            if (!string.IsNullOrWhiteSpace(activeSlot))
            {
                zone = activeSlot.Split('-', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? activeSlot;
            }
        }

        var todayStr = ToIstDateString(DateTimeOffset.UtcNow);
        var todayShift = await FindShiftAsync(clientId, siteId, userKey, matchedOp?.OperatorId, todayStr, ct);

        var shiftStart = todayShift?.StartedAt.HasValue == true
            ? todayShift.StartedAt.Value.ToOffset(IstOffset).ToString("HH:mm", CultureInfo.InvariantCulture)
            : "06:00";
        var shiftEnd = todayShift?.EndedAt.HasValue == true
            ? todayShift.EndedAt.Value.ToOffset(IstOffset).ToString("HH:mm", CultureInfo.InvariantCulture)
            : "14:00";

        var displayName = !string.IsNullOrWhiteSpace(matchedOp?.Name)
            ? matchedOp.Name
            : (!string.IsNullOrWhiteSpace(userName) ? userName.Trim() : userKey);

        var badge = !string.IsNullOrWhiteSpace(matchedOp?.OperatorId)
            ? matchedOp.OperatorId
            : (userId != Guid.Empty ? userId.ToString("N")[..6].ToUpperInvariant() : userName);

        var equipmentName = equipment is null
            ? null
            : (!string.IsNullOrWhiteSpace(equipment.MakeModel)
                ? $"{equipment.Type} {equipment.MakeModel}".Trim()
                : (!string.IsNullOrWhiteSpace(equipment.Type) ? equipment.Type : equipment.EquipmentId));

        return new OperatorProfileDto(
            Id: matchedOp is not null && matchedOp.Id != Guid.Empty ? matchedOp.Id.ToString("D") : userKey,
            Name: displayName,
            Badge: badge,
            EquipmentId: equipment?.EquipmentId,
            EquipmentName: equipmentName,
            Zone: zone,
            ShiftStart: shiftStart,
            ShiftEnd: shiftEnd,
            BatteryPercent: null);
    }

    public async Task<OperatorShiftDto> GetShiftAsync(
        Guid clientId,
        Guid siteId,
        Guid userId,
        string? userName,
        string? date,
        CancellationToken ct)
    {
        var shiftDate = ParseShiftDateOrToday(date);
        var userKey = NormalizeUserKey(userId, userName);
        var (matchedOp, _, _) = await ResolveOperatorIdentityAsync(clientId, siteId, userId, userName, ct);

        var shift = await FindShiftAsync(clientId, siteId, userKey, matchedOp?.OperatorId, shiftDate, ct);
        return shift is null ? new OperatorShiftDto(null, null, [], 0) : MapShiftDto(shift);
    }

    public async Task<OperatorShiftDto> StartShiftAsync(
        Guid clientId,
        Guid siteId,
        Guid userId,
        string? userName,
        CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var shiftDate = ToIstDateString(now);
        var userKey = NormalizeUserKey(userId, userName);
        var (matchedOp, _, _) = await ResolveOperatorIdentityAsync(clientId, siteId, userId, userName, ct);

        var shift = await FindShiftForUpdateAsync(clientId, siteId, userKey, matchedOp?.OperatorId, shiftDate, ct);
        if (shift is null)
        {
            shift = new OperatorShift
            {
                ClientId = clientId,
                SiteId = siteId,
                UserId = userKey,
                OperatorId = matchedOp?.OperatorId,
                OperatorName = !string.IsNullOrWhiteSpace(matchedOp?.Name) ? matchedOp.Name : userName,
                ShiftDate = shiftDate,
                StartedAt = now,
                CreatedAt = now,
                UpdatedAt = now
            };
            await db.OperatorShifts.AddAsync(shift, ct);
        }
        else
        {
            shift.StartedAt ??= now;
            if (shift.EndedAt.HasValue)
            {
                shift.EndedAt = null;
            }
            shift.OperatorId ??= matchedOp?.OperatorId;
            shift.OperatorName ??= !string.IsNullOrWhiteSpace(matchedOp?.Name) ? matchedOp.Name : userName;
            shift.UpdatedAt = now;
        }

        await db.SaveChangesAsync(ct);
        return MapShiftDto(shift);
    }

    public async Task<OperatorShiftDto> EndShiftAsync(
        Guid clientId,
        Guid siteId,
        Guid userId,
        string? userName,
        CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var shiftDate = ToIstDateString(now);
        var userKey = NormalizeUserKey(userId, userName);
        var (matchedOp, _, _) = await ResolveOperatorIdentityAsync(clientId, siteId, userId, userName, ct);

        var shift = await FindShiftForUpdateAsync(clientId, siteId, userKey, matchedOp?.OperatorId, shiftDate, ct);
        if (shift is null || !shift.StartedAt.HasValue)
        {
            throw new BadRequestException("Shift has not been started for today.");
        }

        foreach (var openBreak in shift.Breaks.Where(b => !b.EndAt.HasValue))
        {
            openBreak.EndAt = now;
        }

        shift.EndedAt ??= now;
        shift.UpdatedAt = now;
        await db.SaveChangesAsync(ct);
        return MapShiftDto(shift);
    }

    public async Task<OperatorShiftDto> StartBreakAsync(
        Guid clientId,
        Guid siteId,
        Guid userId,
        string? userName,
        CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var shiftDate = ToIstDateString(now);
        var userKey = NormalizeUserKey(userId, userName);
        var (matchedOp, _, _) = await ResolveOperatorIdentityAsync(clientId, siteId, userId, userName, ct);

        var shift = await FindShiftForUpdateAsync(clientId, siteId, userKey, matchedOp?.OperatorId, shiftDate, ct);
        if (shift is null)
        {
            shift = new OperatorShift
            {
                ClientId = clientId,
                SiteId = siteId,
                UserId = userKey,
                OperatorId = matchedOp?.OperatorId,
                OperatorName = !string.IsNullOrWhiteSpace(matchedOp?.Name) ? matchedOp.Name : userName,
                ShiftDate = shiftDate,
                StartedAt = now,
                CreatedAt = now,
                UpdatedAt = now
            };
            await db.OperatorShifts.AddAsync(shift, ct);
        }
        else if (shift.EndedAt.HasValue)
        {
            throw new BadRequestException("Cannot start a break after the shift has ended.");
        }
        else
        {
            shift.StartedAt ??= now;
        }

        if (!shift.Breaks.Any(b => !b.EndAt.HasValue))
        {
            shift.Breaks.Add(new OperatorShiftBreak
            {
                ShiftId = shift.Id,
                StartAt = now
            });
        }

        shift.UpdatedAt = now;
        await db.SaveChangesAsync(ct);
        return MapShiftDto(shift);
    }

    public async Task<OperatorShiftDto> EndBreakAsync(
        Guid clientId,
        Guid siteId,
        Guid userId,
        string? userName,
        CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var shiftDate = ToIstDateString(now);
        var userKey = NormalizeUserKey(userId, userName);
        var (matchedOp, _, _) = await ResolveOperatorIdentityAsync(clientId, siteId, userId, userName, ct);

        var shift = await FindShiftForUpdateAsync(clientId, siteId, userKey, matchedOp?.OperatorId, shiftDate, ct);
        if (shift is null)
        {
            return new OperatorShiftDto(null, null, [], 0);
        }

        var changed = false;
        foreach (var openBreak in shift.Breaks.Where(b => !b.EndAt.HasValue))
        {
            openBreak.EndAt = now;
            changed = true;
        }

        if (changed)
        {
            shift.UpdatedAt = now;
            await db.SaveChangesAsync(ct);
        }

        return MapShiftDto(shift);
    }

    public async Task<IReadOnlyList<OperatorMoveDto>> GetMyMovesAsync(
        Guid clientId,
        Guid siteId,
        Guid userId,
        string? userName,
        string? date,
        CancellationToken ct)
    {
        var shiftDate = ParseShiftDateOrToday(date);
        var (dayStartUtc, dayEndUtc) = GetIstDayRangeUtc(shiftDate);
        var (_, idAliases, nameAliases) = await ResolveOperatorIdentityAsync(clientId, siteId, userId, userName, ct);

        var myTaskIds = await db.Tasks.AsNoTracking()
            .Where(t => (clientId == Guid.Empty || t.ClientId == clientId)
                     && (siteId == Guid.Empty || t.SiteId == siteId)
                     && !t.IsDeleted
                     && ((t.OperatorId != null && idAliases.Contains(t.OperatorId.ToUpper()))
                         || (t.OperatorName != null && nameAliases.Contains(t.OperatorName.ToUpper()))))
            .Select(t => t.Id)
            .ToListAsync(ct);

        var events = await db.YardEvents.AsNoTracking()
            .Where(e => (clientId == Guid.Empty || e.ClientId == clientId)
                     && (siteId == Guid.Empty || e.SiteId == siteId)
                     && e.EventTimestamp >= dayStartUtc
                     && e.EventTimestamp < dayEndUtc
                     && ((userId != Guid.Empty && e.CreatedByUserId == userId)
                         || (e.CompletedBy != null && (nameAliases.Contains(e.CompletedBy.ToUpper()) || idAliases.Contains(e.CompletedBy.ToUpper())))
                         || (e.CreatedBy != null && (nameAliases.Contains(e.CreatedBy.ToUpper()) || idAliases.Contains(e.CreatedBy.ToUpper())))
                         || (e.TaskId != null && myTaskIds.Contains(e.TaskId))))
            .OrderByDescending(e => e.EventTimestamp)
            .Take(200)
            .ToListAsync(ct);

        var result = events.Select(e => new OperatorMoveDto(
            At: e.EventTimestamp,
            ContainerNo: e.ContainerNumber,
            Action: string.Equals(e.EventType, "MANUAL_MOVE", StringComparison.OrdinalIgnoreCase)
                ? "MANUAL"
                : (e.EventStatus == YardEventStatus.Pick ? "PICK" : "DROP"),
            Slot: e.ParkingSpotName ?? string.Empty,
            TaskId: e.TaskId)).ToList();

        var representedTaskIds = events
            .Where(e => !string.IsNullOrWhiteSpace(e.TaskId))
            .Select(e => e.TaskId!)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var completedTasksWithoutEvent = await db.Tasks.AsNoTracking()
            .Where(t => (clientId == Guid.Empty || t.ClientId == clientId)
                     && (siteId == Guid.Empty || t.SiteId == siteId)
                     && !t.IsDeleted
                     && t.Status == YardTaskStatus.COMPLETED
                     && t.CompletedAt != null
                     && t.CompletedAt >= dayStartUtc
                     && t.CompletedAt < dayEndUtc
                     && !representedTaskIds.Contains(t.Id)
                     && ((t.OperatorId != null && idAliases.Contains(t.OperatorId.ToUpper()))
                         || (t.OperatorName != null && nameAliases.Contains(t.OperatorName.ToUpper()))))
            .OrderByDescending(t => t.CompletedAt)
            .Take(200)
            .ToListAsync(ct);

        foreach (var t in completedTasksWithoutEvent)
        {
            result.Add(new OperatorMoveDto(
                At: t.CompletedAt ?? t.UpdatedAt,
                ContainerNo: t.ContainerNo,
                Action: t.Type == TaskType.REHANDLE ? "MANUAL" : "DROP",
                Slot: t.Destination,
                TaskId: t.Id));
        }

        return result.OrderByDescending(x => x.At).ToList();
    }

    public async Task<IReadOnlyList<OperatorSessionDto>> GetSessionsAsync(
        Guid clientId,
        Guid siteId,
        CancellationToken ct)
    {
        var todayStr = ToIstDateString(DateTimeOffset.UtcNow);
        var (dayStartUtc, dayEndUtc) = GetIstDayRangeUtc(todayStr);

        var operators = await db.Operators.AsNoTracking()
            .Where(x => (clientId == Guid.Empty || x.ClientId == clientId)
                     && (siteId == Guid.Empty || x.SiteId == siteId))
            .OrderBy(x => x.Name)
            .ToListAsync(ct);

        var shifts = await db.OperatorShifts.AsNoTracking()
            .Where(x => (clientId == Guid.Empty || x.ClientId == clientId)
                     && (siteId == Guid.Empty || x.SiteId == siteId)
                     && x.ShiftDate == todayStr)
            .ToListAsync(ct);

        var equipments = await db.Equipment.AsNoTracking()
            .Where(x => clientId == Guid.Empty || x.ClientId == clientId)
            .ToListAsync(ct);

        var tasks = await db.Tasks.AsNoTracking()
            .Where(t => (clientId == Guid.Empty || t.ClientId == clientId)
                     && (siteId == Guid.Empty || t.SiteId == siteId)
                     && !t.IsDeleted
                     && t.Status != YardTaskStatus.CANCELLED
                     && (t.OperatorId != null || t.OperatorName != null))
            .Select(t => new
            {
                t.OperatorId,
                t.OperatorName,
                t.EquipmentId,
                t.Status,
                t.Source,
                t.Destination,
                t.CompletedAt,
                t.UpdatedAt,
                t.CreatedAt
            })
            .ToListAsync(ct);

        var sessions = new List<OperatorSessionDto>();
        var handledShiftIds = new HashSet<Guid>();

        foreach (var op in operators)
        {
            var opIdUpper = op.OperatorId?.Trim().ToUpperInvariant();
            var opGuidUpper = op.Id != Guid.Empty ? op.Id.ToString("D").ToUpperInvariant() : null;
            var opNameUpper = op.Name?.Trim().ToUpperInvariant();

            var shift = shifts.FirstOrDefault(s =>
                (!string.IsNullOrWhiteSpace(s.OperatorId) && string.Equals(s.OperatorId, op.OperatorId, StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrWhiteSpace(opGuidUpper) && string.Equals(s.UserId, opGuidUpper, StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrWhiteSpace(s.OperatorName) && string.Equals(s.OperatorName, op.Name, StringComparison.OrdinalIgnoreCase)));

            if (shift is not null)
            {
                handledShiftIds.Add(shift.Id);
            }

            var eq = equipments.FirstOrDefault(e =>
                !string.IsNullOrWhiteSpace(e.AssignedOperator) &&
                (string.Equals(e.AssignedOperator.Trim(), op.OperatorId, StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(e.AssignedOperator.Trim(), op.Name, StringComparison.OrdinalIgnoreCase) ||
                 (opGuidUpper is not null && string.Equals(e.AssignedOperator.Trim(), opGuidUpper, StringComparison.OrdinalIgnoreCase))));

            var opTasks = tasks.Where(t =>
                (!string.IsNullOrWhiteSpace(t.OperatorId) &&
                 (string.Equals(t.OperatorId, op.OperatorId, StringComparison.OrdinalIgnoreCase) ||
                  (opGuidUpper is not null && string.Equals(t.OperatorId, opGuidUpper, StringComparison.OrdinalIgnoreCase)) ||
                  (shift is not null && string.Equals(t.OperatorId, shift.UserId, StringComparison.OrdinalIgnoreCase)))) ||
                (!string.IsNullOrWhiteSpace(t.OperatorName) &&
                 !string.IsNullOrWhiteSpace(opNameUpper) &&
                 !string.IsNullOrWhiteSpace(op.Name) &&
                 string.Equals(t.OperatorName.Trim(), op.Name.Trim(), StringComparison.OrdinalIgnoreCase)))
                .ToList();

            var doneCount = opTasks.Count(t =>
                t.Status == YardTaskStatus.COMPLETED &&
                (t.CompletedAt ?? t.UpdatedAt) >= dayStartUtc &&
                (t.CompletedAt ?? t.UpdatedAt) < dayEndUtc);
            var openCount = opTasks.Count(t => t.Status != YardTaskStatus.COMPLETED);
            var activeTask = opTasks
                .Where(t => t.Status != YardTaskStatus.COMPLETED)
                .OrderByDescending(t => t.UpdatedAt)
                .FirstOrDefault();

            var equipmentId = eq?.EquipmentId ?? activeTask?.EquipmentId ?? opTasks.OrderByDescending(t => t.UpdatedAt).Select(t => t.EquipmentId).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x));
            var location = activeTask is not null
                ? (!string.IsNullOrWhiteSpace(activeTask.Destination) ? activeTask.Destination : activeTask.Source)
                : eq?.CurrentLocation;

            sessions.Add(new OperatorSessionDto(
                Name: op.Name ?? op.OperatorId ?? string.Empty,
                Badge: op.OperatorId,
                Equipment: equipmentId,
                Online: shift is { StartedAt: not null, EndedAt: null },
                Location: location,
                TasksDone: doneCount,
                TasksTotal: doneCount + openCount,
                BatteryPercent: null));
        }

        // Also include logged-in operators who started a shift even if they don't have a row in yard_operators
        foreach (var shift in shifts.Where(s => !handledShiftIds.Contains(s.Id)))
        {
            var sUserUpper = shift.UserId.Trim().ToUpperInvariant();
            var sNameUpper = shift.OperatorName?.Trim().ToUpperInvariant();

            var eq = equipments.FirstOrDefault(e =>
                !string.IsNullOrWhiteSpace(e.AssignedOperator) &&
                (string.Equals(e.AssignedOperator.Trim(), shift.UserId, StringComparison.OrdinalIgnoreCase) ||
                 (!string.IsNullOrWhiteSpace(shift.OperatorName) && string.Equals(e.AssignedOperator.Trim(), shift.OperatorName, StringComparison.OrdinalIgnoreCase))));

            var opTasks = tasks.Where(t =>
                (!string.IsNullOrWhiteSpace(t.OperatorId) && string.Equals(t.OperatorId.Trim(), sUserUpper, StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrWhiteSpace(t.OperatorName) && !string.IsNullOrWhiteSpace(sNameUpper) && string.Equals(t.OperatorName.Trim(), sNameUpper, StringComparison.OrdinalIgnoreCase)))
                .ToList();

            var doneCount = opTasks.Count(t =>
                t.Status == YardTaskStatus.COMPLETED &&
                (t.CompletedAt ?? t.UpdatedAt) >= dayStartUtc &&
                (t.CompletedAt ?? t.UpdatedAt) < dayEndUtc);
            var openCount = opTasks.Count(t => t.Status != YardTaskStatus.COMPLETED);
            var activeTask = opTasks
                .Where(t => t.Status != YardTaskStatus.COMPLETED)
                .OrderByDescending(t => t.UpdatedAt)
                .FirstOrDefault();

            var badge = !string.IsNullOrWhiteSpace(shift.OperatorId)
                ? shift.OperatorId
                : (Guid.TryParse(shift.UserId, out var ug) ? ug.ToString("N")[..6].ToUpperInvariant() : shift.UserId);

            sessions.Add(new OperatorSessionDto(
                Name: !string.IsNullOrWhiteSpace(shift.OperatorName) ? shift.OperatorName : shift.UserId,
                Badge: badge,
                Equipment: eq?.EquipmentId ?? activeTask?.EquipmentId,
                Online: shift is { StartedAt: not null, EndedAt: null },
                Location: activeTask is not null
                    ? (!string.IsNullOrWhiteSpace(activeTask.Destination) ? activeTask.Destination : activeTask.Source)
                    : eq?.CurrentLocation,
                TasksDone: doneCount,
                TasksTotal: doneCount + openCount,
                BatteryPercent: null));
        }

        return sessions.OrderByDescending(x => x.Online).ThenBy(x => x.Name).ToList();
    }

    public async Task<IReadOnlyList<YardOccupancyItemDto>> GetYardOccupancyAsync(
        Guid clientId,
        Guid siteId,
        string? block,
        CancellationToken ct)
    {
        var query = from p in db.ContainerPlacements.AsNoTracking()
                    join spot in db.ParkingSpots.AsNoTracking() on p.ParkingSpotId equals spot.Id into spotJoin
                    from s in spotJoin.DefaultIfEmpty()
                    where p.RemovedAt == null
                          && (clientId == Guid.Empty || p.ClientId == clientId)
                          && (siteId == Guid.Empty || p.SiteId == siteId)
                    select new { Placement = p, SpotCenter = s != null ? s.Center : null };

        if (!string.IsNullOrWhiteSpace(block))
        {
            var blockUpper = block.Trim().ToUpperInvariant();
            query = query.Where(x => x.Placement.Bay.ToUpper() == blockUpper);
        }

        var rows = await query
            .OrderBy(x => x.Placement.Bay)
            .ThenBy(x => x.Placement.RowCode)
            .ThenBy(x => x.Placement.LogicalStackNumber)
            .ThenBy(x => x.Placement.Tier)
            .ToListAsync(ct);

        return rows.Select(x =>
        {
            var p = x.Placement;
            var point = (p.PlacementPoint is not null && (p.PlacementPoint.Y != 0 || p.PlacementPoint.X != 0))
                ? p.PlacementPoint
                : x.SpotCenter;

            return new YardOccupancyItemDto(
                Slot: p.ParkingLocation,
                Block: p.Bay,
                Row: p.RowCode,
                Bay: p.LogicalStackNumber,
                Tier: p.Tier,
                ContainerNo: p.ContainerNumber,
                Size: p.Size == ContainerSize.Ft40 ? "40FT" : "20FT",
                Lat: point?.Y ?? 0,
                Lng: point?.X ?? 0,
                DroppedAt: p.PlacedAt);
        }).ToList();
    }

    public async Task<OperatorTaskCountsDto> GetMyTaskCountsAsync(
        Guid clientId,
        Guid siteId,
        Guid userId,
        string? userName,
        string? view,
        bool? mineOnly,
        CancellationToken ct,
        IReadOnlyList<string>? userAliases = null)
    {
        var userKey = NormalizeUserKey(userId, userName);
        var aliasKey = userAliases is { Count: > 0 }
            ? string.Join(',', userAliases.OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
            : "_";
        var cacheKey = $"{userKey}|{aliasKey}|{view ?? "_"}|{mineOnly?.ToString() ?? "_"}";
        if (YardOpsSiteReadCache.TryGet<OperatorTaskCountsDto>(clientId, siteId, "opTaskCounts", cacheKey, out var cached)
            && cached is not null)
        {
            return cached;
        }

        var (_, unifiedAliases) = await OperatorIdentityResolver.ResolveAliasesAsync(
            db,
            clientId,
            siteId,
            userId != Guid.Empty ? userId.ToString("D") : null,
            userName,
            userAliases,
            ct,
            adminUserAliasReader);

        var projections = await db.Tasks.AsNoTracking()
            .Where(x => (clientId == Guid.Empty || x.ClientId == clientId)
                     && (siteId == Guid.Empty || x.SiteId == siteId)
                     && !x.IsDeleted
                     && x.Status != YardTaskStatus.CANCELLED)
            .Select(x => new TaskProjection(
                x.Id,
                x.ContainerNo,
                x.GroupId,
                x.DependsOnJson,
                x.Type,
                x.Priority,
                x.Status,
                x.Sla,
                x.Source,
                x.Destination,
                x.EquipmentId,
                x.OperatorId,
                x.OperatorName,
                x.Due,
                x.CreatedAt,
                x.UpdatedAt,
                x.CompletedAt))
            .ToListAsync(ct);

        var (allCount, assignedCount, unassignedCount, completedCount, reviewCount) =
            TaskGroupClassifier.ComputeOperatorCounts(
                projections,
                unifiedAliases,
                unifiedAliases,
                view,
                scopeAllAndCompletedToMine: mineOnly == true);

        var alertsCount = 0;
        if (alertCountReader is not null)
        {
            alertsCount = await alertCountReader.GetOpenOperatorAlertCountAsync(clientId, siteId, unifiedAliases.ToArray(), ct);
        }

        var dto = new OperatorTaskCountsDto(allCount, assignedCount, unassignedCount, completedCount, reviewCount, alertsCount);
        YardOpsSiteReadCache.Set(clientId, siteId, "opTaskCounts", cacheKey, dto, TimeSpan.FromSeconds(5));
        return dto;
    }

    private async Task<(YardOperator? Operator, IReadOnlyList<string> IdAliases, IReadOnlyList<string> NameAliases)> ResolveOperatorIdentityAsync(
        Guid clientId,
        Guid siteId,
        Guid userId,
        string? userName,
        CancellationToken ct)
    {
        var (op, unifiedAliases) = await OperatorIdentityResolver.ResolveAliasesAsync(
            db,
            clientId,
            siteId,
            userId != Guid.Empty ? userId.ToString("D") : null,
            userName,
            extraAliases: null,
            ct,
            adminUserAliasReader);

        var list = unifiedAliases.ToList();
        return (op, list, list);
    }

    private async Task<YardEquipment?> FindAssignedEquipmentAsync(
        Guid clientId,
        Guid siteId,
        IReadOnlyList<string> idAliases,
        IReadOnlyList<string> nameAliases,
        CancellationToken ct)
    {
        if (idAliases.Count == 0 && nameAliases.Count == 0)
        {
            return null;
        }

        return await db.Equipment.AsNoTracking()
            .Where(e => (clientId == Guid.Empty || e.ClientId == clientId)
                     && (siteId == Guid.Empty || e.SiteId == siteId)
                     && e.AssignedOperator != null
                     && (idAliases.Contains(e.AssignedOperator.Trim().ToUpper()) ||
                         nameAliases.Contains(e.AssignedOperator.Trim().ToUpper())))
            .FirstOrDefaultAsync(ct);
    }

    private async Task<OperatorShift?> FindShiftAsync(
        Guid clientId,
        Guid siteId,
        string userKey,
        string? operatorId,
        string shiftDate,
        CancellationToken ct)
    {
        var userUpper = userKey.Trim().ToUpperInvariant();
        var opUpper = string.IsNullOrWhiteSpace(operatorId) ? null : operatorId.Trim().ToUpperInvariant();

        return await db.OperatorShifts
            .Include(x => x.Breaks)
            .AsNoTracking()
            .FirstOrDefaultAsync(x =>
                x.ClientId == clientId &&
                x.SiteId == siteId &&
                x.ShiftDate == shiftDate &&
                (x.UserId.ToUpper() == userUpper ||
                 (opUpper != null && x.OperatorId != null && x.OperatorId.ToUpper() == opUpper)), ct);
    }

    private async Task<OperatorShift?> FindShiftForUpdateAsync(
        Guid clientId,
        Guid siteId,
        string userKey,
        string? operatorId,
        string shiftDate,
        CancellationToken ct)
    {
        var userUpper = userKey.Trim().ToUpperInvariant();
        var opUpper = string.IsNullOrWhiteSpace(operatorId) ? null : operatorId.Trim().ToUpperInvariant();

        return await db.OperatorShifts
            .Include(x => x.Breaks)
            .FirstOrDefaultAsync(x =>
                x.ClientId == clientId &&
                x.SiteId == siteId &&
                x.ShiftDate == shiftDate &&
                (x.UserId.ToUpper() == userUpper ||
                 (opUpper != null && x.OperatorId != null && x.OperatorId.ToUpper() == opUpper)), ct);
    }

    private static OperatorShiftDto MapShiftDto(OperatorShift shift)
    {
        var now = DateTimeOffset.UtcNow;
        var breaks = shift.Breaks
            .OrderBy(b => b.StartAt)
            .Select(b => new OperatorShiftBreakDto(b.StartAt, b.EndAt))
            .ToList();

        var totalSeconds = shift.Breaks.Sum(b => Math.Max(0, ((b.EndAt ?? now) - b.StartAt).TotalSeconds));
        var totalBreakMinutes = (int)Math.Round(totalSeconds / 60.0, MidpointRounding.AwayFromZero);

        return new OperatorShiftDto(shift.StartedAt, shift.EndedAt, breaks, totalBreakMinutes);
    }

    private static string NormalizeUserKey(Guid userId, string? userName) =>
        userId != Guid.Empty
            ? userId.ToString("D").ToLowerInvariant()
            : (!string.IsNullOrWhiteSpace(userName) ? userName.Trim().ToLowerInvariant() : "anonymous");

    private static string ToIstDateString(DateTimeOffset timestamp) =>
        timestamp.ToOffset(IstOffset).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string ParseShiftDateOrToday(string? rawDate)
    {
        if (string.IsNullOrWhiteSpace(rawDate))
        {
            return ToIstDateString(DateTimeOffset.UtcNow);
        }

        if (!DateOnly.TryParseExact(rawDate.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
        {
            throw new BadRequestException($"Invalid date '{rawDate}'. Expected format: yyyy-MM-dd.");
        }

        return parsed.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    private static (DateTimeOffset StartUtc, DateTimeOffset EndUtc) GetIstDayRangeUtc(string yyyyMmDd)
    {
        var dateOnly = DateOnly.ParseExact(yyyyMmDd, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var startIst = new DateTimeOffset(dateOnly.Year, dateOnly.Month, dateOnly.Day, 0, 0, 0, IstOffset);
        var endIst = startIst.AddDays(1);
        return (startIst.ToUniversalTime(), endIst.ToUniversalTime());
    }
}
