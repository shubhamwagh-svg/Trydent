using CFS.Gate.Application.Abstractions.Images;
using CFS.Gate.Application.Abstractions.Persistence;
using CFS.Gate.Application.Abstractions.Security;
using CFS.Gate.Application.Common.Exceptions;
using CFS.Gate.Application.Common.Models;
using CFS.Gate.Application.Common.Security;
using CFS.Gate.Application.GateEvents.Command;
using CFS.Gate.Application.GateEvents.Dto;
using CFS.Gate.Application.Images.Dto;
using CFS.Gate.Application.Reports.Dto;
using CFS.Gate.Application.Visits.Dto;
using CFS.Gate.Domain.Entities;
using CFS.Gate.Domain.Enums;
using Xunit;

namespace CFS.Gate.Test.Features.GateEvents;

public sealed class AttachGateEventImagesTests
{
    private readonly Guid _clientId = Guid.NewGuid();
    private readonly Guid _siteId = Guid.NewGuid();
    private readonly Guid _userId = Guid.NewGuid();

    [Fact]
    public void CreateGateEventValidator_AllowsZeroImages()
    {
        var validator = new CreateGateEventValidator();
        var command = new CreateGateEventCommand(
            VisitId: "VISIT-001",
            EventType: "GATE_IN",
            DeviceId: "DEV-01",
            CapturedAt: DateTimeOffset.UtcNow,
            Containers: [new ContainerInput("MSCU1234567", 0.95m, "40", "A", [])],
            Truck: new TruckInput("MH12AB1234"),
            Driver: null);

        var result = validator.Validate(command);

        Assert.True(result.IsValid, string.Join("; ", result.Errors.Select(e => e.ErrorMessage)));
    }

    [Fact]
    public void AttachGateEventImagesValidator_RequiresEventIdAndImages()
    {
        var validator = new AttachGateEventImagesValidator();

        // Missing EventId
        var invalidCommand1 = new AttachGateEventImagesCommand(Guid.Empty, [
            new ContainerImagesInput("MSCU1234567", [
                new ImageInput("FRONT", "CAM-01", DateTimeOffset.UtcNow, "dGVzdA==")
            ])
        ]);
        Assert.False(validator.Validate(invalidCommand1).IsValid);

        // Missing Containers
        var invalidCommand2 = new AttachGateEventImagesCommand(Guid.NewGuid(), []);
        Assert.False(validator.Validate(invalidCommand2).IsValid);

        // Container with 0 images
        var invalidCommand3 = new AttachGateEventImagesCommand(Guid.NewGuid(), [
            new ContainerImagesInput("MSCU1234567", [])
        ]);
        Assert.False(validator.Validate(invalidCommand3).IsValid);

        // Valid
        var validCommand = new AttachGateEventImagesCommand(Guid.NewGuid(), [
            new ContainerImagesInput("MSCU1234567", [
                new ImageInput("FRONT", "CAM-01", DateTimeOffset.UtcNow, "dGVzdA==")
            ])
        ]);
        Assert.True(validator.Validate(validCommand).IsValid);
    }

    [Fact]
    public async Task Handle_WhenEventExists_AttachesImagesAndSaves()
    {
        var visitRepo = new FakeVisitRepo();
        var uow = new FakeUnitOfWork();
        var storage = new FakeImageStorage();
        var context = new FakeContextAccessor(_clientId, _siteId, _userId);

        var now = DateTimeOffset.UtcNow;
        var visit = Visit.Create(_clientId, _siteId, "VISIT-001", "MSCU1234567", 0.95m, "40", "MH12AB1234", null, null, null, now);
        visit.AddContainer("MSCU1234567", 0.95m, "40", "A", now);
        var gateEvent = visit.AddEvent(GateEventType.GateIn, "SRC-01", "DEV-01", now, _userId, "MSCU1234567", 0.95m, "40", "MH12AB1234", null, now);
        gateEvent.AddContainer("MSCU1234567", 0.95m, "40", "A", now, true);
        visitRepo.Add(visit);

        var handler = new AttachGateEventImagesHandler(visitRepo, uow, storage, context);
        var command = new AttachGateEventImagesCommand(gateEvent.Id, [
            new ContainerImagesInput("MSCU1234567", [
                new ImageInput("FRONT", "CAM-01", now, "dGVzdA=="),
                new ImageInput("REAR", "CAM-02", now, "dGVzdA==")
            ])
        ]);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Equal(gateEvent.Id, result.EventId);
        Assert.Equal("VISIT-001", result.VisitId);
        Assert.Equal(2, result.UploadedImagesCount);
        Assert.Equal(2, result.Images.Count);
        Assert.True(uow.Saved);
    }

    [Fact]
    public async Task Handle_WhenImageAlreadyExists_OverwritesWithoutDuplicate()
    {
        var visitRepo = new FakeVisitRepo();
        var uow = new FakeUnitOfWork();
        var storage = new FakeImageStorage();
        var context = new FakeContextAccessor(_clientId, _siteId, _userId);

        var now = DateTimeOffset.UtcNow;
        var visit = Visit.Create(_clientId, _siteId, "VISIT-001", "MSCU1234567", 0.95m, "40", "MH12AB1234", null, null, null, now);
        visit.AddContainer("MSCU1234567", 0.95m, "40", "A", now);
        var gateEvent = visit.AddEvent(GateEventType.GateIn, "SRC-01", "DEV-01", now, _userId, "MSCU1234567", 0.95m, "40", "MH12AB1234", null, now);
        var container = gateEvent.AddContainer("MSCU1234567", 0.95m, "40", "A", now, true);
        gateEvent.AddImage(container, ImageType.Front, "CAM-01", now, "key-1", "https://img/1.jpg", "image/jpeg", 100, 100, 100, new byte[32]);
        visitRepo.Add(visit);

        var handler = new AttachGateEventImagesHandler(visitRepo, uow, storage, context);
        var command = new AttachGateEventImagesCommand(gateEvent.Id, [
            new ContainerImagesInput("MSCU1234567", [
                new ImageInput("FRONT", "CAM-01", now, "dGVzdA==") // same camera: should overwrite
            ])
        ]);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Equal(1, result.UploadedImagesCount);
        Assert.Single(result.Images);
        Assert.Equal("https://storage.local/img.jpg", result.Images[0].ImageUrl);
        Assert.Equal(800, result.Images[0].Width);
        Assert.True(uow.Saved);
        Assert.Contains("key-1", storage.DeletedKeys);
    }

    [Fact]
    public async Task Handle_WhenOverwritingWithIdenticalStorageKey_DoesNotDeleteNewlyUploadedBlob()
    {
        var visitRepo = new FakeVisitRepo();
        var uow = new FakeUnitOfWork();
        var storage = new FakeImageStorage();
        var context = new FakeContextAccessor(_clientId, _siteId, _userId);

        var now = DateTimeOffset.UtcNow;
        var visit = Visit.Create(_clientId, _siteId, "VISIT-001", "MSCU1234567", 0.95m, "40", "MH12AB1234", null, null, null, now);
        visit.AddContainer("MSCU1234567", 0.95m, "40", "A", now);
        var gateEvent = visit.AddEvent(GateEventType.GateIn, "SRC-01", "DEV-01", now, _userId, "MSCU1234567", 0.95m, "40", "MH12AB1234", null, now);
        var container = gateEvent.AddContainer("MSCU1234567", 0.95m, "40", "A", now, true);
        gateEvent.AddImage(container, ImageType.Front, "CAM-01", now, "test-key", "https://img/1.jpg", "image/jpeg", 100, 100, 100, new byte[32]);
        visitRepo.Add(visit);

        var handler = new AttachGateEventImagesHandler(visitRepo, uow, storage, context);
        var command = new AttachGateEventImagesCommand(gateEvent.Id, [
            new ContainerImagesInput("MSCU1234567", [
                new ImageInput("FRONT", "CAM-01", now, "dGVzdA==")
            ])
        ]);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Equal(1, result.UploadedImagesCount);
        Assert.Single(result.Images);
        Assert.True(uow.Saved);
        Assert.DoesNotContain("test-key", storage.DeletedKeys);
        Assert.Empty(storage.DeletedKeys);
    }

    [Fact]
    public async Task Handle_WhenExceptionOccursWhileOverwriting_DoesNotDeletePreExistingBlob()
    {
        var visitRepo = new FakeVisitRepo();
        var uow = new ThrowingUnitOfWork();
        var storage = new FakeImageStorage();
        var context = new FakeContextAccessor(_clientId, _siteId, _userId);

        var now = DateTimeOffset.UtcNow;
        var visit = Visit.Create(_clientId, _siteId, "VISIT-001", "MSCU1234567", 0.95m, "40", "MH12AB1234", null, null, null, now);
        visit.AddContainer("MSCU1234567", 0.95m, "40", "A", now);
        var gateEvent = visit.AddEvent(GateEventType.GateIn, "SRC-01", "DEV-01", now, _userId, "MSCU1234567", 0.95m, "40", "MH12AB1234", null, now);
        var container = gateEvent.AddContainer("MSCU1234567", 0.95m, "40", "A", now, true);
        gateEvent.AddImage(container, ImageType.Front, "CAM-01", now, "pre-existing-key", "https://img/1.jpg", "image/jpeg", 100, 100, 100, new byte[32]);
        visitRepo.Add(visit);

        var handler = new AttachGateEventImagesHandler(visitRepo, uow, storage, context);
        var command = new AttachGateEventImagesCommand(gateEvent.Id, [
            new ContainerImagesInput("MSCU1234567", [
                new ImageInput("FRONT", "CAM-01", now, "dGVzdA==")
            ])
        ]);

        await Assert.ThrowsAsync<InvalidOperationException>(() => handler.Handle(command, CancellationToken.None));

        Assert.DoesNotContain("pre-existing-key", storage.DeletedKeys);
        Assert.Empty(storage.DeletedKeys);
    }

    [Fact]
    public async Task Handle_WhenEventNotFound_ThrowsNotFoundException()
    {
        var visitRepo = new FakeVisitRepo();
        var uow = new FakeUnitOfWork();
        var storage = new FakeImageStorage();
        var context = new FakeContextAccessor(_clientId, _siteId, _userId);

        var handler = new AttachGateEventImagesHandler(visitRepo, uow, storage, context);
        var command = new AttachGateEventImagesCommand(Guid.NewGuid(), [
            new ContainerImagesInput("MSCU1234567", [
                new ImageInput("FRONT", "CAM-01", DateTimeOffset.UtcNow, "dGVzdA==")
            ])
        ]);

        await Assert.ThrowsAsync<NotFoundException>(() => handler.Handle(command, CancellationToken.None));
    }

    [Fact]
    public async Task Handle_WhenPersistenceConflictOccursOnce_RetriesAndSucceeds()
    {
        var visitRepo = new FakeVisitRepo();
        var uow = new RetryableUnitOfWork(failAttempts: 1);
        var storage = new FakeImageStorage();
        var context = new FakeContextAccessor(_clientId, _siteId, _userId);

        var now = DateTimeOffset.UtcNow;
        var visit = Visit.Create(_clientId, _siteId, "VISIT-001", "MSCU1234567", 0.95m, "40", "MH12AB1234", null, null, null, now);
        visit.AddContainer("MSCU1234567", 0.95m, "40", "A", now);
        var gateEvent = visit.AddEvent(GateEventType.GateIn, "SRC-01", "DEV-01", now, _userId, "MSCU1234567", 0.95m, "40", "MH12AB1234", null, now);
        gateEvent.AddContainer("MSCU1234567", 0.95m, "40", "A", now, true);
        visitRepo.Add(visit);

        var handler = new AttachGateEventImagesHandler(visitRepo, uow, storage, context);
        var command = new AttachGateEventImagesCommand(gateEvent.Id, [
            new ContainerImagesInput("MSCU1234567", [
                new ImageInput("FRONT", "CAM-01", now, "dGVzdA==")
            ])
        ]);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Equal(1, result.UploadedImagesCount);
        Assert.Single(result.Images);
        Assert.Equal(2, uow.CallCount); // Failed attempt 1, succeeded attempt 2
        Assert.True(uow.ClearTrackingCount >= 2); // Initial clear + retry clear
    }

    [Fact]
    public async Task Handle_WhenPersistenceConflictPersistsAcrossAllAttempts_ThrowsConflictException()
    {
        var visitRepo = new FakeVisitRepo();
        var uow = new RetryableUnitOfWork(failAttempts: 5);
        var storage = new FakeImageStorage();
        var context = new FakeContextAccessor(_clientId, _siteId, _userId);

        var now = DateTimeOffset.UtcNow;
        var visit = Visit.Create(_clientId, _siteId, "VISIT-001", "MSCU1234567", 0.95m, "40", "MH12AB1234", null, null, null, now);
        visit.AddContainer("MSCU1234567", 0.95m, "40", "A", now);
        var gateEvent = visit.AddEvent(GateEventType.GateIn, "SRC-01", "DEV-01", now, _userId, "MSCU1234567", 0.95m, "40", "MH12AB1234", null, now);
        gateEvent.AddContainer("MSCU1234567", 0.95m, "40", "A", now, true);
        visitRepo.Add(visit);

        var handler = new AttachGateEventImagesHandler(visitRepo, uow, storage, context);
        var command = new AttachGateEventImagesCommand(gateEvent.Id, [
            new ContainerImagesInput("MSCU1234567", [
                new ImageInput("FRONT", "CAM-01", now, "dGVzdA==")
            ])
        ]);

        var ex = await Assert.ThrowsAsync<ConflictException>(() => handler.Handle(command, CancellationToken.None));
        Assert.Contains("concurrent Gate event update conflicted", ex.Message);
        Assert.Equal(3, uow.CallCount); // Exhausted all 3 attempts
    }

    [Fact]
    public async Task Handle_WithMultipleImages_UploadsAllImagesInParallel()
    {
        var visitRepo = new FakeVisitRepo();
        var uow = new FakeUnitOfWork();
        var storage = new FakeImageStorage();
        var context = new FakeContextAccessor(_clientId, _siteId, _userId);

        var now = DateTimeOffset.UtcNow;
        var visit = Visit.Create(_clientId, _siteId, "VISIT-001", "MSCU1234567", 0.95m, "40", "MH12AB1234", null, null, null, now);
        visit.AddContainer("MSCU1234567", 0.95m, "40", "A", now);
        var gateEvent = visit.AddEvent(GateEventType.GateIn, "SRC-01", "DEV-01", now, _userId, "MSCU1234567", 0.95m, "40", "MH12AB1234", null, now);
        gateEvent.AddContainer("MSCU1234567", 0.95m, "40", "A", now, true);
        visitRepo.Add(visit);

        var handler = new AttachGateEventImagesHandler(visitRepo, uow, storage, context);
        var command = new AttachGateEventImagesCommand(gateEvent.Id, [
            new ContainerImagesInput("MSCU1234567", [
                new ImageInput("FRONT", "CAM-01", now, "dGVzdA=="),
                new ImageInput("REAR", "CAM-02", now, "dGVzdA=="),
                new ImageInput("OVERVIEW", "CAM-03", now, "dGVzdA==")
            ])
        ]);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Equal(3, result.UploadedImagesCount);
        Assert.Equal(3, result.Images.Count);
        Assert.True(uow.Saved);
    }

    [Fact]
    public async Task Handle_WhenNewImagesAddedWithDistinctCameraAndType_InsertsAllCleanly()
    {
        var visitRepo = new FakeVisitRepo();
        var uow = new FakeUnitOfWork();
        var storage = new FakeImageStorage();
        var context = new FakeContextAccessor(_clientId, _siteId, _userId);

        var now = DateTimeOffset.UtcNow;
        var visit = Visit.Create(_clientId, _siteId, "VISIT-001", "MSCU1234567", 0.95m, "40", "MH12AB1234", null, null, null, now);
        visit.AddContainer("MSCU1234567", 0.95m, "40", "A", now);
        var gateEvent = visit.AddEvent(GateEventType.GateIn, "SRC-01", "DEV-01", now, _userId, "MSCU1234567", 0.95m, "40", "MH12AB1234", null, now);
        var container = gateEvent.AddContainer("MSCU1234567", 0.95m, "40", "A", now, true);

        // Pre-existing image from POST: CAM-01, FRONT
        gateEvent.AddImage(container, ImageType.Front, "CAM-01", now, "key-front", "https://img/front.jpg", "image/jpeg", 100, 100, 100, new byte[32]);
        visitRepo.Add(visit);

        var handler = new AttachGateEventImagesHandler(visitRepo, uow, storage, context);

        // PUT request sends 2 new images with different camera and different imageType: CAM-02/REAR and CAM-03/LEFT
        var command = new AttachGateEventImagesCommand(gateEvent.Id, [
            new ContainerImagesInput("MSCU1234567", [
                new ImageInput("REAR", "CAM-02", now, "dGVzdA=="),
                new ImageInput("LEFT", "CAM-03", now, "dGVzdA==")
            ])
        ]);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Equal(2, result.UploadedImagesCount);
        Assert.Equal(3, result.Images.Count); // Total: 1 pre-existing + 2 newly added
        Assert.Contains(result.Images, i => i.ImageType == "FRONT" && i.CameraId == "CAM-01");
        Assert.Contains(result.Images, i => i.ImageType == "REAR" && i.CameraId == "CAM-02");
        Assert.Contains(result.Images, i => i.ImageType == "LEFT" && i.CameraId == "CAM-03");
        Assert.True(uow.Saved);
    }

    [Fact]
    public async Task Handle_PostWith1Image_ThenPutWith2NewImages_AttachesAllImagesProperly()
    {
        var visitRepo = new FakeVisitRepo();
        var uow = new FakeUnitOfWork();
        var storage = new MultiCameraFakeImageStorage();
        var context = new FakeContextAccessor(_clientId, _siteId, _userId);

        var now = DateTimeOffset.UtcNow;
        var visit = Visit.Create(_clientId, _siteId, "VISIT-001", "ABCD9988776", 0.97m, "40", "MH12AB1234", null, null, null, now);
        visit.AddContainer("ABCD9988776", 0.97m, "40", "SINGLE", now);
        var gateEvent = visit.AddEvent(GateEventType.GateOut, "SRC-01", "DEV-01", now, _userId, "ABCD9988776", 0.97m, "40", "MH12AB1234", null, now);
        var container = gateEvent.AddContainer("ABCD9988776", 0.97m, "40", "SINGLE", now, true);

        // 1. Initial state from POST endpoint: 1 image (FRONT from gate-out-cam-1)
        gateEvent.AddImage(container, ImageType.Front, "gate-out-cam-1", now, "key-front-1", "https://img/front-1.jpg", "image/jpeg", 100, 100, 100, new byte[32]);
        visitRepo.Add(visit);

        var handler = new AttachGateEventImagesHandler(visitRepo, uow, storage, context);

        // 2. PUT endpoint: Send 2 new images (REAR from gate-out-cam-2, and FRONT from gate-out-cam-3)
        // Notice: FRONT is the same ImageType as POST, but from a different camera (gate-out-cam-3).
        var putCommand = new AttachGateEventImagesCommand(gateEvent.Id, [
            new ContainerImagesInput("ABCD9988776", [
                new ImageInput("REAR", "gate-out-cam-2", now, "dGVzdA=="),
                new ImageInput("FRONT", "gate-out-cam-3", now, "dGVzdA==")
            ])
        ]);

        var putResult = await handler.Handle(putCommand, CancellationToken.None);

        // Verify: 2 images uploaded in PUT, total 3 images attached to container
        Assert.Equal(gateEvent.Id, putResult.EventId);
        Assert.Equal(2, putResult.UploadedImagesCount);
        Assert.Equal(3, putResult.Images.Count);

        Assert.Contains(putResult.Images, i => i.ImageType == "FRONT" && i.CameraId == "gate-out-cam-1");
        Assert.Contains(putResult.Images, i => i.ImageType == "REAR" && i.CameraId == "gate-out-cam-2");
        Assert.Contains(putResult.Images, i => i.ImageType == "FRONT" && i.CameraId == "gate-out-cam-3");

        // 3. PUT endpoint (Overwrite): Send updated REAR from gate-out-cam-2
        var overwriteCommand = new AttachGateEventImagesCommand(gateEvent.Id, [
            new ContainerImagesInput("ABCD9988776", [
                new ImageInput("REAR", "gate-out-cam-2", now, "bmV3LWRhdGE=")
            ])
        ]);

        var overwriteResult = await handler.Handle(overwriteCommand, CancellationToken.None);

        // Verify: Still 3 images total, gate-out-cam-2 updated in place
        Assert.Equal(3, overwriteResult.Images.Count);
        Assert.Contains(overwriteResult.Images, i => i.ImageType == "REAR" && i.CameraId == "gate-out-cam-2");
    }

    [Fact]
    public async Task Handle_SequentialRetriesOfPut_UpdatesExistingWithoutDuplicates()
    {
        var visitRepo = new FakeVisitRepo();
        var uow = new FakeUnitOfWork();
        var storage = new FakeImageStorage();
        var context = new FakeContextAccessor(_clientId, _siteId, _userId);

        var now = DateTimeOffset.UtcNow;
        var visit = Visit.Create(_clientId, _siteId, "VISIT-001", "MSCU1234567", 0.95m, "40", "MH12AB1234", null, null, null, now);
        visit.AddContainer("MSCU1234567", 0.95m, "40", "A", now);
        var gateEvent = visit.AddEvent(GateEventType.GateIn, "SRC-01", "DEV-01", now, _userId, "MSCU1234567", 0.95m, "40", "MH12AB1234", null, now);
        gateEvent.AddContainer("MSCU1234567", 0.95m, "40", "A", now, true);
        visitRepo.Add(visit);

        var handler = new AttachGateEventImagesHandler(visitRepo, uow, storage, context);

        var command = new AttachGateEventImagesCommand(gateEvent.Id, [
            new ContainerImagesInput("MSCU1234567", [
                new ImageInput("REAR", "CAM-02", now, "dGVzdA==")
            ])
        ]);

        // First PUT request
        var result1 = await handler.Handle(command, CancellationToken.None);
        Assert.Equal(1, result1.UploadedImagesCount);
        Assert.Single(result1.Images);

        // Sequential retry of the exact same PUT request
        var result2 = await handler.Handle(command, CancellationToken.None);
        Assert.Equal(1, result2.UploadedImagesCount);
        Assert.Single(result2.Images);
        Assert.Equal("REAR", result2.Images[0].ImageType);
        Assert.Equal("CAM-02", result2.Images[0].CameraId);
    }

    [Fact]
    public async Task Handle_WhenBothImageTypeAndCameraIdMatch_OverwritesExistingImage()
    {
        var visitRepo = new FakeVisitRepo();
        var uow = new FakeUnitOfWork();
        var storage = new FakeImageStorage();
        var context = new FakeContextAccessor(_clientId, _siteId, _userId);

        var now = DateTimeOffset.UtcNow;
        var visit = Visit.Create(_clientId, _siteId, "VISIT-001", "MSCU1234567", 0.95m, "40", "MH12AB1234", null, null, null, now);
        visit.AddContainer("MSCU1234567", 0.95m, "40", "A", now);
        var gateEvent = visit.AddEvent(GateEventType.GateIn, "SRC-01", "DEV-01", now, _userId, "MSCU1234567", 0.95m, "40", "MH12AB1234", null, now);
        var container = gateEvent.AddContainer("MSCU1234567", 0.95m, "40", "A", now, true);

        // Pre-existing image: gate-out-cam-2 with REAR
        gateEvent.AddImage(container, ImageType.Rear, "gate-out-cam-2", now, "old-key-rear", "https://img/old-rear.jpg", "image/jpeg", 100, 100, 100, new byte[32]);
        visitRepo.Add(visit);

        var handler = new AttachGateEventImagesHandler(visitRepo, uow, storage, context);

        // PUT request: Same ImageType (REAR) and same CameraId (gate-out-cam-2) -> should overwrite
        var command = new AttachGateEventImagesCommand(gateEvent.Id, [
            new ContainerImagesInput("MSCU1234567", [
                new ImageInput("REAR", "gate-out-cam-2", now, "dGVzdA==")
            ])
        ]);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Single(result.Images);
        Assert.Equal("REAR", result.Images[0].ImageType);
        Assert.Equal("gate-out-cam-2", result.Images[0].CameraId);
        Assert.Equal("https://storage.local/img.jpg", result.Images[0].ImageUrl);
        Assert.True(uow.Saved);
        Assert.Contains("old-key-rear", storage.DeletedKeys);
    }

    [Fact]
    public async Task Handle_WhenImageTypeAndCameraIdDoNotBothMatch_AddsImageSeparately()
    {
        var visitRepo = new FakeVisitRepo();
        var uow = new FakeUnitOfWork();
        var storage = new FakeImageStorage();
        var context = new FakeContextAccessor(_clientId, _siteId, _userId);

        var now = DateTimeOffset.UtcNow;
        var visit = Visit.Create(_clientId, _siteId, "VISIT-001", "MSCU1234567", 0.95m, "40", "MH12AB1234", null, null, null, now);
        visit.AddContainer("MSCU1234567", 0.95m, "40", "A", now);
        var gateEvent = visit.AddEvent(GateEventType.GateIn, "SRC-01", "DEV-01", now, _userId, "MSCU1234567", 0.95m, "40", "MH12AB1234", null, now);
        var container = gateEvent.AddContainer("MSCU1234567", 0.95m, "40", "A", now, true);

        // Pre-existing image from POST: gate-out-cam-1 with FRONT
        gateEvent.AddImage(container, ImageType.Front, "gate-out-cam-1", now, "key-front", "https://img/front.jpg", "image/jpeg", 100, 100, 100, new byte[32]);
        visitRepo.Add(visit);

        var handler = new AttachGateEventImagesHandler(visitRepo, uow, storage, context);

        // PUT request: gate-out-cam-2 with REAR (neither camera nor imageType match existing) -> add separately
        var command = new AttachGateEventImagesCommand(gateEvent.Id, [
            new ContainerImagesInput("MSCU1234567", [
                new ImageInput("REAR", "gate-out-cam-2", now, "dGVzdA==")
            ])
        ]);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Equal(2, result.Images.Count);
        Assert.Contains(result.Images, i => i.ImageType == "FRONT" && i.CameraId == "gate-out-cam-1");
        Assert.Contains(result.Images, i => i.ImageType == "REAR" && i.CameraId == "gate-out-cam-2");
        Assert.True(uow.Saved);
        Assert.Empty(storage.DeletedKeys); // No blobs deleted because it was added separately
    }

    [Fact]
    public async Task Handle_WhenDeterministicConstraintViolationOccurs_ThrowsDescriptiveConflictExceptionWithoutRetrying()
    {
        var visitRepo = new FakeVisitRepo();
        var uow = new DeterministicThrowingUnitOfWork();
        var storage = new FakeImageStorage();
        var context = new FakeContextAccessor(_clientId, _siteId, _userId);

        var now = DateTimeOffset.UtcNow;
        var visit = Visit.Create(_clientId, _siteId, "VISIT-001", "MSCU1234567", 0.95m, "40", "MH12AB1234", null, null, null, now);
        visit.AddContainer("MSCU1234567", 0.95m, "40", "A", now);
        var gateEvent = visit.AddEvent(GateEventType.GateIn, "SRC-01", "DEV-01", now, _userId, "MSCU1234567", 0.95m, "40", "MH12AB1234", null, now);
        gateEvent.AddContainer("MSCU1234567", 0.95m, "40", "A", now, true);
        visitRepo.Add(visit);

        var handler = new AttachGateEventImagesHandler(visitRepo, uow, storage, context);
        var command = new AttachGateEventImagesCommand(gateEvent.Id, [
            new ContainerImagesInput("MSCU1234567", [
                new ImageInput("FRONT", "CAM-01", now, "dGVzdA==")
            ])
        ]);

        var ex = await Assert.ThrowsAsync<ConflictException>(() => handler.Handle(command, CancellationToken.None));
        Assert.Contains("uq_container_camera", ex.Message);
        Assert.Equal(1, uow.CallCount); // Immediate failure without 3x retries
    }

    [Fact]
    public async Task Handle_PassesPutSourceTagToImageStorage()
    {
        var visitRepo = new FakeVisitRepo();
        var uow = new FakeUnitOfWork();
        var storage = new FakeImageStorage();
        var context = new FakeContextAccessor(_clientId, _siteId, _userId);

        var now = DateTimeOffset.UtcNow;
        var visit = Visit.Create(_clientId, _siteId, "VISIT-001", "MSCU1234567", 0.95m, "40", "MH12AB1234", null, null, null, now);
        visit.AddContainer("MSCU1234567", 0.95m, "40", "A", now);
        var gateEvent = visit.AddEvent(GateEventType.GateIn, "SRC-01", "DEV-01", now, _userId, "MSCU1234567", 0.95m, "40", "MH12AB1234", null, now);
        gateEvent.AddContainer("MSCU1234567", 0.95m, "40", "A", now, true);
        visitRepo.Add(visit);

        var handler = new AttachGateEventImagesHandler(visitRepo, uow, storage, context);
        var command = new AttachGateEventImagesCommand(gateEvent.Id, [
            new ContainerImagesInput("MSCU1234567", [
                new ImageInput("FRONT", "CAM-01", now, "dGVzdA==")
            ])
        ]);

        await handler.Handle(command, CancellationToken.None);

        Assert.Single(storage.UploadRequests);
        Assert.Equal("PUT", storage.UploadRequests[0].SourceTag);
    }

    [Fact]
    public async Task Handle_UpdatesContainerNumberConfidenceAndSize()
    {
        var visitRepo = new FakeVisitRepo();
        var uow = new FakeUnitOfWork();
        var storage = new FakeImageStorage();
        var context = new FakeContextAccessor(_clientId, _siteId, _userId);

        var now = DateTimeOffset.UtcNow;
        var visit = Visit.Create(_clientId, _siteId, "VISIT-001", "MSCU1234567", 0.80m, "20", "MH12AB1234", null, null, null, now);
        visit.AddContainer("MSCU1234567", 0.80m, "20", "A", now);
        var gateEvent = visit.AddEvent(GateEventType.GateIn, "SRC-01", "DEV-01", now, _userId, "MSCU1234567", 0.80m, "20", "MH12AB1234", null, now);
        var container = gateEvent.AddContainer("MSCU1234567", 0.80m, "20", "A", now, true);
        visitRepo.Add(visit);

        var handler = new AttachGateEventImagesHandler(visitRepo, uow, storage, context);
        var command = new AttachGateEventImagesCommand(gateEvent.Id, [
            new ContainerImagesInput(
                "MSCU1234567",
                [new ImageInput("FRONT", "CAM-01", now, "dGVzdA==")],
                ContainerNumberConfidence: 0.99m,
                Size: "40")
        ]);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Equal(gateEvent.Id, result.EventId);
        Assert.Equal(0.99m, container.DetectedContainerConfidence);
        Assert.Equal("40", container.DetectedContainerSize);
        Assert.Equal(0.99m, gateEvent.DetectedContainerConfidence);
        Assert.Equal("40", gateEvent.DetectedContainerSize);
        Assert.Equal(0.99m, visit.ContainerNumberConfidence);
        Assert.Equal("40", visit.ContainerSize);
        Assert.Equal(0.99m, visit.Containers[0].ContainerNumberConfidence);
        Assert.Equal("40", visit.Containers[0].ContainerSize);
        Assert.True(uow.Saved);
    }

    [Fact]
    public async Task Handle_CorrectsContainerNumber_AndPreservesRawOcrContainerNumber()
    {
        var visitRepo = new FakeVisitRepo();
        var uow = new FakeUnitOfWork();
        var storage = new FakeImageStorage();
        var context = new FakeContextAccessor(_clientId, _siteId, _userId);

        var now = DateTimeOffset.UtcNow;
        var visit = Visit.Create(_clientId, _siteId, "VISIT-001", "MSCU1234560", 0.70m, "20", "MH12AB1234", null, null, null, now);
        visit.AddContainer("MSCU1234560", 0.70m, "20", "A", now);
        var gateEvent = visit.AddEvent(GateEventType.GateIn, "SRC-01", "DEV-01", now, _userId, "MSCU1234560", 0.70m, "20", "MH12AB1234", null, now);
        var container = gateEvent.AddContainer("MSCU1234560", 0.70m, "20", "A", now, true);
        visitRepo.Add(visit);

        var handler = new AttachGateEventImagesHandler(visitRepo, uow, storage, context);
        var command = new AttachGateEventImagesCommand(gateEvent.Id, [
            new ContainerImagesInput(
                "MSCU1234567",
                [new ImageInput("FRONT", "CAM-01", now, "dGVzdA==")],
                ContainerNumberConfidence: 0.98m,
                Size: "40FT")
        ]);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Equal(gateEvent.Id, result.EventId);
        Assert.Equal("MSCU1234567", container.DetectedContainerNumber);
        Assert.Equal("MSCU1234560", container.RawOcrContainerNumber);
        Assert.Equal(0.98m, container.DetectedContainerConfidence);
        Assert.Equal("40FT", container.DetectedContainerSize);
        Assert.Equal("MSCU1234567", gateEvent.DetectedContainerNumber);
        Assert.Equal("MSCU1234560", gateEvent.RawOcrContainerNumber);
        Assert.Equal(0.98m, gateEvent.DetectedContainerConfidence);
        Assert.Equal("40FT", gateEvent.DetectedContainerSize);
        Assert.Equal("MSCU1234567", visit.ContainerNumber);
        Assert.Equal(0.98m, visit.ContainerNumberConfidence);
        Assert.Equal("40FT", visit.ContainerSize);
        Assert.Equal("MSCU1234567", visit.Containers[0].ContainerNumber);
        Assert.True(uow.Saved);
    }

    [Fact]
    public async Task Handle_MultiContainer_UpdatesMatchingContainerByPosition()
    {
        var visitRepo = new FakeVisitRepo();
        var uow = new FakeUnitOfWork();
        var storage = new FakeImageStorage();
        var context = new FakeContextAccessor(_clientId, _siteId, _userId);

        var now = DateTimeOffset.UtcNow;
        var visit = Visit.Create(_clientId, _siteId, "VISIT-001", "CONT1111111", 0.85m, "20", "MH12AB1234", null, null, null, now);
        visit.AddContainer("CONT1111111", 0.85m, "20", "A", now);
        visit.AddContainer("CONT2222222", 0.90m, "20", "B", now);
        var gateEvent = visit.AddEvent(GateEventType.GateIn, "SRC-01", "DEV-01", now, _userId, "CONT1111111", 0.85m, "20", "MH12AB1234", null, now);
        var containerA = gateEvent.AddContainer("CONT1111111", 0.85m, "20", "A", now, true);
        var containerB = gateEvent.AddContainer("CONT2222222", 0.90m, "20", "B", now, true);
        visitRepo.Add(visit);

        var handler = new AttachGateEventImagesHandler(visitRepo, uow, storage, context);
        var command = new AttachGateEventImagesCommand(gateEvent.Id, [
            new ContainerImagesInput(
                "CONT9999999",
                [new ImageInput("FRONT", "CAM-01", now, "dGVzdA==")],
                ContainerNumberConfidence: 0.97m,
                Size: "20FT",
                Position: "A")
        ]);

        await handler.Handle(command, CancellationToken.None);

        Assert.Equal("CONT9999999", containerA.DetectedContainerNumber);
        Assert.Equal("CONT1111111", containerA.RawOcrContainerNumber);
        Assert.Equal(0.97m, containerA.DetectedContainerConfidence);
        Assert.Equal("20FT", containerA.DetectedContainerSize);

        // Container B should remain untouched
        Assert.Equal("CONT2222222", containerB.DetectedContainerNumber);
        Assert.Null(containerB.RawOcrContainerNumber);
        Assert.Equal(0.90m, containerB.DetectedContainerConfidence);
        Assert.Equal("20", containerB.DetectedContainerSize);
    }

    private sealed class FakeVisitRepo : IVisitRepository
    {
        public List<Visit> Visits { get; } = [];

        public Task<Visit?> GetForUpdateAsync(Guid clientId, Guid siteId, string visitNumber, CancellationToken cancellationToken) =>
            Task.FromResult(Visits.FirstOrDefault(v => v.ClientId == clientId && v.SiteId == siteId && v.VisitNumber == visitNumber));

        public Task<Visit?> GetVisitByEventIdAsync(Guid clientId, Guid siteId, Guid eventId, CancellationToken cancellationToken) =>
            Task.FromResult(Visits.FirstOrDefault(v => v.ClientId == clientId && v.SiteId == siteId && v.Events.Any(e => e.Id == eventId)));

        public Task<GateEvent?> GetEventAsync(Guid clientId, Guid siteId, string visitNumber, GateEventType eventType, CancellationToken cancellationToken) =>
            Task.FromResult(Visits.FirstOrDefault(v => v.ClientId == clientId && v.SiteId == siteId && v.VisitNumber == visitNumber)
                ?.Events.FirstOrDefault(e => e.EventType == eventType));

        public Task<GateEvent?> GetEventBySourceIdAsync(Guid clientId, Guid siteId, string sourceEventId, CancellationToken cancellationToken) =>
            Task.FromResult(Visits.SelectMany(v => v.Events).FirstOrDefault(e => e.ClientId == clientId && e.SiteId == siteId && e.SourceEventId == sourceEventId));

        public Task<VisitDetailsDto?> GetDetailsAsync(Guid clientId, Guid siteId, string visitNumber, CancellationToken cancellationToken) =>
            Task.FromResult<VisitDetailsDto?>(null);

        public Task<PagedResult<VisitListItemDto>> SearchAsync(Guid clientId, Guid siteId, VisitSearchCriteria criteria, CancellationToken cancellationToken) =>
            Task.FromResult(new PagedResult<VisitListItemDto>([], 0, 1, 10));

        public Task<PagedResult<GateMovementReportItemDto>> GetMovementReportAsync(Guid clientId, Guid siteId, GateMovementReportCriteria criteria, CancellationToken cancellationToken) =>
            Task.FromResult(new PagedResult<GateMovementReportItemDto>([], 0, 1, 10));

        public Task<StoredImageDto?> GetImageAsync(Guid clientId, Guid siteId, string visitNumber, Guid imageId, CancellationToken cancellationToken) =>
            Task.FromResult<StoredImageDto?>(null);

        public Task<GateCountsDto> GetGateCountsAsync(Guid clientId, Guid siteId, Guid userId, DateTimeOffset? targetDate, bool filterByUser, CancellationToken cancellationToken) =>
            Task.FromResult(new GateCountsDto(clientId, siteId, userId, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0));

        public void Add(Visit visit) => Visits.Add(visit);
    }

    private sealed class FakeUnitOfWork : IUnitOfWork
    {
        public bool Saved { get; private set; }

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken)
        {
            Saved = true;
            return Task.FromResult(1);
        }

        public void ClearTracking() { }
    }

    private sealed class ThrowingUnitOfWork : IUnitOfWork
    {
        public Task<int> SaveChangesAsync(CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Simulated DB failure");

        public void ClearTracking() { }
    }

    private sealed class RetryableUnitOfWork(int failAttempts) : IUnitOfWork
    {
        public int CallCount { get; private set; }
        public int ClearTrackingCount { get; private set; }

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken)
        {
            CallCount++;
            if (CallCount <= failAttempts)
            {
                throw new PersistenceConflictException("A concurrent Gate event update conflicted with this request.");
            }
            return Task.FromResult(1);
        }

        public void ClearTracking()
        {
            ClearTrackingCount++;
        }
    }

    private sealed class DeterministicThrowingUnitOfWork : IUnitOfWork
    {
        public int CallCount { get; private set; }

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken)
        {
            CallCount++;
            throw new PersistenceConflictException(
                "A persistence constraint 'uq_container_camera' was violated: Key already exists.",
                isDeterministic: true);
        }

        public void ClearTracking() { }
    }

    private sealed class FakeImageStorage : IImageStorage
    {
        public List<string> DeletedKeys { get; } = [];
        public List<ImageUploadRequest> UploadRequests { get; } = [];

        public Task<StoredImageUpload> UploadAsync(ImageUploadRequest request, CancellationToken cancellationToken)
        {
            UploadRequests.Add(request);
            return Task.FromResult(new StoredImageUpload(
                StorageKey: string.Equals(request.ImageType, "FRONT", StringComparison.OrdinalIgnoreCase) ? "test-key" : $"test-key-{request.ImageType.ToLowerInvariant()}",
                ImageUrl: "https://storage.local/img.jpg",
                ContentType: "image/jpeg",
                SizeBytes: 1024,
                Width: 800,
                Height: 600,
                Sha256: new byte[32]));
        }

        public Task DeleteAsync(string storageKey, CancellationToken cancellationToken)
        {
            DeletedKeys.Add(storageKey);
            return Task.CompletedTask;
        }
    }

    private sealed class MultiCameraFakeImageStorage : IImageStorage
    {
        public Task<StoredImageUpload> UploadAsync(ImageUploadRequest request, CancellationToken cancellationToken) =>
            Task.FromResult(new StoredImageUpload(
                StorageKey: $"blob-{request.ImageType.ToLowerInvariant()}-{request.CameraId.ToLowerInvariant()}",
                ImageUrl: $"https://storage.local/{request.ImageType.ToLowerInvariant()}_{request.CameraId.ToLowerInvariant()}.jpg",
                ContentType: "image/jpeg",
                SizeBytes: 1024,
                Width: 800,
                Height: 600,
                Sha256: new byte[32]));

        public Task DeleteAsync(string storageKey, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class FakeContextAccessor : IRequestContextAccessor
    {
        private readonly RequestContext _context;

        public FakeContextAccessor(Guid clientId, Guid siteId, Guid userId)
        {
            _context = new RequestContext(userId, clientId, siteId);
        }

        public RequestContext Context => _context;

        public RequestContext GetRequiredContext(string permission) => _context;

        public IReadOnlyList<RequestContext> GetRequiredTokenContexts(string requiredPermission) =>
            [_context];
    }
}
