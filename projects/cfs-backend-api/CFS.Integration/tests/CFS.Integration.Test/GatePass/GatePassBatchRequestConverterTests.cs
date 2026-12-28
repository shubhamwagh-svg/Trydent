using System.Text.Json;
using CFS.Integration.Api.Endpoints.GatePass;

namespace CFS.Integration.Test.GatePass;

public sealed class GatePassBatchRequestConverterTests
{
    private readonly JsonSerializerOptions _options = new()
    {
        PropertyNameCaseInsensitive = true
    };

    [Fact]
    public void Deserializes_Single_Object_Into_Batch_Request_With_One_Item()
    {
        var json = """
        {
            "sendor": "Sarveshwar-CFS",
            "receiver": "Prosper-SYMS",
            "gatePassNumber": "GP-SINGLE-01",
            "containerNumber": "MSCU1234567",
            "containerSize": "20",
            "cargoStatus": "LOADED",
            "cycleType": "IMPORT",
            "gateType": "GATE_IN",
            "gatePassStatus": "GATEPASS_CREATED",
            "containerType": "DC",
            "movementCategory": "IMPORT",
            "specialHandling": "STANDARD"
        }
        """;

        var result = JsonSerializer.Deserialize<GatePassBatchRequest>(json, _options);

        Assert.NotNull(result);
        var item = Assert.Single(result);
        Assert.Equal("Sarveshwar-CFS", item.Sendor);
        Assert.Equal("Prosper-SYMS", item.Receiver);
        Assert.Equal("GP-SINGLE-01", item.GatePassNumber);
        Assert.Equal("MSCU1234567", item.ContainerNumber);
        Assert.Equal("20", item.ContainerSize);
        Assert.Equal("LOADED", item.CargoStatus);
        Assert.Equal("IMPORT", item.CycleType);
        Assert.Equal("GATE_IN", item.GateType);
        Assert.Equal("GATEPASS_CREATED", item.GatePassStatus);
        Assert.Equal("DC", item.ContainerType);
        Assert.Equal("IMPORT", item.MovementCategory);
        Assert.Equal("STANDARD", item.SpecialHandling);
    }

    [Fact]
    public void Deserializes_Array_Of_Objects_Into_Batch_Request()
    {
        var json = """
        [
            {
                "sendor": "Sarveshwar-CFS",
                "receiver": "Prosper-SYMS",
                "gatePassNumber": "GP-BATCH-01",
                "containerNumber": "MSCU1111111",
                "containerSize": "20",
                "cargoStatus": "LOADED",
                "cycleType": "IMPORT",
                "gateType": "GATE_IN",
                "gatePassStatus": "GATEPASS_CREATED"
            },
            {
                "sendor": "Sarveshwar-CFS",
                "receiver": "Prosper-SYMS",
                "gatePassNumber": "GP-BATCH-02",
                "containerNumber": "MSCU2222222",
                "containerSize": "40",
                "cargoStatus": "EMPTY",
                "cycleType": "EXPORT",
                "gateType": "GATE_OUT",
                "gatePassStatus": "GATEPASS_UPDATED"
            }
        ]
        """;

        var result = JsonSerializer.Deserialize<GatePassBatchRequest>(json, _options);

        Assert.NotNull(result);
        Assert.Equal(2, result.Count);
        Assert.Equal("GP-BATCH-01", result[0].GatePassNumber);
        Assert.Equal("GP-BATCH-02", result[1].GatePassNumber);
    }

    [Fact]
    public void Deserializes_Empty_Array_Into_Empty_Batch_Request()
    {
        var json = "[]";

        var result = JsonSerializer.Deserialize<GatePassBatchRequest>(json, _options);

        Assert.NotNull(result);
        Assert.Empty(result);
    }

    [Fact]
    public void Deserializes_Null_As_Null()
    {
        var json = "null";

        var result = JsonSerializer.Deserialize<GatePassBatchRequest>(json, _options);

        Assert.Null(result);
    }

    [Fact]
    public void Throws_JsonException_When_Encountering_Primitive_Value()
    {
        var json = "\"invalid-string\"";

        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<GatePassBatchRequest>(json, _options));
    }

    [Fact]
    public void Serializes_Batch_Request_As_Json_Array()
    {
        var batch = new GatePassBatchRequest
        {
            new GatePassItemRequest
            {
                Sendor = "Sarveshwar-CFS",
                Receiver = "Prosper-SYMS",
                GatePassNumber = "GP-SERIALIZE-01",
                ContainerNumber = "MSCU1234567",
                ContainerSize = "20",
                CargoStatus = "LOADED",
                CycleType = "IMPORT",
                GateType = "GATE_IN",
                GatePassStatus = "GATEPASS_CREATED"
            }
        };

        var json = JsonSerializer.Serialize(batch, _options);

        Assert.StartsWith("[", json);
        Assert.EndsWith("]", json);
        Assert.Contains("GP-SERIALIZE-01", json);
    }
}
