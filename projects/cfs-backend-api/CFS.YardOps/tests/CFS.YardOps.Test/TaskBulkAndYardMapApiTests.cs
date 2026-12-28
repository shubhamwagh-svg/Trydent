using System.Linq.Expressions;
using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Common;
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

public sealed class TaskBulkAndYardMapApiTests
{
    private static readonly Guid ClientId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid SiteId = Guid.Parse("22222222-2222-2222-2222-222222222222");

    private static ParkingSpot MakeSpot(string bay, int stack, string row)
    {
        var poly = new Polygon(new LinearRing(
        [
            new Coordinate(73.05, 18.90),
            new Coordinate(73.0501, 18.90),
            new Coordinate(73.0501, 18.9001),
            new Coordinate(73.05, 18.9001),
            new Coordinate(73.05, 18.90)
        ])) { SRID = 4326 };

        return new ParkingSpot
        {
            Id = Guid.NewGuid(),
            ClientId = ClientId,
            SiteId = SiteId,
            Bay = bay,
            StackNumber = stack,
            RowCode = row,
            Name = $"{bay}-{stack}-{row}",
            MaxTier = 4,
            IsActive = true,
            Boundary = poly,
            Center = poly.Centroid
        };
    }

    [Fact]
    public async Task CreateTask_And_GetListAndDetail_PersistAndReturnPlanningMetadataFields()
    {
        var db = new FakeYardOpsDbContext();
        db.SpotsList.Add(MakeSpot("B", 11, "B"));
        db.SpotsList.Add(MakeSpot("C", 5, "A"));
        var service = new TaskService(db);

        var plannedStart = DateTimeOffset.Parse("2026-12-18T04:30:00Z");
        var (created, _) = await service.CreateTaskAsync(
            ClientId,
            SiteId,
            "planner-1",
            TaskType.PICKUP,
            TaskPriority.HIGH,
            YardTaskStatus.UNASSIGNED,
            "MSCU1000001",
            "C-5-A-G",
            aiScore: null,
            overrideSlot: null,
            overrideReason: null,
            equipmentId: "RS-01",
            operatorId: null,
            due: null,
            notes: "Handle carefully",
            source: "B-11-B-G",
            ct: CancellationToken.None,
            containerSize: "20FT",
            cycle: "IMPORT",
            containerType: "DRY",
            isoCode: "22G1",
            plannedStartTime: plannedStart,
            customerReference: "JOB-1024",
            movementCategory: "IMPORT_DELIVERY",
            specialHandling: "REEFER_MONITOR");

        Assert.Equal(plannedStart, created.PlannedStartTime);
        Assert.Equal("JOB-1024", created.CustomerReference);
        Assert.Equal("IMPORT_DELIVERY", created.MovementCategory);
        Assert.Equal("REEFER_MONITOR", created.SpecialHandling);

        var paged = await service.GetTasksAsync(
            ClientId, SiteId, 1, 10, null, null, null, null, null, null, null, null, null, null, null, null, null, "-createdAt", null, CancellationToken.None);
        var listItem = Assert.Single(paged.Items);
        Assert.Equal(plannedStart, listItem.PlannedStartTime);
        Assert.Equal("JOB-1024", listItem.CustomerReference);
        Assert.Equal("IMPORT_DELIVERY", listItem.MovementCategory);
        Assert.Equal("REEFER_MONITOR", listItem.SpecialHandling);

        var detail = await service.GetTaskDetailAsync(ClientId, SiteId, created.Id, CancellationToken.None);
        Assert.Equal(plannedStart, detail.PlannedStartTime);
        Assert.Equal("JOB-1024", detail.CustomerReference);
        Assert.Equal("IMPORT_DELIVERY", detail.MovementCategory);
        Assert.Equal("REEFER_MONITOR", detail.SpecialHandling);
    }

    [Fact]
    public async Task GetTasks_ViewLatest_ExcludesSubTasksFromTopLevelRowsAndCounts()
    {
        var db = new FakeYardOpsDbContext();
        db.SpotsList.AddRange([MakeSpot("B", 11, "B"), MakeSpot("C", 5, "A")]);
        var service = new TaskService(db);

        var linked = await service.CreateLinkedTasksAsync(
            ClientId,
            SiteId,
            "planner-1",
            new CreateLinkedTasksRequest
            {
                TargetContainerNo = "MSCU1000001",
                Tasks =
                [
                    new CreateLinkedTaskItem
                    {
                        Type = "REHANDLE",
                        Priority = "MEDIUM",
                        ContainerNo = "MSCU1000002",
                        ContainerSize = "20FT",
                        Source = "B-11-B-1",
                        Destination = "C-5-A-G"
                    },
                    new CreateLinkedTaskItem
                    {
                        Type = "PICKUP",
                        Priority = "MEDIUM",
                        ContainerNo = "MSCU1000001",
                        ContainerSize = "20FT",
                        Source = "B-11-B-G"
                    }
                ]
            },
            CancellationToken.None);

        Assert.Equal(2, linked.TotalTasks);

        var pagedLatest = await service.GetTasksAsync(
            ClientId, SiteId, 1, 20, null, null, null, null, null, null, null, null, null, null, null, null, null, "-createdAt", "latest", CancellationToken.None);

        Assert.Equal(1, pagedLatest.TotalCount);
        var mainRow = Assert.Single(pagedLatest.Items);
        Assert.Equal("MSCU1000001", mainRow.ContainerNo);
        Assert.NotNull(mainRow.SubTasks);
        var subRow = Assert.Single(mainRow.SubTasks!);
        Assert.Equal("MSCU1000002", subRow.ContainerNo);

        var summaryLatest = await service.GetSummaryAsync(
            ClientId, SiteId, null, null, null, null, null, null, null, null, null, null, null, null, null, null, "latest", CancellationToken.None);
        Assert.Equal(1, summaryLatest.Total);
    }

    [Fact]
    public async Task CreateLinkedTasks_RefusesUnknownTaskType_With400_AndCreatesNothing()
    {
        var db = new FakeYardOpsDbContext();
        db.SpotsList.AddRange([MakeSpot("B", 11, "B"), MakeSpot("C", 5, "A")]);
        var service = new TaskService(db);

        var ex = await Assert.ThrowsAsync<TaskApiException>(() => service.CreateLinkedTasksAsync(
            ClientId,
            SiteId,
            "planner-1",
            new CreateLinkedTasksRequest
            {
                TargetContainerNo = "MSCU1000001",
                Tasks =
                [
                    new CreateLinkedTaskItem
                    {
                        Type = "REHANDLE",
                        Priority = "MEDIUM",
                        ContainerNo = "MSCU1000002",
                        ContainerSize = "20FT",
                        Source = "B-11-B-1",
                        Destination = "C-5-A-G"
                    },
                    new CreateLinkedTaskItem
                    {
                        Type = "UNKNOWN_MOVE",
                        Priority = "MEDIUM",
                        ContainerNo = "MSCU1000001",
                        ContainerSize = "20FT",
                        Source = "B-11-B-G"
                    }
                ]
            },
            CancellationToken.None));

        Assert.Equal(400, ex.StatusCode);
        Assert.Equal("INVALID_TASK_TYPE", ex.Code);
        Assert.Empty(db.TasksList);

        var exNumeric = await Assert.ThrowsAsync<TaskApiException>(() => service.CreateLinkedTasksAsync(
            ClientId,
            SiteId,
            "planner-1",
            new CreateLinkedTasksRequest
            {
                Tasks =
                [
                    new CreateLinkedTaskItem
                    {
                        Type = "99",
                        Priority = "MEDIUM",
                        ContainerNo = "MSCU1000001",
                        Source = "GATE"
                    }
                ]
            },
            CancellationToken.None));
        Assert.Equal(400, exNumeric.StatusCode);
    }

    [Fact]
    public async Task CompleteTask_WhenDestinationIsEmpty_PreservesContainerPlacement()
    {
        var db = new FakeYardOpsDbContext();
        var spot = MakeSpot("B", 11, "B");
        db.SpotsList.Add(spot);

        var placement = new ContainerPlacement
        {
            Id = Guid.NewGuid(),
            ClientId = ClientId,
            SiteId = SiteId,
            ParkingSpotId = spot.Id,
            ParkingSpotName = "B-11-B",
            ContainerNumber = "MSCU1000001",
            Size = ContainerSize.Ft20,
            Bay = "B",
            LogicalStackNumber = 11,
            RowCode = "B",
            Tier = 1,
            ParkingLocation = "B-11-B-G",
            Position = "11",
            PlacementPoint = spot.Center!
        };
        var cell = new PlacementCell
        {
            Id = Guid.NewGuid(),
            PlacementId = placement.Id,
            ParkingSpotId = spot.Id,
            Tier = 1,
            OccupiedAt = DateTimeOffset.UtcNow.AddHours(-1)
        };
        placement.Cells.Add(cell);
        db.PlacementsList.Add(placement);
        db.CellsList.Add(cell);

        var task = new YardTask
        {
            Id = "TSK-003100",
            ClientId = ClientId,
            SiteId = SiteId,
            Type = TaskType.PICKUP,
            Priority = TaskPriority.MEDIUM,
            Status = YardTaskStatus.ASSIGNED,
            ContainerNo = "MSCU1000001",
            Source = "B-11-B-G",
            Destination = string.Empty,
            OperatorId = "OP-1",
            CreatedBy = "planner-1",
            Steps =
            [
                new YardTaskStep { TaskId = "TSK-003100", No = 1, Label = "Pick from B-11-B-G", State = StepState.PENDING },
                new YardTaskStep { TaskId = "TSK-003100", No = 2, Label = "Move to destination", State = StepState.PENDING },
                new YardTaskStep { TaskId = "TSK-003100", No = 3, Label = "Confirm drop", State = StepState.PENDING }
            ]
        };
        db.TasksList.Add(task);

        var service = new TaskService(db);
        var completed = await service.CompleteTaskAsync(ClientId, SiteId, "TSK-003100", "op-1", stepNo: null, CancellationToken.None);

        Assert.Equal("COMPLETED", completed.Status);
        Assert.Null(placement.RemovedAt);
        Assert.Null(cell.ReleasedAt);

        // Contrast: completing a PICKUP with explicit GATE OUT destination still clears placement
        var gateOutTask = new YardTask
        {
            Id = "TSK-003101",
            ClientId = ClientId,
            SiteId = SiteId,
            Type = TaskType.PICKUP,
            Priority = TaskPriority.MEDIUM,
            Status = YardTaskStatus.ASSIGNED,
            ContainerNo = "MSCU1000001",
            Source = "B-11-B-G",
            Destination = "GATE OUT",
            OperatorId = "OP-1",
            CreatedBy = "planner-1",
            Steps =
            [
                new YardTaskStep { TaskId = "TSK-003101", No = 1, Label = "Pick", State = StepState.PENDING },
                new YardTaskStep { TaskId = "TSK-003101", No = 2, Label = "Move", State = StepState.PENDING },
                new YardTaskStep { TaskId = "TSK-003101", No = 3, Label = "Drop", State = StepState.PENDING }
            ]
        };
        db.TasksList.Add(gateOutTask);

        await service.CompleteTaskAsync(ClientId, SiteId, "TSK-003101", "op-1", stepNo: null, CancellationToken.None);
        Assert.NotNull(placement.RemovedAt);
        Assert.NotNull(cell.ReleasedAt);
    }

    [Fact]
    public async Task CreateBulkTasks_OrdersBySequence_IsolatesErrors_HandlesFallbacks_AndSavesAudit()
    {
        var db = new FakeYardOpsDbContext();
        db.SpotsList.AddRange([MakeSpot("B", 11, "B"), MakeSpot("C", 5, "A")]);
        db.HoldsList.Add(new ContainerHoldRecord
        {
            ClientId = ClientId,
            SiteId = SiteId,
            ContainerNo = "MSCU1000002",
            Type = "Customs",
            Reason = "Inspection hold",
            IsActive = true
        });
        db.EquipmentList.Add(new YardEquipment
        {
            ClientId = ClientId,
            EquipmentId = "TAB-01",
            Type = "Tablet",
            Status = "Active"
        });

        var service = new TaskService(db);
        var uploadedAt = DateTimeOffset.Parse("2026-12-17T06:30:00Z");
        var planned1 = DateTimeOffset.Parse("2026-12-18T04:30:00Z");

        var response = await service.CreateBulkTasksAsync(
            ClientId,
            SiteId,
            "bulk-user@cfs.local",
            new BulkCreateTasksRequest
            {
                FileName = "bulk-tasks.xlsx",
                FileContent = Convert.ToBase64String("sample"u8.ToArray()),
                UploadedAt = uploadedAt,
                TotalRecords = 5,
                Rejected =
                [
                    new BulkRejectedRowRequest
                    {
                        RowNo = 5,
                        ContainerNo = "ABCD123",
                        Errors = ["Invalid ISO container check digit"]
                    }
                ],
                Tasks =
                [
                    // Sent intentionally out of sequence order (row 3 has sequence 2, row 2 has sequence 1)
                    new BulkCreateTaskRowRequest
                    {
                        RowNo = 3,
                        Sequence = 2,
                        Type = "PICKUP",
                        Priority = "MEDIUM",
                        Status = "UNASSIGNED",
                        ContainerNo = "MSCU1000002", // on hold -> should fail without stopping others
                        ContainerSize = "20",
                        ContainerType = "DRY",
                        Destination = "GATE OUT"
                    },
                    new BulkCreateTaskRowRequest
                    {
                        RowNo = 2,
                        Sequence = 1,
                        Type = "PICKUP",
                        Priority = "HIGH",
                        Status = "ASSIGNED",
                        ContainerNo = "MSCU1000001",
                        ContainerSize = "40",
                        ContainerType = "REEFER",
                        IsoCode = "45R1",
                        MovementCategory = "EXPORT_LOAD",
                        SpecialHandling = "PLUG_IN",
                        Source = "GATE IN",
                        Destination = "GATE OUT",
                        Equipment = "Unregistered ReachStacker 9",
                        Operator = "Unregistered Driver Raj",
                        PlannedStartTime = planned1,
                        CustomerReference = "JOB-1024",
                        Notes = "Handle first"
                    },
                    new BulkCreateTaskRowRequest
                    {
                        RowNo = 4,
                        Sequence = 3,
                        Type = "DROP",
                        Priority = "LOW",
                        Status = "UNASSIGNED",
                        ContainerNo = "MSCU1000003",
                        ContainerSize = "45",
                        ContainerType = "DRY",
                        Source = "GATE",
                        Destination = "C-5-A-G",
                        EquipmentId = "TAB-01" // invalid equipment type -> should fail cleanly
                    }
                ]
            },
            CancellationToken.None);

        Assert.Equal(3, response.Results.Count);

        // Processed in sequence order: seq 1 (row 2) first, seq 2 (row 3) second, seq 3 (row 4) third
        Assert.Equal(2, response.Results[0].RowNo);
        Assert.True(response.Results[0].Success);
        Assert.False(string.IsNullOrWhiteSpace(response.Results[0].TaskId));
        Assert.Null(response.Results[0].Error);

        Assert.Equal(3, response.Results[1].RowNo);
        Assert.False(response.Results[1].Success);
        Assert.Null(response.Results[1].TaskId);
        Assert.Contains("hold", response.Results[1].Error!, StringComparison.OrdinalIgnoreCase);

        Assert.Equal(4, response.Results[2].RowNo);
        Assert.False(response.Results[2].Success);
        Assert.Contains("Tablet", response.Results[2].Error!, StringComparison.OrdinalIgnoreCase);

        // Only 1 task created (screen-rejected row 5 & failed rows 3, 4 did not create tasks)
        var createdTask = Assert.Single(db.TasksList);
        Assert.Equal("MSCU1000001", createdTask.ContainerNo);
        Assert.Equal("40FT", createdTask.ContainerSize);
        Assert.Equal("Unregistered ReachStacker 9", createdTask.EquipmentId);
        Assert.Equal("Unregistered Driver Raj", createdTask.OperatorName);
        Assert.Equal(planned1, createdTask.PlannedStartTime);
        Assert.Equal("JOB-1024", createdTask.CustomerReference);
        Assert.Equal("EXPORT_LOAD", createdTask.MovementCategory);
        Assert.Equal("PLUG_IN", createdTask.SpecialHandling);

        // Audit record stored cleanly
        var bulkAudit = Assert.Single(db.BulkUploadsList);
        Assert.Equal("bulk-tasks.xlsx", bulkAudit.FileName);
        Assert.Equal("bulk-user@cfs.local", bulkAudit.UploadedBy);
        Assert.Equal(uploadedAt, bulkAudit.UploadedAt);
        Assert.Equal(5, bulkAudit.TotalRecords);
        Assert.Equal(1, bulkAudit.CreatedCount);
        Assert.Equal(1, bulkAudit.RejectedCount);
        Assert.Equal(2, bulkAudit.FailedCount);
        Assert.Contains("MSCU1000001", bulkAudit.CreatedTasksJson);
        Assert.Contains("ABCD123", bulkAudit.RejectedRowsJson);
        Assert.Contains("MSCU1000002", bulkAudit.RejectedRowsJson);
        Assert.Contains(db.AuditLogsList, a => a.Entity == "bulk_upload" && a.Action == "BULK_CREATE");

        // Created bulk task is immediately visible in both standard and view=latest task lists
        var allList = await service.GetTasksAsync(
            ClientId, SiteId, 1, 20, null, null, null, null, null, null, null, null, null, null, null, null, null, "-createdAt", null, CancellationToken.None);
        var listedAll = Assert.Single(allList.Items);
        Assert.Equal(createdTask.Id, listedAll.Id);
        Assert.Equal("JOB-1024", listedAll.CustomerReference);
        Assert.Equal(planned1, listedAll.PlannedStartTime);

        var latestList = await service.GetTasksAsync(
            ClientId, SiteId, 1, 20, null, null, null, null, null, null, null, null, null, null, null, null, null, "-createdAt", "latest", CancellationToken.None);
        var listedLatest = Assert.Single(latestList.Items);
        Assert.Equal(createdTask.Id, listedLatest.Id);
        Assert.Equal("EXPORT_LOAD", listedLatest.MovementCategory);
        Assert.Equal("PLUG_IN", listedLatest.SpecialHandling);
    }

    [Fact]
    public async Task CreateBulkTasks_WhenDropDestinationMissing_AutoSuggestsDistinctSlots_AndPreservesExplicitAndPickup()
    {
        var db = new FakeYardOpsDbContext();
        db.SpotsList.AddRange([MakeSpot("B", 1, "F"), MakeSpot("B", 3, "F"), MakeSpot("B", 5, "F"), MakeSpot("B", 7, "F")]);

        var aiClient = new StubBulkParkingAiClient(new ParkingAiRecommendResult(
            "SUCCESS",
            [
                new ParkingAiCandidateResult("B-2-F-G", 95.0, "RL-1", "Import Bay"),
                new ParkingAiCandidateResult("B-6-F-G", 91.2, "RL-1", "Import Bay")
            ]));

        var service = new TaskService(db, parkingAiClient: aiClient);

        var response = await service.CreateBulkTasksAsync(
            ClientId,
            SiteId,
            "bulk-user@cfs.local",
            new BulkCreateTasksRequest
            {
                FileName = "ai-bulk.xlsx",
                Tasks =
                [
                    new BulkCreateTaskRowRequest
                    {
                        RowNo = 1,
                        Sequence = 1,
                        Type = "DROP",
                        Priority = "MEDIUM",
                        Status = "UNASSIGNED",
                        ContainerNo = "MSCU2000001",
                        ContainerSize = "40FT",
                        ContainerType = "DRY",
                        CargoStatus = "LOADED",
                        WeightKg = 28000,
                        Source = "GATE",
                        Destination = null
                    },
                    new BulkCreateTaskRowRequest
                    {
                        RowNo = 2,
                        Sequence = 2,
                        Type = "DROP",
                        Priority = "MEDIUM",
                        Status = "UNASSIGNED",
                        ContainerNo = "MSCU2000002",
                        ContainerSize = "40FT",
                        ContainerType = "DRY",
                        Source = "GATE",
                        Destination = "   "
                    },
                    new BulkCreateTaskRowRequest
                    {
                        RowNo = 3,
                        Sequence = 3,
                        Type = "DROP",
                        Priority = "LOW",
                        Status = "UNASSIGNED",
                        ContainerNo = "MSCU2000003",
                        ContainerSize = "20FT",
                        Source = "GATE",
                        Destination = "B-5-F-1"
                    },
                    new BulkCreateTaskRowRequest
                    {
                        RowNo = 4,
                        Sequence = 4,
                        Type = "PICKUP",
                        Priority = "MEDIUM",
                        Status = "UNASSIGNED",
                        ContainerNo = "MSCU2000004",
                        ContainerSize = "20FT",
                        Source = "B-1-F-G",
                        Destination = null
                    }
                ]
            },
            CancellationToken.None,
            authorizationHeader: "Bearer bulk-token");

        Assert.Equal(4, response.Results.Count);
        Assert.All(response.Results, r => Assert.True(r.Success));

        Assert.Equal("B-2-F-G", response.Results[0].Destination);
        Assert.Equal("B-6-F-G", response.Results[1].Destination);
        Assert.Equal("B-5-F-1", response.Results[2].Destination);
        Assert.Null(response.Results[3].Destination);

        // Only the 2 DROP rows without explicit destination called AI
        Assert.Equal(2, aiClient.Requests.Count);
        Assert.Equal("Bearer bulk-token", aiClient.Requests[0].AuthorizationHeader);
        Assert.Equal(28000, aiClient.Requests[0].WeightKg);
        Assert.Equal("DRY", aiClient.Requests[0].CargoType);
        Assert.Contains("B-2-F-G", aiClient.Requests[1].ExcludeLocations!);

        var t1 = Assert.Single(db.TasksList, t => t.ContainerNo == "MSCU2000001");
        Assert.Equal("B-2-F-G", t1.Destination);
        Assert.Equal(95.0, t1.AiScore);
        Assert.Contains(t1.Steps, s => s.No == 2 && s.Label == "Move to destination B-2-F-G");

        var t2 = Assert.Single(db.TasksList, t => t.ContainerNo == "MSCU2000002");
        Assert.Equal("B-6-F-G", t2.Destination);
        Assert.Equal(91.2, t2.AiScore);

        var t3 = Assert.Single(db.TasksList, t => t.ContainerNo == "MSCU2000003");
        Assert.Equal("B-5-F-1", t3.Destination);

        var t4 = Assert.Single(db.TasksList, t => t.ContainerNo == "MSCU2000004");
        Assert.Equal(string.Empty, t4.Destination);
    }

    [Fact]
    public async Task CreateBulkTasks_WhenCancelledOrAiUnavailable_GracefullyCreatesTasks()
    {
        var db = new FakeYardOpsDbContext();
        var aiClient = new StubBulkParkingAiClient(result: null);
        var service = new TaskService(db, parkingAiClient: aiClient);

        var response = await service.CreateBulkTasksAsync(
            ClientId,
            SiteId,
            "bulk-user@cfs.local",
            new BulkCreateTasksRequest
            {
                Tasks =
                [
                    new BulkCreateTaskRowRequest
                    {
                        RowNo = 1,
                        Type = "DROP",
                        Priority = "LOW",
                        Status = "CANCELLED",
                        ContainerNo = "MSCU3000001",
                        ContainerSize = "20FT",
                        Destination = null
                    },
                    new BulkCreateTaskRowRequest
                    {
                        RowNo = 2,
                        Type = "DROP",
                        Priority = "MEDIUM",
                        Status = "UNASSIGNED",
                        ContainerNo = "MSCU3000002",
                        ContainerSize = "20FT",
                        Destination = null
                    }
                ]
            },
            CancellationToken.None);

        Assert.Equal(2, response.Results.Count);
        Assert.All(response.Results, r => Assert.True(r.Success));
        // Only the UNASSIGNED row called AI; CANCELLED skipped AI
        var aiReq = Assert.Single(aiClient.Requests);
        Assert.Equal("MSCU3000002", aiReq.ContainerNumber);
    }

    private sealed class StubBulkParkingAiClient(ParkingAiRecommendResult? result) : IParkingAiClient
    {
        public List<ParkingAiRecommendRequest> Requests { get; } = [];

        public Task<ParkingAiRecommendResult?> RecommendGateInLocationAsync(ParkingAiRecommendRequest request, CancellationToken ct)
        {
            Requests.Add(request);
            return Task.FromResult(result);
        }
    }

    internal sealed class FakeYardOpsDbContext : IYardOpsDbContext
    {
        public List<ParkingSpot> SpotsList { get; } = [];
        public List<ContainerPlacement> PlacementsList { get; } = [];
        public List<PlacementCell> CellsList { get; } = [];
        public List<YardTask> TasksList { get; } = [];
        public List<YardTaskStep> TaskStepsList { get; } = [];
        public List<YardTaskValidation> TaskValidationsList { get; } = [];
        public List<YardEquipment> EquipmentList { get; } = [];
        public List<YardEquipmentDevice> EquipmentDevicesList { get; } = [];
        public List<YardEquipmentSensor> EquipmentSensorsList { get; } = [];
        public List<YardEquipmentSensorEvent> EquipmentSensorEventsList { get; } = [];
        public List<YardOperator> OperatorsList { get; } = [];
        public List<RehandleSettings> SettingsList { get; } = [];
        public List<TaskAuditLog> AuditLogsList { get; } = [];
        public List<YardTaskBulkUpload> BulkUploadsList { get; } = [];
        public List<ContainerHoldRecord> HoldsList { get; } = [];
        public List<YardEvent> EventsList { get; } = [];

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
            EquipmentDevices = new TestAsyncDbSet<YardEquipmentDevice>(EquipmentDevicesList);
            EquipmentSensors = new TestAsyncDbSet<YardEquipmentSensor>(EquipmentSensorsList);
            EquipmentSensorEvents = new TestAsyncDbSet<YardEquipmentSensorEvent>(EquipmentSensorEventsList);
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
            OperatorShifts = new TestAsyncDbSet<OperatorShift>([]);
            OperatorShiftBreaks = new TestAsyncDbSet<OperatorShiftBreak>([]);
            TaskIdempotencyRecords = new TestAsyncDbSet<TaskIdempotencyRecord>([]);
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

        public Task<int> SaveChangesAsync(CancellationToken ct = default) => Task.FromResult(1);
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
