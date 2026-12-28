using System.Text.Json;
using CFS.YardOps.Application.Tasks.DTOs;

namespace CFS.YardOps.Application.Tasks.Services;

public interface IRuleService
{
    Task<RulesListResponse> GetRulesAsync(
        Guid clientId,
        Guid siteId,
        string? category,
        string? status,
        string? block,
        string? q,
        int page,
        int pageSize,
        CancellationToken ct);

    Task<RuleDto> GetRuleByIdAsync(Guid clientId, Guid siteId, string id, CancellationToken ct);

    Task<RuleDto> CreateRuleAsync(Guid clientId, Guid siteId, SaveRuleRequest request, string createdBy, CancellationToken ct);

    Task<RuleDto> UpdateRuleAsync(Guid clientId, Guid siteId, string id, SaveRuleRequest request, string updatedBy, CancellationToken ct);

    Task<RuleDto> PatchRuleStatusAsync(Guid clientId, Guid siteId, string id, bool active, string updatedBy, CancellationToken ct);

    Task<RuleDto> DuplicateRuleAsync(Guid clientId, Guid siteId, string id, string createdBy, CancellationToken ct);

    Task DeleteRuleAsync(Guid clientId, Guid siteId, string id, string deletedBy, CancellationToken ct);

    RuleOptionsDto GetRuleOptions();

    Task<IReadOnlyList<SlotAllocationDto>> GetSlotAllocationsAsync(Guid clientId, Guid siteId, string? block, CancellationToken ct);

    Task<IReadOnlyList<RuleSummaryDto>> GetRulesByParkingLocationAsync(Guid clientId, Guid siteId, string location, CancellationToken ct);

    Task<IReadOnlyList<YardBlockDto>> GetYardBlocksAsync(Guid clientId, Guid siteId, CancellationToken ct);

    Task<JsonElement?> GetDisplaySettingsAsync(Guid clientId, Guid siteId, Guid userId, CancellationToken ct);

    Task SaveDisplaySettingsAsync(Guid clientId, Guid siteId, Guid userId, string settingsJson, CancellationToken ct);
}

