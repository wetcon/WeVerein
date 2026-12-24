using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace WeVerein.Api.Services;

public interface IFeePlanService
{
    Task<FeePlanListResponse> GetFeePlansAsync(
        Guid organizationId,
        FeePlanQuery query,
        CancellationToken cancellationToken);
    
    Task<FeePlanResponse?> GetFeePlanAsync(
        Guid organizationId,
        Guid feePlanId,
        CancellationToken cancellationToken);
    
    Task<FeePlanResponse> CreateFeePlanAsync(
        Guid organizationId,
        FeePlanRequest request,
        CancellationToken cancellationToken);
    
    Task<FeePlanResponse> UpdateFeePlanAsync(
        Guid organizationId,
        Guid feePlanId,
        FeePlanRequest request,
        CancellationToken cancellationToken);
}

public sealed class FeePlanService(WeVereinDbContext dbContext) : IFeePlanService
{
    public async Task<FeePlanListResponse> GetFeePlansAsync(
        Guid organizationId,
        FeePlanQuery query,
        CancellationToken cancellationToken)
    {
        var feePlans = dbContext.FeePlans
            .AsNoTracking()
            .Where(plan => plan.OrganizationId == organizationId);

        if (query.IsActive.HasValue)
        {
            feePlans = feePlans.Where(plan => plan.IsActive == query.IsActive.Value);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var searchTerm = query.Search.Trim().ToLowerInvariant();
            feePlans = feePlans.Where(plan => plan.Name.ToLower().Contains(searchTerm));
        }

        var totalCount = await feePlans.CountAsync(cancellationToken);
        var items = await feePlans
            .OrderBy(plan => plan.Name)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(plan => ToResponse(plan))
            .ToListAsync(cancellationToken);

        return new FeePlanListResponse(items, totalCount);
    }

    public async Task<FeePlanResponse?> GetFeePlanAsync(
        Guid organizationId,
        Guid feePlanId,
        CancellationToken cancellationToken)
    {
        var plan = await dbContext.FeePlans
            .AsNoTracking()
            .FirstOrDefaultAsync(
                p => p.OrganizationId == organizationId && p.FeePlanId == feePlanId,
                cancellationToken);

        return plan is null ? null : ToResponse(plan);
    }

    public async Task<FeePlanResponse> CreateFeePlanAsync(
        Guid organizationId,
        FeePlanRequest request,
        CancellationToken cancellationToken)
    {
        var plan = new FeePlan
        {
            FeePlanId = Guid.NewGuid(),
            OrganizationId = organizationId,
            Name = request.Name,
            Amount = request.Amount,
            Currency = request.Currency,
            BillingInterval = request.BillingInterval,
            ProrationRule = request.ProrationRule,
            IsActive = request.IsActive
        };

        dbContext.FeePlans.Add(plan);
        await dbContext.SaveChangesAsync(cancellationToken);

        return ToResponse(plan);
    }

    public async Task<FeePlanResponse> UpdateFeePlanAsync(
        Guid organizationId,
        Guid feePlanId,
        FeePlanRequest request,
        CancellationToken cancellationToken)
    {
        var plan = await dbContext.FeePlans
            .FirstOrDefaultAsync(
                p => p.OrganizationId == organizationId && p.FeePlanId == feePlanId,
                cancellationToken)
            ?? throw new InvalidOperationException($"Fee plan {feePlanId} not found");

        plan.Name = request.Name;
        plan.Amount = request.Amount;
        plan.Currency = request.Currency;
        plan.BillingInterval = request.BillingInterval;
        plan.ProrationRule = request.ProrationRule;
        plan.IsActive = request.IsActive;

        await dbContext.SaveChangesAsync(cancellationToken);

        return ToResponse(plan);
    }

    private static FeePlanResponse ToResponse(FeePlan plan) =>
        new(
            plan.FeePlanId,
            plan.Name,
            plan.Amount,
            plan.Currency,
            plan.BillingInterval,
            plan.ProrationRule,
            plan.IsActive);
}
