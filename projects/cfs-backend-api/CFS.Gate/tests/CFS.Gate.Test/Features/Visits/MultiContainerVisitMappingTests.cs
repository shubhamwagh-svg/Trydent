using CFS.Gate.Api.Endpoints.Visits;
using CFS.Gate.Application.Images.Dto;
using CFS.Gate.Application.Visits.Dto;
using CFS.Gate.Domain.Entities;
using CFS.Gate.Domain.Enums;
using CFS.Gate.Infrastructure.Repositories;
using Xunit;

namespace CFS.Gate.Test.Features.Visits;

public sealed class MultiContainerVisitMappingTests
{
    [Fact]
    public void MapContainers_TwinTwentyFootContainers_MapsBothContainersWithIso22G1AndAssociatedImages()
    {
        // Arrange: twin 20ft visit
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        var visit = Visit.Create(
            clientId,
            siteId,
            "VISIT-TWIN-01",
            "LSBU2078360",
            0.95m,
            "20",
            "MH12AB1234",
            0.96m,
            "Driver 1",
            "DRV-01",
            now);

        var c1 = visit.AddContainer("LSBU2078360", 0.95m, "20", "FRONT", now);
        var c2 = visit.AddContainer("SNRU6100604", 0.92m, "20", "REAR", now);

        var evt = visit.AddEvent(
            GateEventType.GateIn,
            "EVT-01",
            "GATE-CAM-01",
            now,
            Guid.NewGuid(),
            "LSBU2078360",
            0.95m,
            "20",
            "MH12AB1234",
            0.96m,
            now);

        var ec1 = evt.AddContainer("LSBU2078360", 0.95m, "20", "FRONT", now, isGatePassCreated: true);
        var ec2 = evt.AddContainer("SNRU6100604", 0.92m, "20", "REAR", now, isGatePassCreated: true);

        evt.AddImage(ec1, ImageType.Front, "CAM-01", now, "k1", "https://img/c1-front.jpg", "image/jpeg", 1000, 800, 600, new byte[32]);
        evt.AddImage(ec1, ImageType.Rear, "CAM-02", now, "k2", "https://img/c1-rear.jpg", "image/jpeg", 1000, 800, 600, new byte[32]);
        evt.AddImage(ec2, ImageType.Front, "CAM-03", now, "k3", "https://img/c2-front.jpg", "image/jpeg", 1000, 800, 600, new byte[32]);

        // Act
        var result = VisitRepository.MapContainers(visit);

        // Assert
        Assert.Equal(2, result.Count);

        var first = result[0];
        Assert.Equal(c1.Id, first.Id);
        Assert.Equal("LSBU2078360", first.ContainerNumber);
        Assert.Equal(0.95m, first.ContainerNumberConfidence);
        Assert.Equal("20", first.Size);
        Assert.Equal("FRONT", first.Position);
        Assert.Equal("22G1", first.IsoCode);
        Assert.Equal(2, first.Images.Count);
        Assert.Contains(first.Images, img => img.ImageUrl == "https://img/c1-front.jpg");
        Assert.Contains(first.Images, img => img.ImageUrl == "https://img/c1-rear.jpg");

        var second = result[1];
        Assert.Equal(c2.Id, second.Id);
        Assert.Equal("SNRU6100604", second.ContainerNumber);
        Assert.Equal(0.92m, second.ContainerNumberConfidence);
        Assert.Equal("20", second.Size);
        Assert.Equal("REAR", second.Position);
        Assert.Equal("22G1", second.IsoCode);
        Assert.Single(second.Images);
        Assert.Equal("https://img/c2-front.jpg", second.Images[0].ImageUrl);
    }

    [Fact]
    public void MapContainers_LegacyVisitWithoutContainers_FallsBackToVisitContainerNumberWithIsoAndAllImages()
    {
        // Arrange: legacy single container visit (visit.Containers is empty)
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        var visit = Visit.Create(
            clientId,
            siteId,
            "VISIT-LEGACY-01",
            "MSCU9988776",
            0.98m,
            "40",
            "MH12AB1234",
            0.96m,
            "Driver 2",
            "DRV-02",
            now);

        var evt = visit.AddEvent(
            GateEventType.GateIn,
            "EVT-LEG-01",
            "GATE-CAM-01",
            now,
            Guid.NewGuid(),
            "MSCU9988776",
            0.98m,
            "40",
            "MH12AB1234",
            0.96m,
            now);

        var ec = evt.AddContainer("MSCU9988776", 0.98m, "40", "SINGLE", now, isGatePassCreated: true);
        evt.AddImage(ec, ImageType.Front, "CAM-01", now, "k1", "https://img/legacy-front.jpg", "image/jpeg", 1000, 800, 600, new byte[32]);

        // Act
        var result = VisitRepository.MapContainers(visit);

        // Assert
        Assert.Single(result);
        var container = result[0];
        Assert.Equal(visit.Id, container.Id);
        Assert.Equal("MSCU9988776", container.ContainerNumber);
        Assert.Equal(0.98m, container.ContainerNumberConfidence);
        Assert.Equal("40", container.Size);
        Assert.Equal("SINGLE", container.Position);
        Assert.Equal("45G1", container.IsoCode);
        Assert.Single(container.Images);
        Assert.Equal("https://img/legacy-front.jpg", container.Images[0].ImageUrl);
    }

    [Fact]
    public void MapContainers_SingleContainerWithUnassignedImages_FallsBackToAllImages()
    {
        // Arrange: 1 container in visit.Containers, but image container ID does not match
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        var visit = Visit.Create(
            clientId,
            siteId,
            "VISIT-SINGLE-01",
            "CONT1234567",
            0.99m,
            "45",
            "MH12AB1234",
            0.96m,
            null,
            null,
            now);

        visit.AddContainer("CONT1234567", 0.99m, "45", "SINGLE", now);

        var evt = visit.AddEvent(
            GateEventType.GateIn,
            "EVT-01",
            "GATE-01",
            now,
            null,
            "CONT1234567",
            0.99m,
            "45",
            "MH12AB1234",
            null,
            now);

        // Event container with a different name or unlinked
        var ecOther = evt.AddContainer("OTHER9999999", 0.9m, "45", "SINGLE", now, true);
        evt.AddImage(ecOther, ImageType.Front, "CAM-01", now, "k1", "https://img/single-fallback.jpg", "image/jpeg", 500, 400, 300, new byte[32]);

        // Act
        var result = VisitRepository.MapContainers(visit);

        // Assert: because visit.Containers has length 1, it safely falls back to all images
        Assert.Single(result);
        Assert.Equal("CONT1234567", result[0].ContainerNumber);
        Assert.Equal("45G1", result[0].IsoCode);
        Assert.Single(result[0].Images);
        Assert.Equal("https://img/single-fallback.jpg", result[0].Images[0].ImageUrl);
    }

    [Fact]
    public void MapContainers_VisitWithoutAnyContainerNumber_ReturnsEmpty()
    {
        var visit = (Visit)Activator.CreateInstance(typeof(Visit), nonPublic: true)!;

        var result = VisitRepository.MapContainers(visit);

        Assert.Empty(result);
    }

    [Theory]
    [InlineData("20", "22G1")]
    [InlineData("20FT", "22G1")]
    [InlineData("20ft standard", "22G1")]
    [InlineData("40", "45G1")]
    [InlineData("40HC", "45G1")]
    [InlineData("45", "45G1")]
    [InlineData("45FT", "45G1")]
    [InlineData("UNKNOWN", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void ComputeIsoCode_ReturnsExpectedIsoCode(string? size, string? expectedIso)
    {
        var actual = VisitRepository.ComputeIsoCode(size);
        Assert.Equal(expectedIso, actual);
    }

    [Fact]
    public void VisitDetailsDto_And_GetVisitResponse_PreserveMultipleContainers()
    {
        var visitId = Guid.NewGuid();
        var c1Id = Guid.NewGuid();
        var c2Id = Guid.NewGuid();
        var img1Id = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        var images1 = new List<ImageSummaryDto>
        {
            new(img1Id, "FRONT", "CAM-01", now, "https://img/1.jpg", 100, 200, 300)
        };

        var containers = new List<VisitContainerDetailDto>
        {
            new(c1Id, "LSBU2078360", 0.95m, "20", "FRONT", "22G1", images1),
            new(c2Id, "SNRU6100604", 0.92m, "20", "REAR", "22G1", [])
        };

        var dto = new VisitDetailsDto(
            visitId,
            "VISIT-100",
            "LSBU2078360",
            0.95m,
            "20",
            "MH12AB1234",
            0.90m,
            "Driver A",
            "DRV-01",
            "IN_YARD",
            now,
            null,
            now,
            now,
            [],
            containers);

        Assert.Equal(2, dto.Containers.Count);
        Assert.Equal("LSBU2078360", dto.Containers[0].ContainerNumber);
        Assert.Equal("SNRU6100604", dto.Containers[1].ContainerNumber);

        // Backward compatibility constructor test
        var legacyDto = new VisitDetailsDto(
            visitId,
            "VISIT-LEGACY",
            "TGHU1111111",
            0.91m,
            "40",
            "MH12AB1234",
            null,
            null,
            null,
            "IN_YARD",
            now,
            null,
            now,
            now,
            []);

        Assert.Empty(legacyDto.Containers);
        Assert.Equal("TGHU1111111", legacyDto.ContainerNumber);

        // API Endpoint response mapping test
        var response = new GetVisitResponse(
            dto.Id,
            dto.VisitId,
            dto.ContainerNumber,
            dto.ContainerConfidence,
            dto.ContainerSize,
            dto.TruckNumber,
            dto.TruckConfidence,
            dto.DriverName,
            dto.DriverId,
            dto.Status,
            dto.ArrivedAt,
            dto.DepartedAt,
            dto.CreatedAt,
            dto.UpdatedAt,
            [],
            dto.Containers.Select(c => new GetVisitContainerDto(
                c.Id,
                c.ContainerNumber,
                c.ContainerNumberConfidence,
                c.Size,
                c.Position,
                c.IsoCode,
                c.Images.Select(i => new GetVisitImageDto(
                    i.Id,
                    i.ImageType,
                    i.CameraId,
                    i.CapturedAt,
                    i.ImageUrl,
                    i.SizeBytes,
                    i.Width,
                    i.Height)).ToArray())).ToArray());

        Assert.Equal(2, response.Containers.Count);
        Assert.Equal("LSBU2078360", response.Containers[0].ContainerNumber);
        Assert.Equal("FRONT", response.Containers[0].Position);
        Assert.Equal("22G1", response.Containers[0].IsoCode);
        Assert.Single(response.Containers[0].Images);
        Assert.Equal("https://img/1.jpg", response.Containers[0].Images[0].ImageUrl);

        Assert.Equal("SNRU6100604", response.Containers[1].ContainerNumber);
        Assert.Equal("REAR", response.Containers[1].Position);
        Assert.Equal("22G1", response.Containers[1].IsoCode);
        Assert.Empty(response.Containers[1].Images);
    }

    [Fact]
    public void VisitListItemDto_And_SearchVisitItemDto_PreserveMultipleContainers()
    {
        var c1Id = Guid.NewGuid();
        var c2Id = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        var containers = new List<VisitContainerDetailDto>
        {
            new(c1Id, "LSBU2078360", 0.95m, "20", "FRONT", "22G1", []),
            new(c2Id, "SNRU6100604", 0.92m, "20", "REAR", "22G1", [])
        };

        var listItem = new VisitListItemDto(
            "VISIT-200",
            "LSBU2078360",
            0.95m,
            "20",
            "MH12AB1234",
            0.90m,
            "Driver B",
            "DRV-02",
            "DEPARTED",
            now,
            [],
            containers);

        Assert.Equal(2, listItem.Containers.Count);

        var searchItem = new SearchVisitItemDto(
            listItem.VisitId,
            listItem.ContainerNumber,
            listItem.ContainerConfidence,
            listItem.ContainerSize,
            listItem.TruckNumber,
            listItem.TruckConfidence,
            listItem.DriverName,
            listItem.DriverId,
            listItem.Status,
            listItem.CreatedAt,
            [],
            listItem.Containers.Select(c => new GetVisitContainerDto(
                c.Id,
                c.ContainerNumber,
                c.ContainerNumberConfidence,
                c.Size,
                c.Position,
                c.IsoCode,
                [])).ToArray());

        Assert.Equal(2, searchItem.Containers.Count);
        Assert.Equal("LSBU2078360", searchItem.Containers[0].ContainerNumber);
        Assert.Equal("SNRU6100604", searchItem.Containers[1].ContainerNumber);
        Assert.Equal("22G1", searchItem.Containers[0].IsoCode);
        Assert.Equal("22G1", searchItem.Containers[1].IsoCode);
    }
}
