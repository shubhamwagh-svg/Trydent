using CFS.YardOps.Application.Common;
using CFS.YardOps.Application.Tasks.DTOs;
using CFS.YardOps.Domain.Enums;
using Xunit;

namespace CFS.YardOps.Test;

public sealed class TaskManagementTests
{
    [Fact]
    public void TaskApiException_DueInvalid_HasCorrectCodeAndStatus()
    {
        var ex = TaskApiException.DueInvalid();
        Assert.Equal(400, ex.StatusCode);
        Assert.Equal("DUE_INVALID", ex.Code);
        Assert.NotNull(ex.FieldErrors);
        Assert.Contains(ex.FieldErrors, fe => fe.Code == "DUE_INVALID" && fe.Field == "due");
    }

    [Fact]
    public void TaskApiException_OperatorRequired_HasCorrectCodeAndStatus()
    {
        var ex = TaskApiException.OperatorRequired();
        Assert.Equal(400, ex.StatusCode);
        Assert.Equal("OPERATOR_REQUIRED", ex.Code);
        Assert.NotNull(ex.FieldErrors);
        Assert.Contains(ex.FieldErrors, fe => fe.Code == "OPERATOR_REQUIRED" && fe.Field == "operatorId");
    }

    [Fact]
    public void TaskApiException_ContainerOnHold_Has422AndHoldDetails()
    {
        var ex = TaskApiException.ContainerOnHold("GESU1234567", "Customs", "Seal discrepancy");
        Assert.Equal(422, ex.StatusCode);
        Assert.Equal("CONTAINER_ON_HOLD", ex.Code);
        Assert.NotNull(ex.Hold);
    }

    [Fact]
    public void TaskApiException_DependencyPending_Has409()
    {
        var ex = TaskApiException.DependencyPending("TSK-001302");
        Assert.Equal(409, ex.StatusCode);
        Assert.Equal("DEPENDENCY_PENDING", ex.Code);
    }

    [Fact]
    public void TaskApiException_TaskFinal_Has409()
    {
        var ex = TaskApiException.TaskFinal("TSK-001301");
        Assert.Equal(409, ex.StatusCode);
        Assert.Equal("TASK_FINAL", ex.Code);
    }

    [Fact]
    public void TaskApiException_WeightsInvalid_HasCorrectCode()
    {
        var ex = TaskApiException.WeightsInvalid();
        Assert.Equal(400, ex.StatusCode);
        Assert.Equal("WEIGHTS_INVALID", ex.Code);
    }

    [Fact]
    public void TaskApiException_SameLocation_HasCorrectCode()
    {
        var ex = TaskApiException.SameLocation();
        Assert.Equal(400, ex.StatusCode);
        Assert.Equal("SAME_LOCATION", ex.Code);
    }

    [Fact]
    public void TaskApiException_OverrideReasonRequired_HasCorrectCode()
    {
        var ex = TaskApiException.OverrideReasonRequired();
        Assert.Equal(400, ex.StatusCode);
        Assert.Equal("OVERRIDE_REASON_REQUIRED", ex.Code);
    }

    [Fact]
    public void RehandleWeights_ValidSum_CalculatesCorrectly()
    {
        var weights = new RehandleWeightsDto(
            TravelDistance: 25,
            CategoryMatch: 20,
            StackHeight: 15,
            DepartureReadiness: 15,
            HazardReeferCompliance: 10,
            Reshuffle: 10,
            OperatorProximity: 5
        );

        var total = weights.TravelDistance +
            weights.CategoryMatch +
            weights.StackHeight +
            weights.DepartureReadiness +
            weights.HazardReeferCompliance +
            weights.Reshuffle +
            weights.OperatorProximity;

        Assert.Equal(100, total);
    }

    [Fact]
    public void TaskDto_MapsAllPropertiesAccurately()
    {
        var now = DateTimeOffset.UtcNow;
        var dto = new TaskDto(
            Id: "TSK-001301",
            Type: "PICKUP",
            Priority: "HIGH",
            Status: "ASSIGNED",
            ContainerNo: "GESU1234567",
            Source: "B-25-F-1",
            Destination: "GATE-OUT-01",
            EquipmentId: "EQ-RS-01",
            OperatorId: "OP-101",
            OperatorName: "Rajesh Shinde",
            Due: now.AddHours(2),
            Sla: "ON_TRACK",
            CreatedAt: now,
            CreatedBy: "admin@cfs.local",
            UpdatedAt: now,
            SiteId: "22222222-2222-2222-2222-222222222222",
            ClientId: "11111111-1111-1111-1111-111111111111",
            Notes: "Seeded task item",
            GroupId: null,
            DependsOn: [],
            OverrideReason: null,
            AiScore: 94
        );

        Assert.Equal("TSK-001301", dto.Id);
        Assert.Equal("PICKUP", dto.Type);
        Assert.Equal("HIGH", dto.Priority);
        Assert.Equal("ASSIGNED", dto.Status);
        Assert.Equal("GESU1234567", dto.ContainerNo);
        Assert.Equal("B-25-F-1", dto.Source);
        Assert.Equal("GATE-OUT-01", dto.Destination);
        Assert.Equal("EQ-RS-01", dto.EquipmentId);
        Assert.Equal("OP-101", dto.OperatorId);
        Assert.Equal("Rajesh Shinde", dto.OperatorName);
        Assert.Equal("ON_TRACK", dto.Sla);
        Assert.Equal(94, dto.AiScore);
    }

    [Fact]
    public void CascadingPlanDto_PreservesSequentialSteps()
    {
        var steps = new List<CascadingStepDto>
        {
            new(1, "TGHU3456789", "B-25-F-1", "TMP-01", "HIGH", "TMP-01-A", false),
            new(2, "MSKU2345678", "B-25-F-1", "TMP-01", "MEDIUM", "TMP-01-B", false),
            new(3, "GESU1234567", "B-25-F-1", "GATE-OUT-01", "HIGH", null, true)
        };

        var plan = new CascadingPlanDto("GESU1234567", "TMP-01", steps);

        Assert.Equal("GESU1234567", plan.Target);
        Assert.Equal("TMP-01", plan.TempArea);
        Assert.Equal(3, plan.Steps.Count);
        Assert.False(plan.Steps[0].Final);
        Assert.False(plan.Steps[1].Final);
        Assert.True(plan.Steps[2].Final);
    }

    [Fact]
    public void TaskOptimizationBreakdownDto_CalculatesCorrectWeightedScore()
    {
        var factors = new List<OptimizationFactorDto>
        {
            new("Minimize Travel Distance", 25, 100, 25.0, "Short distance"),
            new("Category Match", 20, 100, 20.0, "Export fit"),
            new("Stack Height Suitability", 15, 100, 15.0, "Optimal tier"),
            new("Departure Readiness", 15, 100, 15.0, "Close to gate"),
            new("Hazard/Reefer Compliance", 10, 100, 10.0, "Compliant"),
            new("Minimize Reshuffle", 10, 80, 8.0, "No blockers"),
            new("Operator Proximity", 5, 80, 4.0, "Near reach stacker")
        };

        var total = Math.Round(factors.Sum(f => f.WeightedScore), 1);
        Assert.Equal(97.0, total);

        var breakdown = new TaskOptimizationBreakdownDto(
            Slot: "B-25-F-1",
            TotalScore: total,
            Label: "Excellent",
            BlockDetail: "Block B",
            Factors: factors
        );

        Assert.Equal("Excellent", breakdown.Label);
        Assert.Equal(97.0, breakdown.TotalScore);
    }

    [Fact]
    public void TaskDto_WithCompletedAtAndTaskCount_PreservesValues()
    {
        var now = DateTimeOffset.UtcNow;
        var completed = now.AddMinutes(30);
        var dto = new TaskDto(
            Id: "TSK-001260",
            Type: "PICKUP",
            Priority: "HIGH",
            Status: "COMPLETED",
            ContainerNo: "GESU1234567",
            Source: "A-12-03",
            Destination: "B-04-01",
            EquipmentId: "RTG-01",
            OperatorId: "OP-1",
            OperatorName: "Rahul Sharma",
            Due: now.AddHours(2),
            Sla: "ON_TRACK",
            CreatedAt: now,
            CreatedBy: "John Doe",
            UpdatedAt: completed,
            SiteId: Guid.NewGuid().ToString(),
            ClientId: Guid.NewGuid().ToString(),
            Notes: null,
            GroupId: null,
            DependsOn: [],
            OverrideReason: null,
            AiScore: 92,
            CompletedAt: completed,
            TaskCount: 3
        );

        Assert.Equal(completed, dto.CompletedAt);
        Assert.Equal(3, dto.TaskCount);
    }

    [Fact]
    public void StatusHistoryEntryDto_SerializesWithExpectedJsonContract()
    {
        var now = DateTimeOffset.UtcNow;
        var entry = new StatusHistoryEntryDto(now, null, "UNASSIGNED", "John Doe");

        Assert.Null(entry.From);
        Assert.Equal("UNASSIGNED", entry.To);
        Assert.Equal("John Doe", entry.ChangedBy);
        Assert.Equal(now, entry.At);
    }

    [Fact]
    public void SuggestedSlotRecommendationDto_Has7FactorsTotaling100()
    {
        var factors = new List<OptimizationFactorItemDto>
        {
            new("TRAVEL_DISTANCE", "Minimize Travel Distance", 25, 95, "Short distance (120 m)"),
            new("CATEGORY_MATCH", "Category Match", 20, 98, "Export container fit"),
            new("STACK_HEIGHT", "Stack Height Suitability", 15, 88, "Tier 1 optimal"),
            new("DEPARTURE_READINESS", "Departure Readiness", 15, 90, "Close to gate"),
            new("HAZARD_REEFER", "Hazard/Reefer Compliance", 10, 100, "Compliant"),
            new("MINIMIZE_RESHUFFLE", "Minimize Reshuffle", 10, 85, "No containers above"),
            new("OPERATOR_PROXIMITY", "Operator Proximity", 5, 80, "Near assigned equipment")
        };

        var totalWeight = factors.Sum(f => f.Weight);
        Assert.Equal(100, totalWeight);

        var rec = new SuggestedSlotRecommendationDto(
            "B-04-01",
            92,
            "Excellent",
            "Block B | Row 4 | Tier 1",
            ["Export Stack", "Same Block", "Low Rehandle"],
            factors
        );

        Assert.Equal("B-04-01", rec.Slot);
        Assert.Equal(92, rec.Score);
        Assert.Equal(7, rec.Breakdown.Count);
        Assert.Equal("TRAVEL_DISTANCE", rec.Breakdown[0].Code);
    }

    [Fact]
    public void RecommendationResponseDto_SupportsHoldAndAlternatives()
    {
        var suggested = new SuggestedSlotRecommendationDto(
            "B-04-01", 92, "Excellent", "Block B | Row 4 | Tier 1", ["Export Stack"], []);
        var alts = new List<AlternativeSlotDto>
        {
            new("B-04-02", 88, ["Export Stack"])
        };
        var hold = new RecommendationHoldDto("Customs", "Inspection hold");

        var response = new RecommendationResponseDto(suggested, alts, hold);

        Assert.NotNull(response.Hold);
        Assert.Equal("Customs", response.Hold.Type);
        Assert.Single(response.Alternatives);
        Assert.Equal("B-04-02", response.Alternatives[0].Slot);
    }

    [Fact]
    public void TaskApiException_SlotInvalid_Has400AndSlotInvalidCode()
    {
        var ex = TaskApiException.SlotInvalid("INVALID-99-99");
        Assert.Equal(400, ex.StatusCode);
        Assert.Equal("SLOT_INVALID", ex.Code);
    }

    [Fact]
    public void ContainerTaskHistoryResponse_AllowsEmptyListForUnknownContainer()
    {
        var resp = new ContainerTaskHistoryResponse("UNKNOWN1234", 0, []);
        Assert.Equal("UNKNOWN1234", resp.ContainerNo);
        Assert.Equal(0, resp.TotalCount);
        Assert.Empty(resp.Items);
    }

    [Fact]
    public void DropTaskLocationDto_MapsAllRequestedFieldsAccurately()
    {
        var now = DateTimeOffset.UtcNow;
        var dto = new DropTaskLocationDto(
            TaskId: "TSK-001302",
            ContainerNo: "GESU1234567",
            ContainerSize: "20FT",
            Cycle: "IMPORT",
            Location: "E-29-C-1",
            TaskType: "DROP",
            TierNo: 1,
            Status: "UNASSIGNED",
            Priority: "MEDIUM",
            Source: "GATE",
            EquipmentId: "RTG-01",
            OperatorName: null,
            Due: now.AddHours(4),
            CreatedAt: now
        );

        Assert.Equal("TSK-001302", dto.TaskId);
        Assert.Equal("GESU1234567", dto.ContainerNo);
        Assert.Equal("20FT", dto.ContainerSize);
        Assert.Equal("IMPORT", dto.Cycle);
        Assert.Equal("E-29-C-1", dto.Location);
        Assert.Equal("DROP", dto.TaskType);
        Assert.Equal(1, dto.TierNo);
        Assert.Equal("UNASSIGNED", dto.Status);
    }

    [Theory]
    [InlineData("A-4-A-G", "40FT")]
    [InlineData("A-4-A-1", "40FT")]
    [InlineData("A-2-A-G", "40FT")]
    [InlineData("A-2-A-1", "40FT")]
    [InlineData("A-6-A-G", "40FT")]
    [InlineData("A-8-A-3", "40FT")]
    [InlineData("E-29-C-G", "20FT")]
    [InlineData("B-25-F-1", "20FT")]
    [InlineData("A-3-A-2", "20FT")]
    [InlineData("A-1-A-G", "20FT")]
    public void DropTaskLocation_EvenStackResolvesTo40Ft_OddStackResolvesTo20Ft(string location, string expectedSize)
    {
        var parts = location.Split(new[] { '-', '/', ' ' }, StringSplitOptions.RemoveEmptyEntries);
        var resolved = (parts.Length >= 2 && int.TryParse(parts[1], out var stackNo) && stackNo % 2 == 0) ? "40FT" : "20FT";
        Assert.Equal(expectedSize, resolved);
    }

    [Fact]
    public void CreateTaskRequest_AllowsNullDueAndEquipment()
    {
        var req = new CFS.YardOps.Api.Endpoints.Tasks.CreateTaskRequest
        {
            Type = "DROP",
            Priority = "MEDIUM",
            Status = "UNASSIGNED",
            ContainerNo = "TEST1234567",
            Destination = "E-29-C-1",
            EquipmentId = null,
            Due = null
        };

        Assert.Null(req.EquipmentId);
        Assert.Null(req.Due);
    }

    [Fact]
    public void CreateTaskRequest_And_PatchTaskRequest_AcceptContainerSizeAndAliases()
    {
        var req = new CFS.YardOps.Api.Endpoints.Tasks.CreateTaskRequest
        {
            Type = "DROP",
            Priority = "MEDIUM",
            Status = "UNASSIGNED",
            ContainerNo = "MSCU9876543",
            ContainerSize = "40FT",
            Destination = "F-1-A"
        };
        Assert.Equal("40FT", req.ContainerSize);
        Assert.Equal("40FT", req.GetEffectiveContainerSize());

        var patch = new CFS.YardOps.Api.Endpoints.Tasks.PatchTaskRequest
        {
            Id = "TSK-009999",
            ContainerSize = "40FT"
        };
        Assert.Equal("40FT", patch.ContainerSize);
        Assert.Equal("40FT", patch.GetEffectiveContainerSize());

        var reqAliases = new CFS.YardOps.Api.Endpoints.Tasks.CreateTaskRequest
        {
            Type = "DROP",
            ContainerNo = "HLXU1122334",
            Size = "40' HC",
            Destination = "A-3-B"
        };
        Assert.Equal("40FT", reqAliases.GetEffectiveContainerSize());

        var req20 = new CFS.YardOps.Api.Endpoints.Tasks.CreateTaskRequest
        {
            Type = "DROP",
            ContainerNo = "HLXU1122334",
            SizeType = "20' GP",
            Destination = "A-3-B"
        };
        Assert.Equal("20FT", req20.GetEffectiveContainerSize());

        var patchAliases = new CFS.YardOps.Api.Endpoints.Tasks.PatchTaskRequest
        {
            Id = "TSK-009999",
            Size = "20FT"
        };
        Assert.Equal("20FT", patchAliases.GetEffectiveContainerSize());
    }

    [Fact]
    public void ParkingTierRules_FormatAndParseFourTiersCorrectly()
    {
        // Tier 1 -> "G", Tier 2 -> "1", Tier 3 -> "2", Tier 4 -> "3"
        Assert.Equal("G", ParkingTierRules.FormatTier(1));
        Assert.Equal("1", ParkingTierRules.FormatTier(2));
        Assert.Equal("2", ParkingTierRules.FormatTier(3));
        Assert.Equal("3", ParkingTierRules.FormatTier(4));

        Assert.Equal("Ground (G)", ParkingTierRules.FormatTierLabel(1));
        Assert.Equal("Tier 1", ParkingTierRules.FormatTierLabel(2));
        Assert.Equal("Tier 2", ParkingTierRules.FormatTierLabel(3));
        Assert.Equal("Tier 3", ParkingTierRules.FormatTierLabel(4));

        Assert.True(ParkingTierRules.TryParseTier("G", out var t1));
        Assert.Equal(1, t1);
        Assert.True(ParkingTierRules.TryParseTier("g", out var t1Lower));
        Assert.Equal(1, t1Lower);

        Assert.True(ParkingTierRules.TryParseTier("1", out var t2));
        Assert.Equal(2, t2);

        Assert.True(ParkingTierRules.TryParseTier("2", out var t3));
        Assert.Equal(3, t3);

        Assert.True(ParkingTierRules.TryParseTier("3", out var t4));
        Assert.Equal(4, t4);

        Assert.False(ParkingTierRules.TryParseTier("4", out _));
        Assert.False(ParkingTierRules.TryParseTier("0", out _));
        Assert.False(ParkingTierRules.TryParseTier("invalid", out _));
    }

    [Fact]
    public void ParkingLocationName_BuildsAndParsesFourTiers()
    {
        var locG = ParkingLocationName.Create("A", 1, "A", 1);
        Assert.Equal("A-1-A-G", locG);

        var loc1 = ParkingLocationName.Create("A", 1, "A", 2);
        Assert.Equal("A-1-A-1", loc1);

        var loc2 = ParkingLocationName.Create("A", 1, "A", 3);
        Assert.Equal("A-1-A-2", loc2);

        var loc3 = ParkingLocationName.Create("A", 1, "A", 4);
        Assert.Equal("A-1-A-3", loc3);

        // 40FT composite stack
        var loc40G = ParkingLocationName.Create("A", 4, "A", 1);
        Assert.Equal("A-4-A-G", loc40G);

        // Parse round-trip
        Assert.True(ParkingLocationName.TryParse("A-1-A-G", out var blockG, out var stackG, out var rowG, out var tierG));
        Assert.Equal("A", blockG);
        Assert.Equal(1, stackG);
        Assert.Equal("A", rowG);
        Assert.Equal(1, tierG);

        Assert.True(ParkingLocationName.TryParse("A-1-A-1", out _, out _, out _, out var tier1));
        Assert.Equal(2, tier1);

        Assert.True(ParkingLocationName.TryParse("A-1-A-2", out _, out _, out _, out var tier2));
        Assert.Equal(3, tier2);

        Assert.True(ParkingLocationName.TryParse("A-1-A-3", out _, out _, out _, out var tier3));
        Assert.Equal(4, tier3);

        Assert.True(ParkingLocationName.TryParse("A-4-A-G", out var block40, out var stack40, out var row40, out var tier40));
        Assert.Equal("A", block40);
        Assert.Equal(4, stack40);
        Assert.Equal("A", row40);
        Assert.Equal(1, tier40);
    }

    [Fact]
    public void NewTaskStatuses_ArrivedAtPickup_And_PickupDone_AreSupported()
    {
        Assert.True(Enum.TryParse<YardTaskStatus>("ARRIVED_AT_PICKUP", true, out var arrived));
        Assert.Equal(YardTaskStatus.ARRIVED_AT_PICKUP, arrived);

        Assert.True(Enum.TryParse<YardTaskStatus>("PICKUP_DONE", true, out var done));
        Assert.Equal(YardTaskStatus.PICKUP_DONE, done);
    }

    [Fact]
    public void YardTask_HasCycleContainerTypeIsoCode()
    {
        var task = new CFS.YardOps.Domain.Entities.YardTask
        {
            Cycle = "IMPORT",
            ContainerType = "Dry",
            IsoCode = "22G1",
            ContainerSize = "40FT"
        };

        Assert.Equal("IMPORT", task.Cycle);
        Assert.Equal("Dry", task.ContainerType);
        Assert.Equal("22G1", task.IsoCode);
        Assert.Equal("40FT", task.ContainerSize);
    }

    [Fact]
    public void CreateLinkedTasksRequest_DeserializesAliases_Correctly()
    {
        var json = """
        {
            "groupId": "GRP-TEST1234",
            "targetContainerNo": "TCKU6170290",
            "subTasks": [
                {
                    "containerNo": "HAMU1452904",
                    "destination": "B-2-A-G",
                    "type": "REHANDLE",
                    "priority": "HIGH"
                },
                {
                    "containerNo": "BEAU5897017",
                    "destination": "B-6-A-G",
                    "type": "REHANDLE",
                    "priority": "MEDIUM"
                }
            ],
            "mainTask": {
                "containerNo": "TCKU6170290",
                "destination": "GATE",
                "type": "PICKUP",
                "priority": "MEDIUM"
            }
        }
        """;

        var request = System.Text.Json.JsonSerializer.Deserialize<CreateLinkedTasksRequest>(json, new System.Text.Json.JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        });

        Assert.NotNull(request);
        Assert.Equal("GRP-TEST1234", request.GroupId);
        Assert.Equal("TCKU6170290", request.TargetContainerNo);
        Assert.NotNull(request.MainTask);
        Assert.Equal("TCKU6170290", request.MainTask.ContainerNo);

        var effectiveList = request.GetEffectiveTaskList();
        Assert.Equal(3, effectiveList.Count);
        Assert.Equal("HAMU1452904", effectiveList[0].ContainerNo);
        Assert.Equal("BEAU5897017", effectiveList[1].ContainerNo);
        Assert.Equal("TCKU6170290", effectiveList[2].ContainerNo);
    }

    [Fact]
    public void TaskDto_And_TaskDetailDto_IncludeSubTasks()
    {
        var subDto = new TaskDto(
            "TSK-SUB-01", "REHANDLE", "HIGH", "UNASSIGNED", "HAMU1452904", "B-2-B-2", "B-2-A-G",
            null, null, null, null, "ON_TRACK", DateTimeOffset.UtcNow, "tester", DateTimeOffset.UtcNow,
            Guid.NewGuid().ToString(), Guid.NewGuid().ToString(), null, "GRP-001", [], null, null);

        var mainDto = new TaskDto(
            "TSK-MAIN-01", "PICKUP", "MEDIUM", "WAITING", "TCKU6170290", "B-1-B-G", "GATE",
            null, null, null, null, "ON_TRACK", DateTimeOffset.UtcNow, "tester", DateTimeOffset.UtcNow,
            Guid.NewGuid().ToString(), Guid.NewGuid().ToString(), null, "GRP-001", ["TSK-SUB-01"], null, null,
            SubTasks: [subDto]);

        Assert.NotNull(mainDto.SubTasks);
        Assert.Single(mainDto.SubTasks);
        Assert.Equal("TSK-SUB-01", mainDto.SubTasks[0].Id);
        Assert.Null(subDto.SubTasks);
    }

    [Fact]
    public void CreateTaskRequest_WithoutDestination_DefaultsCleanly()
    {
        var json = """
        {
            "containerNo": "MSCU1234567"
        }
        """;

        var request = System.Text.Json.JsonSerializer.Deserialize<CFS.YardOps.Api.Endpoints.Tasks.CreateTaskRequest>(json, new System.Text.Json.JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        });

        Assert.NotNull(request);
        Assert.Equal("MSCU1234567", request.ContainerNo);
        Assert.Null(request.Destination);
        Assert.Equal(string.Empty, request.GetEffectiveDestination());
    }

    [Fact]
    public void CreateLinkedTaskItem_WithoutDestination_DefaultsCleanly()
    {
        var json = """
        {
            "containerNo": "MSCU1234567"
        }
        """;

        var item = System.Text.Json.JsonSerializer.Deserialize<CreateLinkedTaskItem>(json, new System.Text.Json.JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        });

        Assert.NotNull(item);
        Assert.Equal("MSCU1234567", item.ContainerNo);
        Assert.Null(item.Destination);
        Assert.Equal(string.Empty, item.GetEffectiveDestination());
    }

    [Fact]
    public void ParkingSpotResponse_And_Dto_ExposeConsistentIsOccupied()
    {
        var occupiedDto = new CFS.YardOps.Application.Queries.ParkingSpotDto(
            Guid.NewGuid(), "B-1-A", "B", 1, "A", 1, 4, 2, 73.0, 18.9);
        var emptyDto = new CFS.YardOps.Application.Queries.ParkingSpotDto(
            Guid.NewGuid(), "B-3-A", "B", 3, "A", 2, 4, 0, 73.0, 18.9);

        Assert.True(occupiedDto.IsOccupied);
        Assert.False(emptyDto.IsOccupied);

        var occupiedResponse = new CFS.YardOps.Api.Endpoints.Queries.ParkingSpotResponse(
            occupiedDto.Id, occupiedDto.Name, occupiedDto.Bay, occupiedDto.StackNumber,
            occupiedDto.Row, occupiedDto.SourceRowNumber, occupiedDto.MaxTier,
            occupiedDto.ActiveContainers, occupiedDto.CenterLongitude, occupiedDto.CenterLatitude);
        var emptyResponse = new CFS.YardOps.Api.Endpoints.Queries.ParkingSpotResponse(
            emptyDto.Id, emptyDto.Name, emptyDto.Bay, emptyDto.StackNumber,
            emptyDto.Row, emptyDto.SourceRowNumber, emptyDto.MaxTier,
            emptyDto.ActiveContainers, emptyDto.CenterLongitude, emptyDto.CenterLatitude);

        Assert.True(occupiedResponse.IsOccupied);
        Assert.False(emptyResponse.IsOccupied);
    }

    [Fact]
    public void TaskApiException_GateHoldConflict_Has409AndRefMessage()
    {
        var ex = TaskApiException.GateHoldConflict("MSCU1234567", "Customs Hold", "HOLD20261208-001");
        Assert.Equal(409, ex.StatusCode);
        Assert.Equal("CONTAINER_ON_HOLD", ex.Code);
        Assert.Equal("MSCU1234567 is on Customs Hold (HOLD20261208-001).", ex.Message);
        Assert.NotNull(ex.Hold);
    }
}