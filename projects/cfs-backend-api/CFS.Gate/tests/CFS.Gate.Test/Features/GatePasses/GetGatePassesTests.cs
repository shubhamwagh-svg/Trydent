using CFS.Gate.Application.Abstractions.Persistence;
using CFS.Gate.Application.Abstractions.Security;
using CFS.Gate.Application.Common.Models;
using CFS.Gate.Application.Common.Security;
using CFS.Gate.Application.Features.GatePasses.Queries.GetGatePasses;
using CFS.Gate.Domain.Entities;
using Xunit;

namespace CFS.Gate.Test.Features.GatePasses;

public sealed class GetGatePassesTests
{
    private readonly GetGatePassesQueryValidator _validator = new();

    [Theory]
    [InlineData(1, 10, true)]
    [InlineData(1, 100, true)]
    [InlineData(5, 25, true)]
    [InlineData(0, 10, false)]
    [InlineData(-1, 10, false)]
    [InlineData(1, 0, false)]
    [InlineData(1, 101, false)]
    public void Validator_Validates_Paging_Parameters(int page, int pageSize, bool isValid)
    {
        var criteria = new GatePassSearchCriteria(Page: page, PageSize: pageSize);
        var query = new GetGatePassesQuery(criteria);

        var result = _validator.Validate(query);

        Assert.Equal(isValid, result.IsValid);
    }

    [Fact]
    public async Task Handler_ResolvesContext_And_DelegatesToRepository()
    {
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var userId = Guid.NewGuid();

        var fakeContextAccessor = new FakeRequestContextAccessor(new RequestContext(userId, clientId, siteId));
        var fakeRepo = new FakeGatePassRepository();

        var testDto = new GatePassListItemDto(
            Id: Guid.NewGuid(),
            GatePassNumber: "GP-TEST-001",
            ContainerNumber: "MSCU1234567",
            ContainerSize: "40",
            CargoStatus: "LOADED",
            CycleType: "IMPORT",
            GateType: "GATE_IN",
            Status: "GATEPASS_CREATED",
            ContainerType: "IMPORT",
            MovementCategory: "LOADED OUT",
            SpecialHandling: "HEAVY LIFT (> 25 MT)",
            PartnerCode: "sarveshwar-cfs",
            Sender: "Sarveshwar-CFS",
            Receiver: "Prosper-SYMS",
            CreatedAt: DateTimeOffset.UtcNow,
            UpdatedAt: DateTimeOffset.UtcNow);

        fakeRepo.SearchResult = new PagedResult<GatePassListItemDto>([testDto], 1, 10, 1);

        var handler = new GetGatePassesQueryHandler(fakeRepo, fakeContextAccessor);
        var criteria = new GatePassSearchCriteria(Page: 1, PageSize: 10, ContainerNumber: "MSCU1234567");
        var query = new GetGatePassesQuery(criteria);

        var result = await handler.Handle(query, CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal(1, result.TotalCount);
        Assert.Single(result.Items);
        Assert.Equal("GP-TEST-001", result.Items[0].GatePassNumber);
        Assert.Equal("MSCU1234567", result.Items[0].ContainerNumber);
        Assert.Equal("IMPORT", result.Items[0].ContainerType);
        Assert.Equal("LOADED OUT", result.Items[0].MovementCategory);
        Assert.Equal("HEAVY LIFT (> 25 MT)", result.Items[0].SpecialHandling);

        Assert.Equal(clientId, fakeRepo.LastSearchedClientId);
        Assert.Equal(siteId, fakeRepo.LastSearchedSiteId);
        Assert.Equal("MSCU1234567", fakeRepo.LastSearchedCriteria?.ContainerNumber);
    }

    private sealed class FakeRequestContextAccessor(RequestContext context) : IRequestContextAccessor
    {
        public RequestContext GetRequiredContext(string permission)
        {
            Assert.Equal(GatePermissions.VisitsRead, permission);
            return context;
        }

        public IReadOnlyList<RequestContext> GetRequiredTokenContexts(string permission) => [context];
    }

    private sealed class FakeGatePassRepository : IGatePassRepository
    {
        public PagedResult<GatePassListItemDto> SearchResult { get; set; } = new([], 1, 10, 0);
        public Guid? LastSearchedClientId { get; private set; }
        public Guid? LastSearchedSiteId { get; private set; }
        public GatePassSearchCriteria? LastSearchedCriteria { get; private set; }

        public Task<PagedResult<GatePassListItemDto>> SearchAsync(
            Guid clientId,
            Guid siteId,
            GatePassSearchCriteria criteria,
            CancellationToken ct)
        {
            LastSearchedClientId = clientId;
            LastSearchedSiteId = siteId;
            LastSearchedCriteria = criteria;
            return Task.FromResult(SearchResult);
        }

        public Task<GatePass?> GetByGatePassNumberAsync(Guid clientId, Guid siteId, string gatePassNumber, CancellationToken ct) =>
            Task.FromResult<GatePass?>(null);

        public Task<GatePass?> GetByGatePassNumberAsync(string gatePassNumber, CancellationToken ct) =>
            Task.FromResult<GatePass?>(null);

        public Task<GatePass?> FindActiveByContainerAsync(Guid clientId, Guid siteId, string containerNumber, string gateType, CancellationToken ct) =>
            Task.FromResult<GatePass?>(null);

        public Task<IReadOnlyList<GatePass>> GetActivePassesForSiteAsync(Guid clientId, Guid siteId, string gateType, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<GatePass>>([]);

        public void Add(GatePass gatePass) { }
        public void Remove(GatePass gatePass) { }
    }
}
