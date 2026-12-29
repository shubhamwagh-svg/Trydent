using CFS.Integration.Application.GatePass.Command;
using CFS.Integration.Application.GatePass.Dto;

namespace CFS.Integration.Test.GatePass;

public sealed class GatePassItemValidatorTests
{
    private readonly GatePassItemValidator _validator = new();

    [Fact]
    public void Valid_contract_is_accepted()
    {
        var item = new GatePassItem(
            "Sarveshwar-CFS", "Prosper-SYMS", "GP-1", "MSCU1234567",
            "20", "LOADED", "IMPORT", "GATE_IN", "GATEPASS_CREATED",
            "DC", "IMPORT", "STANDARD");

        Assert.True(_validator.Validate(item).IsValid);
    }

    [Fact]
    public void Valid_contract_with_null_extended_attributes_is_accepted()
    {
        var item = new GatePassItem(
            "Sarveshwar-CFS", "Prosper-SYMS", "GP-1", "MSCU1234567",
            "20", "LOADED", "IMPORT", "GATE_IN", "GATEPASS_CREATED",
            null, null, null);

        Assert.True(_validator.Validate(item).IsValid);
    }

    [Fact]
    public void Exceeding_max_lengths_is_rejected()
    {
        var item = new GatePassItem(
            "Sarveshwar-CFS", "Prosper-SYMS", "GP-1", "MSCU1234567",
            "20", "LOADED", "IMPORT", "GATE_IN", "GATEPASS_CREATED",
            new string('A', 21), "IMPORT", "STANDARD");

        Assert.False(_validator.Validate(item).IsValid);
    }

    [Theory]
    [InlineData("10")]
    [InlineData("30")]
    public void Invalid_container_size_is_rejected(string size)
    {
        var item = new GatePassItem(
            "Sarveshwar-CFS", "Prosper-SYMS", "GP-1", "MSCU1234567",
            size, "LOADED", "IMPORT", "GATE_IN", "GATEPASS_CREATED");

        Assert.False(_validator.Validate(item).IsValid);
    }
}
