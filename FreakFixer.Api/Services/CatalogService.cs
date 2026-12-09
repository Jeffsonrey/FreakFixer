using FreakFixer.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace FreakFixer.Api.Services;

public sealed record ServiceSearch(string? Search, int? CategoryId, decimal? MaxPrice, int? MaxDuration);
public sealed record ServiceResponse(int Id, string Name, string? Description, int DurationMinutes, decimal Price, int CategoryId, string Category, bool IsActive);
public sealed record CategoryResponse(int Id, string Name, string? Description);
public sealed record PractitionerResponse(int Id, string Name, string Specialty);

public interface ICatalogService
{
    Task<List<ServiceResponse>> SearchServicesAsync(ServiceSearch filter, CancellationToken cancellationToken);
    Task<List<CategoryResponse>> GetCategoriesAsync(CancellationToken cancellationToken);
    Task<List<PractitionerResponse>> GetPractitionersAsync(CancellationToken cancellationToken);
}

// The public catalog: only active services and practitioners, searched and filtered in the database.
public sealed class CatalogService(ClinicDbContext db) : ICatalogService
{
    public async Task<List<ServiceResponse>> SearchServicesAsync(ServiceSearch filter, CancellationToken cancellationToken)
    {
        var query = db.Services.AsNoTracking().Where(x => x.IsActive);
        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            // LIKE with the wildcard characters escaped, so a search for "100%" means the text "100%".
            var pattern = "%" + filter.Search.Trim().Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_").Replace("[", @"\[") + "%";
            query = query.Where(x => EF.Functions.Like(x.Name, pattern, @"\") || EF.Functions.Like(x.Description ?? "", pattern, @"\")
                || EF.Functions.Like(x.Category!.Name, pattern, @"\"));
        }
        if (filter.CategoryId is { } categoryId) query = query.Where(x => x.CategoryId == categoryId);
        if (filter.MaxPrice is { } maxPrice) query = query.Where(x => x.Price <= maxPrice);
        if (filter.MaxDuration is { } maxDuration) query = query.Where(x => x.DurationMinutes <= maxDuration);
        return await query.OrderBy(x => x.CategoryId).ThenBy(x => x.Name)
            .Select(x => new ServiceResponse(x.Id, x.Name, x.Description, x.DurationMinutes, x.Price, x.CategoryId, x.Category!.Name, x.IsActive))
            .ToListAsync(cancellationToken);
    }

    public Task<List<CategoryResponse>> GetCategoriesAsync(CancellationToken cancellationToken) =>
        db.Categories.AsNoTracking().OrderBy(x => x.Id).Select(x => new CategoryResponse(x.Id, x.Name, x.Description)).ToListAsync(cancellationToken);

    public Task<List<PractitionerResponse>> GetPractitionersAsync(CancellationToken cancellationToken) =>
        db.Practitioners.AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.Name).Select(x => new PractitionerResponse(x.Id, x.Name, x.Specialty)).ToListAsync(cancellationToken);
}
