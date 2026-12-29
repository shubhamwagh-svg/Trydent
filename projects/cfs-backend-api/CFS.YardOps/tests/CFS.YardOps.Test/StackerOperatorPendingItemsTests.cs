using System.Linq.Expressions;
using System.Security.Claims;
using CFS.YardOps.Api.Authorization;
using CFS.YardOps.Application.Abstractions;
using Microsoft.AspNetCore.Http;
using CFS.YardOps.Application.Tasks.DTOs;
using CFS.YardOps.Application.Tasks.Services;
using CFS.YardOps.Domain.Entities;
using CFS.YardOps.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Query;
using NetTopologySuite.Geometries;
using Xunit;

namespace CFS.YardOps.Test;

public sealed class StackerOperatorPendingItemsTests
{
    private static readonly Guid ClientId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid SiteId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly Guid UserId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");

    private static ParkingSpot CreateSpot(string bay, int stack, string row, double lat = 18.902, double lng = 73.046)
    {
        var ring = new LinearRing(
        [
            new Coordinate(lng, lat),
            new Coordinate(lng + 0.0001, lat),
            new Coordinate(lng + 0.0001, lat + 0.0001),
            new Coordinate(lng, lat + 0.0001),
            new Coordinate(lng, lat)
        ]);
        var poly = new Polygon(ring) { SRID = 4326 };
        return new ParkingSpot
        {
            Id = Guid.NewGuid(),
            ClientId = ClientId,
            SiteId = SiteId,
            Name = $"{bay}-{stack:D2}-{row}",
            Bay = bay,
            StackNumber = stack,
            RowCode = row,
            MaxTier = 4,
            IsActive = true,
            Boundary = poly,
            Center = poly.Centroid
        };
    }

    [Fact]
    public async Task Item1_CompletedRehandleTask_MovesPlacementAndRecordsManualEvent()
    {
        var db = new FakeYardOpsDbContext();
        var oldSpot = CreateSpot("B", 1, "A");
        var newSpot = CreateSpot("C", 3, "B");
        db.SpotsList.AddRange([oldSpot, newSpot]);

        var oldPlacement = new ContainerPlacement
        {
            ClientId = ClientId,
            SiteId = SiteId,
            ParkingSpotId = oldSpot.Id,
            ParkingSpotName = "B-01-A-G",
            ContainerNumber = "MSCU1234567",
            Size = ContainerSize.Ft20,
            Bay = "B",
            LogicalStackNumber = 1,
            RowCode = "A",
            Tier = 1,
            ParkingLocation = "B-01-A-G",
            PlacedAt = DateTimeOffset.UtcNow.AddHours(-2)
        };
        var cell = new PlacementCell
        {
            PlacementId = oldPlacement.Id,
            ParkingSpotId = oldSpot.Id,
            Tier = 1,
            OccupiedAt = oldPlacement.PlacedAt
        };
        oldPlacement.Cells.Add(cell);
        db.PlacementsList.Add(oldPlacement);
        db.CellsList.Add(cell);

        var service = new TaskService(db);
        var (task, _) = await service.CreateTaskAsync(
            ClientId,
            SiteId,
            UserId.ToString("D"),
            TaskType.REHANDLE,
            TaskPriority.HIGH,
            YardTaskStatus.COMPLETED,
            "MSCU1234567",
            "C-03-B-2",
            aiScore: null,
            overrideSlot: null,
            overrideReason: null,
            equipmentId: "RS-01",
            operatorId: null,
            due: null,
            notes: "Restacking block B",
            source: "B-01-A-G",
            CancellationToken.None,
            operatorNameOverride: "Prajwal",
            fallbackOperatorId: UserId.ToString("D"));

        Assert.Equal("COMPLETED", task.Status);
        Assert.NotNull(task.CompletedAt);

        var activePlacements = db.PlacementsList.Where(x => x.ContainerNumber == "MSCU1234567" && x.RemovedAt == null).ToList();
        Assert.Single(activePlacements);
        Assert.Equal("C-3-B-2", activePlacements[0].ParkingLocation);

        var manualEv = db.EventsList.FirstOrDefault(x => x.TaskId == task.Id);
        Assert.NotNull(manualEv);
        Assert.Equal("MANUAL_MOVE", manualEv!.EventType);
        Assert.Equal("C-3-B-2", manualEv.ParkingSpotName);
    }

    [Fact]
    public async Task Item1And8_ManualMoveService_MovesPlacementAndReturnsInYardOccupancy()
    {
        var db = new FakeYardOpsDbContext();
        db.SpotsList.AddRange([CreateSpot("A", 1, "A"), CreateSpot("B", 5, "A")]);

        var service = new TaskService(db);
        var res = await service.CreateManualMoveAsync(
            ClientId,
            SiteId,
            UserId.ToString("D"),
            "Prajwal",
            new CreateManualMoveRequest("TEMU7778881", "A-01-A-G", "B-05-A-G", "Shifting for inspection", null, "RS-02"),
            CancellationToken.None);

        Assert.StartsWith("TSK-", res.TaskId);
        Assert.Equal("B-05-A-G", res.To);
        Assert.NotNull(res.YardEventId);
        Assert.NotNull(res.PlacementId);

        var opService = new OperatorOperationsService(db);
        var occ = await opService.GetYardOccupancyAsync(ClientId, SiteId, "B", CancellationToken.None);
        Assert.Single(occ);
        Assert.Equal("TEMU7778881", occ[0].ContainerNo);
        Assert.Equal("B-5-A-G", occ[0].Slot);
        Assert.Equal(5, occ[0].Bay);
        Assert.Equal(1, occ[0].Tier);
    }

    [Fact]
    public async Task Item2_GetTasksMineTrue_MatchesExactOperatorWithoutSubstringFalsePositives()
    {
        var db = new FakeYardOpsDbContext();
        db.SpotsList.AddRange([CreateSpot("A", 1, "A"), CreateSpot("A", 3, "A")]);

        db.OperatorsList.AddRange(
        [
            new YardOperator { Id = UserId, ClientId = ClientId, SiteId = SiteId, OperatorId = "OP-ALI", Name = "Ali", Status = "Active", Role = "Operator" },
            new YardOperator { Id = Guid.NewGuid(), ClientId = ClientId, SiteId = SiteId, OperatorId = "OP-ALINA", Name = "Alina", Status = "Active", Role = "Operator" }
        ]);

        var service = new TaskService(db);
        await service.CreateTaskAsync(ClientId, SiteId, "planner", TaskType.DROP, TaskPriority.MEDIUM, YardTaskStatus.ASSIGNED,
            "CONT1111111", "A-01-A-G", null, null, null, null, "OP-ALI", null, null, "GATE", CancellationToken.None);
        await service.CreateTaskAsync(ClientId, SiteId, "planner", TaskType.DROP, TaskPriority.MEDIUM, YardTaskStatus.ASSIGNED,
            "CONT2222222", "A-03-A-G", null, null, null, null, "OP-ALINA", null, null, "GATE", CancellationToken.None);

        var result = await service.GetTasksAsync(
            ClientId, SiteId, 1, 25,
            type: null, priority: null, status: null, statuses: null,
            operatorId: null, unassigned: null, sourceBlock: null, locationBlock: null,
            equipmentId: null, containerNo: null, q: null,
            dueFrom: null, dueTo: null, createdFrom: null, createdTo: null,
            sla: null, sort: null, view: null,
            CancellationToken.None,
            mine: true, currentUserId: UserId.ToString("D"), currentUserName: "Ali");

        Assert.Single(result.Items);
        Assert.Equal("CONT1111111", result.Items[0].ContainerNo);
    }

    [Fact]
    public async Task Item3And9c_UpdateStatusWithoutOperatorId_UsesCurrentUserAndSupportsIdempotencyKey()
    {
        var db = new FakeYardOpsDbContext();
        db.SpotsList.Add(CreateSpot("A", 1, "A"));
        db.OperatorsList.Add(new YardOperator
        {
            Id = UserId,
            ClientId = ClientId,
            SiteId = SiteId,
            OperatorId = "OP-10",
            Name = "Prajwal Khwatkoff",
            Status = "Active",
            Role = "Operator"
        });

        var service = new TaskService(db);
        var (created, _) = await service.CreateTaskAsync(
            ClientId, SiteId, "planner", TaskType.DROP, TaskPriority.MEDIUM, YardTaskStatus.UNASSIGNED,
            "CONT3333333", "A-01-A-G", null, null, null, null, null, null, null, "GATE", CancellationToken.None);

        var started = await service.UpdateStatusAsync(
            ClientId, SiteId, created.Id, UserId.ToString("D"), YardTaskStatus.IN_PROGRESS, operatorId: null,
            CancellationToken.None, fallbackOperatorName: "Prajwal Khwatkoff", idempotencyKey: "req-1");

        Assert.Equal("IN_PROGRESS", started.Status);
        Assert.Equal("OP-10", started.OperatorId);
        Assert.Equal("Prajwal Khwatkoff", started.OperatorName);

        var completed = await service.CompleteTaskAsync(
            ClientId, SiteId, created.Id, UserId.ToString("D"), stepNo: null, CancellationToken.None, idempotencyKey: "complete-1");
        Assert.Equal("COMPLETED", completed.Status);

        // Replays must return stored responses cleanly even after state progressed
        var replayStarted = await service.UpdateStatusAsync(
            ClientId, SiteId, created.Id, UserId.ToString("D"), YardTaskStatus.IN_PROGRESS, operatorId: null,
            CancellationToken.None, fallbackOperatorName: "Prajwal Khwatkoff", idempotencyKey: "req-1");
        Assert.Equal("IN_PROGRESS", replayStarted.Status);

        var replayCompleted = await service.CompleteTaskAsync(
            ClientId, SiteId, created.Id, UserId.ToString("D"), stepNo: null, CancellationToken.None, idempotencyKey: "complete-1");
        Assert.Equal("COMPLETED", replayCompleted.Status);
    }

    [Fact]
    public async Task Item7_SyncOnPickEventAsync_TransitionsAssignedTaskToInProgressAndEmitsNotification()
    {
        var db = new FakeYardOpsDbContext();
        db.SpotsList.Add(CreateSpot("B", 1, "A"));
        var task = new YardTask
        {
            Id = "TSK-000777",
            ClientId = ClientId,
            SiteId = SiteId,
            Type = TaskType.REHANDLE,
            Priority = TaskPriority.HIGH,
            Status = YardTaskStatus.ASSIGNED,
            ContainerNo = "CONT7770001",
            Source = "B-01-A-G",
            Destination = "C-01-A-G",
            OperatorId = "OP-10",
            OperatorName = "Prajwal",
            Steps =
            [
                new YardTaskStep { TaskId = "TSK-000777", No = 1, Label = "Pick", State = StepState.PENDING },
                new YardTaskStep { TaskId = "TSK-000777", No = 2, Label = "Drop", State = StepState.PENDING },
                new YardTaskStep { TaskId = "TSK-000777", No = 3, Label = "Confirm", State = StepState.PENDING }
            ]
        };
        db.TasksList.Add(task);

        var ev = new YardEvent
        {
            ClientId = ClientId,
            SiteId = SiteId,
            SourceEventId = "EVT-PICK-1",
            VisitId = "VIS-1",
            EventType = "STACKER_PICK",
            EventStatus = YardEventStatus.Pick,
            DeviceId = "EDGE-STACKER-01",
            MachineId = "RS-01",
            ContainerNumber = "CONT7770001",
            GpsPoint = new Point(73.046, 18.902) { SRID = 4326 },
            EventTimestamp = DateTimeOffset.UtcNow,
            CapturedAt = DateTimeOffset.UtcNow
        };

        var syncService = new TaskYardEventSyncService(db);
        var notifications = await syncService.SyncOnPickEventAsync(ev, CancellationToken.None);

        Assert.Single(notifications);
        Assert.Equal("IN_PROGRESS", notifications[0].Status);
        Assert.Equal("ASSIGNED", notifications[0].PreviousStatus);
        Assert.Equal("HARDWARE_PICK_STARTED", notifications[0].Trigger);
        Assert.Equal(YardTaskStatus.IN_PROGRESS, task.Status);
        Assert.Equal("RS-01", task.EquipmentId);
        Assert.Equal(StepState.IN_PROGRESS, task.Steps.First(s => s.No == 1).State);
    }

    [Fact]
    public async Task Items4_5_9_OperatorProfileShiftBreaksMovesAndSessionsWorkEndToEnd()
    {
        var db = new FakeYardOpsDbContext();
        db.OperatorsList.Add(new YardOperator
        {
            Id = UserId,
            ClientId = ClientId,
            SiteId = SiteId,
            OperatorId = "OP-20",
            Name = "Neha Patil",
            Status = "Active",
            Role = "Operator"
        });
        db.EquipmentList.Add(new YardEquipment
        {
            ClientId = ClientId,
            SiteId = SiteId,
            EquipmentId = "RS-09",
            Type = "Reach Stacker",
            MakeModel = "Kalmar DRG450",
            Status = "Active",
            AssignedOperator = "OP-20",
            CurrentLocation = "Block B"
        });
        db.EventsList.Add(new YardEvent
        {
            ClientId = ClientId,
            SiteId = SiteId,
            SourceEventId = "EVT-1",
            VisitId = "V-1",
            EventType = "STACKER_PICK",
            EventStatus = YardEventStatus.Pick,
            DeviceId = "EDGE-1",
            ContainerNumber = "NEHU1234567",
            GpsPoint = new Point(0, 0) { SRID = 4326 },
            ParkingSpotName = "B-03-A-G",
            CreatedByUserId = UserId,
            EventTimestamp = DateTimeOffset.UtcNow,
            CapturedAt = DateTimeOffset.UtcNow
        });

        var opService = new OperatorOperationsService(db);

        var profile = await opService.GetMyProfileAsync(ClientId, SiteId, UserId, "Neha Patil", CancellationToken.None);
        Assert.Equal("OP-20", profile.Badge);
        Assert.Equal("RS-09", profile.EquipmentId);
        Assert.Equal("Block B", profile.Zone);

        var started = await opService.StartShiftAsync(ClientId, SiteId, UserId, "Neha Patil", CancellationToken.None);
        Assert.NotNull(started.StartedAt);
        Assert.Null(started.EndedAt);

        var onBreak = await opService.StartBreakAsync(ClientId, SiteId, UserId, "Neha Patil", CancellationToken.None);
        Assert.Single(onBreak.Breaks);
        Assert.Null(onBreak.Breaks[0].EndAt);

        var sessions = await opService.GetSessionsAsync(ClientId, SiteId, CancellationToken.None);
        Assert.Single(sessions);
        Assert.True(sessions[0].Online);
        Assert.Equal("RS-09", sessions[0].Equipment);

        var afterBreak = await opService.EndBreakAsync(ClientId, SiteId, UserId, "Neha Patil", CancellationToken.None);
        Assert.NotNull(afterBreak.Breaks[0].EndAt);

        var ended = await opService.EndShiftAsync(ClientId, SiteId, UserId, "Neha Patil", CancellationToken.None);
        Assert.NotNull(ended.EndedAt);

        var moves = await opService.GetMyMovesAsync(ClientId, SiteId, UserId, "Neha Patil", date: null, CancellationToken.None);
        Assert.Single(moves);
        Assert.Equal("PICK", moves[0].Action);
        Assert.Equal("NEHU1234567", moves[0].ContainerNo);
    }

    private sealed class FakeAlertCountReader(int openCount) : IOperatorAlertCountReader
    {
        public Task<int> GetOpenOperatorAlertCountAsync(
            Guid clientId,
            Guid siteId,
            IReadOnlyCollection<string> operatorAliases,
            CancellationToken ct = default) => Task.FromResult(openCount);
    }

    [Fact]
    public async Task TaskCounts_And_TabFiltering_EnforceCascadingGroupingOwnershipAndReviewRules()
    {
        var db = new FakeYardOpsDbContext();
        db.OperatorsList.Add(new YardOperator
        {
            Id = UserId,
            ClientId = ClientId,
            SiteId = SiteId,
            OperatorId = "OP-ME",
            Name = "Me Operator",
            Status = "Active",
            Role = "Operator"
        });

        var now = DateTimeOffset.UtcNow;

        // 1. Cascading chain A (owned by OP-ME via sub-task): sub=IN_PROGRESS, main=WAITING -> 1 assigned, 1 all
        db.TasksList.AddRange(
        [
            new YardTask
            {
                Id = "TSK-A-SUB", ClientId = ClientId, SiteId = SiteId, Type = TaskType.REHANDLE, Priority = TaskPriority.HIGH,
                Status = YardTaskStatus.IN_PROGRESS, ContainerNo = "SUBA0000001", Source = "B-1-A-2", Destination = "TMP-01",
                GroupId = "GRP-A", DependsOnJson = "[]", OperatorId = "OP-ME", OperatorName = "Me Operator", CreatedAt = now.AddMinutes(-30), UpdatedAt = now
            },
            new YardTask
            {
                Id = "TSK-A-MAIN", ClientId = ClientId, SiteId = SiteId, Type = TaskType.PICKUP, Priority = TaskPriority.HIGH,
                Status = YardTaskStatus.WAITING, ContainerNo = "MAINA000001", Source = "B-1-A-1", Destination = "GATE",
                GroupId = "GRP-A", DependsOnJson = "[\"TSK-A-SUB\"]", CreatedAt = now.AddMinutes(-29), UpdatedAt = now
            }
        ]);

        // 2. Cascading chain B (unassigned): no operator on any step -> 1 unassigned, 1 all
        db.TasksList.AddRange(
        [
            new YardTask
            {
                Id = "TSK-B-SUB", ClientId = ClientId, SiteId = SiteId, Type = TaskType.REHANDLE, Priority = TaskPriority.MEDIUM,
                Status = YardTaskStatus.UNASSIGNED, ContainerNo = "SUBB0000002", Source = "C-1-A-2", Destination = "TMP-01",
                GroupId = "GRP-B", DependsOnJson = "[]", CreatedAt = now.AddMinutes(-20), UpdatedAt = now
            },
            new YardTask
            {
                Id = "TSK-B-MAIN", ClientId = ClientId, SiteId = SiteId, Type = TaskType.DROP, Priority = TaskPriority.MEDIUM,
                Status = YardTaskStatus.WAITING, ContainerNo = "MAINB000002", Source = "C-1-A-1", Destination = "D-1-A-1",
                GroupId = "GRP-B", DependsOnJson = "[\"TSK-B-SUB\"]", CreatedAt = now.AddMinutes(-19), UpdatedAt = now
            }
        ]);

        // 3. Cascading chain C (completed): BOTH sub & main COMPLETED by OP-ME -> 1 completed
        db.TasksList.AddRange(
        [
            new YardTask
            {
                Id = "TSK-C-SUB", ClientId = ClientId, SiteId = SiteId, Type = TaskType.REHANDLE, Priority = TaskPriority.LOW,
                Status = YardTaskStatus.COMPLETED, ContainerNo = "SUBC0000003", Source = "A-1-A-2", Destination = "TMP-01",
                GroupId = "GRP-C", DependsOnJson = "[]", OperatorId = "OP-ME", CreatedAt = now.AddMinutes(-15), UpdatedAt = now, CompletedAt = now
            },
            new YardTask
            {
                Id = "TSK-C-MAIN", ClientId = ClientId, SiteId = SiteId, Type = TaskType.DROP, Priority = TaskPriority.LOW,
                Status = YardTaskStatus.COMPLETED, ContainerNo = "MAINC000003", Source = "A-1-A-1", Destination = "D-2-A-1",
                GroupId = "GRP-C", DependsOnJson = "[\"TSK-C-SUB\"]", CreatedAt = now.AddMinutes(-14), UpdatedAt = now, CompletedAt = now
            }
        ]);

        // 4. Cascading chain D (IN_REVIEW-only remaining): sub=COMPLETED (assigned OP-ME), main=IN_REVIEW (unassigned directly on main, inherited from chain!)
        // Must be EXCLUDED from 'all' and 'assigned', and main must appear in 'review' tab!
        db.TasksList.AddRange(
        [
            new YardTask
            {
                Id = "TSK-D-SUB", ClientId = ClientId, SiteId = SiteId, Type = TaskType.REHANDLE, Priority = TaskPriority.HIGH,
                Status = YardTaskStatus.COMPLETED, ContainerNo = "SUBD0000004", Source = "B-3-A-2", Destination = "TMP-01",
                GroupId = "GRP-D", DependsOnJson = "[]", OperatorId = "OP-ME", CreatedAt = now.AddMinutes(-10), UpdatedAt = now, CompletedAt = now
            },
            new YardTask
            {
                Id = "TSK-D-MAIN", ClientId = ClientId, SiteId = SiteId, Type = TaskType.DROP, Priority = TaskPriority.HIGH,
                Status = YardTaskStatus.IN_REVIEW, ContainerNo = "MAIND000004", Source = "B-3-A-1", Destination = "D-3-A-1",
                GroupId = "GRP-D", DependsOnJson = "[\"TSK-D-SUB\"]", CreatedAt = now.AddMinutes(-9), UpdatedAt = now
            }
        ]);

        // 5. Cascading chain E (IN_REVIEW step 1 + open WAITING step 2, owned by OP-ME) -> STILL in 'all' & 'assigned', AND step 1 in 'review'!
        db.TasksList.AddRange(
        [
            new YardTask
            {
                Id = "TSK-E-SUB", ClientId = ClientId, SiteId = SiteId, Type = TaskType.REHANDLE, Priority = TaskPriority.HIGH,
                Status = YardTaskStatus.IN_REVIEW, ContainerNo = "SUBE0000005", Source = "C-3-A-2", Destination = "TMP-01",
                GroupId = "GRP-E", DependsOnJson = "[]", OperatorId = "OP-ME", CreatedAt = now.AddMinutes(-5), UpdatedAt = now
            },
            new YardTask
            {
                Id = "TSK-E-MAIN", ClientId = ClientId, SiteId = SiteId, Type = TaskType.DROP, Priority = TaskPriority.HIGH,
                Status = YardTaskStatus.WAITING, ContainerNo = "MAINE000005", Source = "C-3-A-1", Destination = "D-4-A-1",
                GroupId = "GRP-E", DependsOnJson = "[\"TSK-E-SUB\"]", CreatedAt = now.AddMinutes(-4), UpdatedAt = now
            }
        ]);

        var taskService = new TaskService(db);
        var opService = new OperatorOperationsService(db, new FakeAlertCountReader(4));

        // 1. Verify Operator Home counts (cascading = 1)
        var counts = await opService.GetMyTaskCountsAsync(ClientId, SiteId, UserId, "Me Operator", view: "latest", mineOnly: null, CancellationToken.None);
        Assert.Equal(3, counts.All);        // GRP-A + GRP-B + GRP-E (excludes GRP-C completed & GRP-D review-only)
        Assert.Equal(2, counts.Assigned);   // GRP-A + GRP-E
        Assert.Equal(1, counts.Unassigned); // GRP-B
        Assert.Equal(1, counts.Completed);  // GRP-C
        Assert.Equal(2, counts.Review);     // TSK-D-MAIN + TSK-E-SUB
        Assert.Equal(4, counts.Alerts);

        // 2. Verify tab=assigned&mine=true
        var assignedPage = await taskService.GetTasksAsync(
            ClientId, SiteId, 1, 10, null, null, null, null, null, null, null, null, null, null, null,
            null, null, null, null, null, null, "latest", CancellationToken.None,
            mine: true, currentUserId: UserId.ToString("D"), currentUserName: "Me Operator", tab: "assigned");
        Assert.Equal(2, assignedPage.TotalCount);
        Assert.All(assignedPage.Items, item => Assert.NotNull(item.SubTasks));

        // 3. Verify tab=unassigned
        var unassignedPage = await taskService.GetTasksAsync(
            ClientId, SiteId, 1, 10, null, null, null, null, null, null, null, null, null, null, null,
            null, null, null, null, null, null, "latest", CancellationToken.None,
            tab: "unassigned");
        Assert.Equal(1, unassignedPage.TotalCount);
        Assert.Equal("TSK-B-MAIN", unassignedPage.Items[0].Id);
        Assert.Single(unassignedPage.Items[0].SubTasks!);

        // 4. Verify tab=completed (strictly scoped to logged-in user)
        var completedPage = await taskService.GetTasksAsync(
            ClientId, SiteId, 1, 10, null, null, null, null, null, null, null, null, null, null, null,
            null, null, null, null, null, null, "latest", CancellationToken.None,
            currentUserId: UserId.ToString("D"), currentUserName: "Me Operator", tab: "completed");
        Assert.Equal(1, completedPage.TotalCount);
        Assert.Equal("TSK-C-MAIN", completedPage.Items[0].Id);

        // 5. Verify tab=review&mine=true returns flat IN_REVIEW steps without SubTasks
        var reviewPage = await taskService.GetTasksAsync(
            ClientId, SiteId, 1, 10, null, null, null, null, null, null, null, null, null, null, null,
            null, null, null, null, null, null, "latest", CancellationToken.None,
            mine: true, currentUserId: UserId.ToString("D"), currentUserName: "Me Operator", tab: "review");
        Assert.Equal(2, reviewPage.TotalCount);
        Assert.All(reviewPage.Items, item => Assert.Null(item.SubTasks));

        // 6. Verify searching for sub-task container still returns Main + SubTasks
        var searchSub = await taskService.GetTasksAsync(
            ClientId, SiteId, 1, 10, null, null, null, null, null, null, null, null, null, null, "SUBA0000001",
            null, null, null, null, null, null, "latest", CancellationToken.None,
            tab: "all");
        var searchItem = Assert.Single(searchSub.Items);
        Assert.Equal("TSK-A-MAIN", searchItem.Id);
        Assert.NotNull(searchItem.SubTasks);

        // 7. Verify opening single sub-task detail still includes sibling subTasks
        var subDetail = await taskService.GetTaskDetailAsync(ClientId, SiteId, "TSK-A-SUB", CancellationToken.None);
        Assert.NotNull(subDetail.SubTasks);
        Assert.Contains(subDetail.SubTasks!, s => s.Id == "TSK-A-MAIN");

        // 8. Verify extended GetSummaryAsync(mine: true, view: "latest")
        var summary = await taskService.GetSummaryAsync(
            ClientId, SiteId, null, null, null, null, null, null, null, null, null, null, null,
            null, null, null, null, null, null, "latest", CancellationToken.None,
            mine: true, currentUserId: UserId.ToString("D"), currentUserName: "Me Operator");
        Assert.Equal(4, summary.Total); // GRP-A + GRP-C + GRP-D + GRP-E (all groups owned by OP-ME)
    }

    [Fact]
    public async Task TabAssigned_MineTrue_MatchesAllJwtAndOperatorIdentifiersAndAllOpenStatuses_MatchingCounts()
    {
        var db = new FakeYardOpsDbContext();
        // Deliberately use a different Id on YardOperator than JWT sub (UserId) to simulate Auth User vs YardOps Operator table divergence,
        // and link them via JWT first_name + last_name == "Prajwal Khwatkoff" while unique_name/email is "prajwal@prosperinfotech.com".
        db.OperatorsList.Add(new YardOperator
        {
            Id = Guid.NewGuid(),
            ClientId = ClientId,
            SiteId = SiteId,
            OperatorId = "OP-10",
            Name = "Prajwal Khwatkoff",
            Status = "Active",
            Role = "Operator"
        });
        db.OperatorsList.Add(new YardOperator
        {
            Id = Guid.NewGuid(),
            ClientId = ClientId,
            SiteId = SiteId,
            OperatorId = "OP-OTHER",
            Name = "Other Operator",
            Status = "Active",
            Role = "Operator"
        });

        var claims = new[]
        {
            new Claim("sub", UserId.ToString("D")),
            new Claim("unique_name", "prajwal@prosperinfotech.com"),
            new Claim("email", "prajwal@prosperinfotech.com"),
            new Claim("first_name", "Prajwal"),
            new Claim("last_name", "Khwatkoff"),
            new Claim("client_id", ClientId.ToString("D")),
            new Claim("site_id", SiteId.ToString("D"))
        };
        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(claims, "Bearer"))
        };
        var reqCtx = new HttpRequestContextAccessor(new HttpContextAccessor { HttpContext = httpContext }).GetRequiredContext();

        Assert.Equal("prajwal@prosperinfotech.com", reqCtx.UserName);
        Assert.NotNull(reqCtx.UserAliases);
        Assert.Contains("Prajwal Khwatkoff", reqCtx.UserAliases!, StringComparer.OrdinalIgnoreCase);

        var now = DateTimeOffset.UtcNow;
        db.TasksList.AddRange(
        [
            // Owned via YardOperator OperatorId ("OP-10") resolved through JWT full name -> ASSIGNED
            new YardTask { Id = "TSK-M1", ClientId = ClientId, SiteId = SiteId, Status = YardTaskStatus.ASSIGNED, ContainerNo = "MINE0000001", Source = "GATE", Destination = "A-1-A-1", OperatorId = "OP-10", OperatorName = "Prajwal Khwatkoff", CreatedAt = now.AddMinutes(-10), UpdatedAt = now.AddMinutes(-1) },
            // Owned via JWT sub GUID ("D" format) -> IN_PROGRESS
            new YardTask { Id = "TSK-M2", ClientId = ClientId, SiteId = SiteId, Status = YardTaskStatus.IN_PROGRESS, ContainerNo = "MINE0000002", Source = "GATE", Destination = "A-1-A-2", OperatorId = UserId.ToString("D"), CreatedAt = now.AddMinutes(-9), UpdatedAt = now.AddMinutes(-2) },
            // Owned via JWT sub GUID ("N" format without dashes) -> ARRIVED_AT_PICKUP
            new YardTask { Id = "TSK-M3", ClientId = ClientId, SiteId = SiteId, Status = YardTaskStatus.ARRIVED_AT_PICKUP, ContainerNo = "MINE0000003", Source = "A-2-A-1", Destination = "B-1-A-1", OperatorId = UserId.ToString("N"), CreatedAt = now.AddMinutes(-8), UpdatedAt = now.AddMinutes(-3) },
            // Owned via email stored in OperatorId -> PICKUP_DONE
            new YardTask { Id = "TSK-M4", ClientId = ClientId, SiteId = SiteId, Status = YardTaskStatus.PICKUP_DONE, ContainerNo = "MINE0000004", Source = "A-3-A-1", Destination = "B-2-A-1", OperatorId = "prajwal@prosperinfotech.com", CreatedAt = now.AddMinutes(-7), UpdatedAt = now.AddMinutes(-4) },
            // Owned via full name in OperatorName only -> WAITING
            new YardTask { Id = "TSK-M5", ClientId = ClientId, SiteId = SiteId, Status = YardTaskStatus.WAITING, ContainerNo = "MINE0000005", Source = "A-4-A-1", Destination = "B-3-A-1", OperatorName = "Prajwal Khwatkoff", CreatedAt = now.AddMinutes(-6), UpdatedAt = now.AddMinutes(-5) },
            // Owned via OperatorId -> ON_HOLD
            new YardTask { Id = "TSK-M6", ClientId = ClientId, SiteId = SiteId, Status = YardTaskStatus.ON_HOLD, ContainerNo = "MINE0000006", Source = "A-5-A-1", Destination = "B-4-A-1", OperatorId = "OP-10", CreatedAt = now.AddMinutes(-5), UpdatedAt = now.AddMinutes(-6) },
            // Owned via OperatorId -> FAILED
            new YardTask { Id = "TSK-M7", ClientId = ClientId, SiteId = SiteId, Status = YardTaskStatus.FAILED, ContainerNo = "MINE0000007", Source = "A-6-A-1", Destination = "B-5-A-1", OperatorId = "OP-10", CreatedAt = now.AddMinutes(-4), UpdatedAt = now.AddMinutes(-7) },
            // Cascading chain owned via sub-task only (sub = IN_PROGRESS, main = WAITING with null operator) -> counts as 1
            new YardTask { Id = "TSK-M8-SUB", ClientId = ClientId, SiteId = SiteId, Status = YardTaskStatus.IN_PROGRESS, ContainerNo = "MINE000008S", Source = "B-6-A-2", Destination = "TMP-01", GroupId = "GRP-M8", DependsOnJson = "[]", OperatorId = "OP-10", CreatedAt = now.AddMinutes(-3), UpdatedAt = now.AddMinutes(-8) },
            new YardTask { Id = "TSK-M8-MAIN", ClientId = ClientId, SiteId = SiteId, Status = YardTaskStatus.WAITING, ContainerNo = "MINE000008M", Source = "B-6-A-1", Destination = "GATE", GroupId = "GRP-M8", DependsOnJson = "[\"TSK-M8-SUB\"]", CreatedAt = now.AddMinutes(-2), UpdatedAt = now.AddMinutes(-8) },
            // Excluded: other operator's assigned, completed, and review tasks; unassigned task
            new YardTask { Id = "TSK-O1", ClientId = ClientId, SiteId = SiteId, Status = YardTaskStatus.ASSIGNED, ContainerNo = "OTHR0000001", Source = "GATE", Destination = "C-1-A-1", OperatorId = "OP-OTHER", OperatorName = "Other Operator", CreatedAt = now, UpdatedAt = now },
            new YardTask { Id = "TSK-O2", ClientId = ClientId, SiteId = SiteId, Status = YardTaskStatus.COMPLETED, ContainerNo = "OTHR0000002", Source = "GATE", Destination = "C-1-A-2", OperatorId = "OP-OTHER", OperatorName = "Other Operator", CreatedAt = now, UpdatedAt = now, CompletedAt = now },
            new YardTask { Id = "TSK-O3", ClientId = ClientId, SiteId = SiteId, Status = YardTaskStatus.IN_REVIEW, ContainerNo = "OTHR0000003", Source = "GATE", Destination = "C-1-A-3", OperatorId = "OP-OTHER", OperatorName = "Other Operator", CreatedAt = now, UpdatedAt = now },
            new YardTask { Id = "TSK-C1", ClientId = ClientId, SiteId = SiteId, Status = YardTaskStatus.COMPLETED, ContainerNo = "DONE0000001", Source = "GATE", Destination = "C-2-A-1", OperatorId = "OP-10", CreatedAt = now, UpdatedAt = now, CompletedAt = now },
            // Completed cascading chain (both sub + main COMPLETED) -> counts as 1 completed
            new YardTask { Id = "TSK-C2-SUB", ClientId = ClientId, SiteId = SiteId, Status = YardTaskStatus.COMPLETED, ContainerNo = "DONE000002S", Source = "C-2-A-2", Destination = "TMP-01", GroupId = "GRP-C2", DependsOnJson = "[]", OperatorName = "Prajwal Khwatkoff", CreatedAt = now.AddMinutes(-2), UpdatedAt = now, CompletedAt = now },
            new YardTask { Id = "TSK-C2-MAIN", ClientId = ClientId, SiteId = SiteId, Status = YardTaskStatus.COMPLETED, ContainerNo = "DONE000002M", Source = "C-2-A-1", Destination = "C-2-A-3", GroupId = "GRP-C2", DependsOnJson = "[\"TSK-C2-SUB\"]", CreatedAt = now.AddMinutes(-1), UpdatedAt = now, CompletedAt = now },
            new YardTask { Id = "TSK-R1", ClientId = ClientId, SiteId = SiteId, Status = YardTaskStatus.IN_REVIEW, ContainerNo = "REVW0000001", Source = "GATE", Destination = "C-3-A-1", OperatorId = "OP-10", CreatedAt = now, UpdatedAt = now },
            new YardTask { Id = "TSK-U1", ClientId = ClientId, SiteId = SiteId, Status = YardTaskStatus.UNASSIGNED, ContainerNo = "UNAS0000001", Source = "GATE", Destination = "C-4-A-1", CreatedAt = now, UpdatedAt = now }
        ]);

        var taskService = new TaskService(db);
        var opService = new OperatorOperationsService(db);

        var assignedWithMine = await taskService.GetTasksAsync(
            ClientId, SiteId, 1, 10,
            null, null, null, null, null, null, null, null, null, null, null,
            null, null, null, null, null, "-updatedAt", null, CancellationToken.None,
            mine: true, currentUserId: reqCtx.UserId.ToString("D"), currentUserName: reqCtx.UserName, tab: "assigned", userAliases: reqCtx.UserAliases);

        var assignedWithoutMineFlag = await taskService.GetTasksAsync(
            ClientId, SiteId, 1, 10,
            null, null, null, null, null, null, null, null, null, null, null,
            null, null, null, null, null, "-updatedAt", null, CancellationToken.None,
            mine: null, currentUserId: reqCtx.UserId.ToString("D"), currentUserName: reqCtx.UserName, tab: "assigned", userAliases: reqCtx.UserAliases);

        var completedWithMine = await taskService.GetTasksAsync(
            ClientId, SiteId, 1, 10,
            null, null, null, null, null, null, null, null, null, null, null,
            null, null, null, null, null, "-updatedAt", null, CancellationToken.None,
            mine: true, currentUserId: reqCtx.UserId.ToString("D"), currentUserName: reqCtx.UserName, tab: "completed", userAliases: reqCtx.UserAliases);

        var completedWithoutMineFlag = await taskService.GetTasksAsync(
            ClientId, SiteId, 1, 10,
            null, null, null, null, null, null, null, null, null, null, null,
            null, null, null, null, null, "-updatedAt", null, CancellationToken.None,
            mine: null, currentUserId: reqCtx.UserId.ToString("D"), currentUserName: reqCtx.UserName, tab: "completed", userAliases: reqCtx.UserAliases);

        var reviewWithMine = await taskService.GetTasksAsync(
            ClientId, SiteId, 1, 10,
            null, null, null, null, null, null, null, null, null, null, null,
            null, null, null, null, null, "-updatedAt", null, CancellationToken.None,
            mine: true, currentUserId: reqCtx.UserId.ToString("D"), currentUserName: reqCtx.UserName, tab: "review", userAliases: reqCtx.UserAliases);

        var reviewWithoutMineFlag = await taskService.GetTasksAsync(
            ClientId, SiteId, 1, 10,
            null, null, null, null, null, null, null, null, null, null, null,
            null, null, null, null, null, "-updatedAt", null, CancellationToken.None,
            mine: null, currentUserId: reqCtx.UserId.ToString("D"), currentUserName: reqCtx.UserName, tab: "review", userAliases: reqCtx.UserAliases);

        var counts = await opService.GetMyTaskCountsAsync(
            ClientId, SiteId, reqCtx.UserId, reqCtx.UserName, view: null, mineOnly: null, CancellationToken.None, userAliases: reqCtx.UserAliases);

        Assert.Equal(8, assignedWithMine.TotalCount);
        Assert.Equal(8, assignedWithoutMineFlag.TotalCount);
        Assert.Equal(8, counts.Assigned);
        Assert.DoesNotContain(assignedWithMine.Items, x => x.Id is "TSK-O1" or "TSK-O2" or "TSK-O3" or "TSK-C1" or "TSK-C2-MAIN" or "TSK-R1" or "TSK-U1");
        Assert.Contains(assignedWithMine.Items, x => x.Id == "TSK-M8-MAIN" && x.SubTasks is { Count: 1 });

        Assert.Equal(2, completedWithMine.TotalCount);
        Assert.Equal(2, completedWithoutMineFlag.TotalCount);
        Assert.Equal(2, counts.Completed);
        Assert.DoesNotContain(completedWithMine.Items, x => x.Id == "TSK-O2");
        Assert.Contains(completedWithMine.Items, x => x.Id == "TSK-C2-MAIN" && x.SubTasks is { Count: 1 });

        Assert.Equal(1, reviewWithMine.TotalCount);
        Assert.Equal(1, reviewWithoutMineFlag.TotalCount);
        Assert.Equal(1, counts.Review);
        Assert.Equal("TSK-R1", reviewWithMine.Items[0].Id);
        Assert.DoesNotContain(reviewWithMine.Items, x => x.Id == "TSK-O3");
    }

    private sealed class FakeYardOpsDbContext : IYardOpsDbContext
    {
        public List<ParkingSpot> SpotsList { get; } = [];
        public List<ContainerPlacement> PlacementsList { get; } = [];
        public List<PlacementCell> CellsList { get; } = [];
        public List<YardTask> TasksList { get; } = [];
        public List<YardTaskStep> TaskStepsList { get; } = [];
        public List<YardTaskValidation> TaskValidationsList { get; } = [];
        public List<YardEquipment> EquipmentList { get; } = [];
        public List<YardOperator> OperatorsList { get; } = [];
        public List<RehandleSettings> SettingsList { get; } = [];
        public List<TaskAuditLog> AuditLogsList { get; } = [];
        public List<YardTaskBulkUpload> BulkUploadsList { get; } = [];
        public List<ContainerHoldRecord> HoldsList { get; } = [];
        public List<YardEvent> EventsList { get; } = [];
        public List<OperatorShift> ShiftsList { get; } = [];
        public List<OperatorShiftBreak> BreaksList { get; } = [];
        public List<TaskIdempotencyRecord> IdempotencyList { get; } = [];

        public FakeYardOpsDbContext()
        {
            ParkingSpots = new TestAsyncDbSet<ParkingSpot>(SpotsList);
            ContainerPlacements = new TestAsyncDbSet<ContainerPlacement>(PlacementsList);
            PlacementCells = new TestAsyncDbSet<PlacementCell>(CellsList);
            YardEvents = new TestAsyncDbSet<YardEvent>(EventsList);
            YardEventImages = new TestAsyncDbSet<YardEventImage>([]);
            OutboxMessages = new TestAsyncDbSet<OutboxMessage>([]);
            Tasks = new TestAsyncDbSet<YardTask>(TasksList);
            TaskSteps = new TestAsyncDbSet<YardTaskStep>(TaskStepsList);
            TaskValidations = new TestAsyncDbSet<YardTaskValidation>(TaskValidationsList);
            Equipment = new TestAsyncDbSet<YardEquipment>(EquipmentList);
            EquipmentDevices = new TestAsyncDbSet<YardEquipmentDevice>([]);
            EquipmentSensors = new TestAsyncDbSet<YardEquipmentSensor>([]);
            EquipmentSensorEvents = new TestAsyncDbSet<YardEquipmentSensorEvent>([]);
            Operators = new TestAsyncDbSet<YardOperator>(OperatorsList);
            Approvals = new TestAsyncDbSet<TaskApproval>([]);
            RehandleSettings = new TestAsyncDbSet<RehandleSettings>(SettingsList);
            AuditLogs = new TestAsyncDbSet<TaskAuditLog>(AuditLogsList);
            TaskBulkUploads = new TestAsyncDbSet<YardTaskBulkUpload>(BulkUploadsList);
            ContainerHolds = new TestAsyncDbSet<ContainerHoldRecord>(HoldsList);
            TaskRules = new TestAsyncDbSet<TaskRule>([]);
            UserDisplaySettings = new TestAsyncDbSet<UserTaskDisplaySettings>([]);
            DisplaySettings = new TestAsyncDbSet<UserDisplaySettings>([]);
            Geofences = new TestAsyncDbSet<Geofence>([]);
            ZoneCategories = new TestAsyncDbSet<ZoneCategory>([]);
            Zones = new TestAsyncDbSet<Zone>([]);
            OperatorShifts = new TestAsyncDbSet<OperatorShift>(ShiftsList);
            OperatorShiftBreaks = new TestAsyncDbSet<OperatorShiftBreak>(BreaksList);
            TaskIdempotencyRecords = new TestAsyncDbSet<TaskIdempotencyRecord>(IdempotencyList);
        }

        public DbSet<ParkingSpot> ParkingSpots { get; }
        public DbSet<ContainerPlacement> ContainerPlacements { get; }
        public DbSet<PlacementCell> PlacementCells { get; }
        public DbSet<YardEvent> YardEvents { get; }
        public DbSet<YardEventImage> YardEventImages { get; }
        public DbSet<OutboxMessage> OutboxMessages { get; }
        public DbSet<YardTask> Tasks { get; }
        public DbSet<YardTaskStep> TaskSteps { get; }
        public DbSet<YardTaskValidation> TaskValidations { get; }
        public DbSet<YardEquipment> Equipment { get; }
        public DbSet<YardEquipmentDevice> EquipmentDevices { get; }
        public DbSet<YardEquipmentSensor> EquipmentSensors { get; }
        public DbSet<YardEquipmentSensorEvent> EquipmentSensorEvents { get; }
        public DbSet<YardOperator> Operators { get; }
        public DbSet<TaskApproval> Approvals { get; }
        public DbSet<RehandleSettings> RehandleSettings { get; }
        public DbSet<TaskAuditLog> AuditLogs { get; }
        public DbSet<YardTaskBulkUpload> TaskBulkUploads { get; }
        public DbSet<ContainerHoldRecord> ContainerHolds { get; }
        public DbSet<TaskRule> TaskRules { get; }
        public DbSet<UserTaskDisplaySettings> UserDisplaySettings { get; }
        public DbSet<UserDisplaySettings> DisplaySettings { get; }
        public DbSet<Geofence> Geofences { get; }
        public DbSet<ZoneCategory> ZoneCategories { get; }
        public DbSet<Zone> Zones { get; }
        public DbSet<OperatorShift> OperatorShifts { get; }
        public DbSet<OperatorShiftBreak> OperatorShiftBreaks { get; }
        public DbSet<TaskIdempotencyRecord> TaskIdempotencyRecords { get; }

        public Task<int> SaveChangesAsync(CancellationToken ct = default)
        {
            foreach (var p in PlacementsList)
            {
                foreach (var c in p.Cells)
                {
                    if (!CellsList.Contains(c)) CellsList.Add(c);
                }
            }
            return Task.FromResult(1);
        }
    }

    private sealed class TestAsyncDbSet<TEntity>(List<TEntity> data) : DbSet<TEntity>, IQueryable<TEntity>, IAsyncEnumerable<TEntity>
        where TEntity : class
    {
        private readonly IQueryable<TEntity> _queryable = data.AsQueryable();
        public override Microsoft.EntityFrameworkCore.Metadata.IEntityType EntityType => throw new NotImplementedException();
        public Type ElementType => typeof(TEntity);
        public Expression Expression => _queryable.Expression;
        public IQueryProvider Provider => new TestAsyncQueryProvider<TEntity>(_queryable.Provider);
        public IEnumerator<TEntity> GetEnumerator() => data.GetEnumerator();
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => data.GetEnumerator();
        public override IAsyncEnumerator<TEntity> GetAsyncEnumerator(CancellationToken cancellationToken = default) =>
            new TestAsyncEnumerator<TEntity>(data.GetEnumerator());

        public override ValueTask<EntityEntry<TEntity>> AddAsync(TEntity entity, CancellationToken cancellationToken = default)
        {
            data.Add(entity);
            return ValueTask.FromResult<EntityEntry<TEntity>>(null!);
        }
    }

    private sealed class TestAsyncQueryProvider<TEntity>(IQueryProvider inner) : IAsyncQueryProvider
    {
        public IQueryable CreateQuery(Expression expression) => new TestAsyncEnumerable<TEntity>(expression);
        public IQueryable<TElement> CreateQuery<TElement>(Expression expression) => new TestAsyncEnumerable<TElement>(expression);
        public object? Execute(Expression expression) => inner.Execute(expression);
        public TResult Execute<TResult>(Expression expression) => inner.Execute<TResult>(expression);

        public TResult ExecuteAsync<TResult>(Expression expression, CancellationToken cancellationToken = default)
        {
            var resultType = typeof(TResult).GetGenericArguments()[0];
            var executeMethod = typeof(IQueryProvider).GetMethods()
                .First(m => m.Name == nameof(IQueryProvider.Execute) && m.IsGenericMethod)
                .MakeGenericMethod(resultType);
            var executionResult = executeMethod.Invoke(inner, [expression]);
            return (TResult)typeof(Task).GetMethod(nameof(Task.FromResult))!
                .MakeGenericMethod(resultType)
                .Invoke(null, [executionResult])!;
        }
    }

    private sealed class TestAsyncEnumerable<T> : EnumerableQuery<T>, IAsyncEnumerable<T>, IQueryable<T>
    {
        public TestAsyncEnumerable(IEnumerable<T> enumerable) : base(enumerable) { }
        public TestAsyncEnumerable(Expression expression) : base(expression) { }
        public IAsyncEnumerator<T> GetAsyncEnumerator(CancellationToken cancellationToken = default) =>
            new TestAsyncEnumerator<T>(this.AsEnumerable().GetEnumerator());
        IQueryProvider IQueryable.Provider => new TestAsyncQueryProvider<T>(this);
    }

    private sealed class TestAsyncEnumerator<T>(IEnumerator<T> inner) : IAsyncEnumerator<T>
    {
        public T Current => inner.Current;
        public ValueTask DisposeAsync()
        {
            inner.Dispose();
            return ValueTask.CompletedTask;
        }
        public ValueTask<bool> MoveNextAsync() => ValueTask.FromResult(inner.MoveNext());
    }
}
