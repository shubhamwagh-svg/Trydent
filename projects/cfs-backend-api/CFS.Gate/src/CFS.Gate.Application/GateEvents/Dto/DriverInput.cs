namespace CFS.Gate.Application.GateEvents.Dto;
public sealed record DriverInput(
    string? DriverName,
    string? DriverId,
    string? DriverMobile = null,
    string? Transporter = null);
