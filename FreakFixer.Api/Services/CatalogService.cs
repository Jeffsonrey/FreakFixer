using FreakFixer.Api.Data;
using FreakFixer.Api.Models;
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
        if (filter.CategoryId is { } categoryId) query = query.Where(x => x.CategoryId == categoryId);
        if (filter.MaxPrice is { } maxPrice) query = query.Where(x => x.Price <= maxPrice);
        if (filter.MaxDuration is { } maxDuration) query = query.Where(x => x.DurationMinutes <= maxDuration);

        var words = SearchWords(filter.Search);
        if (words.Count == 0) return await ToResponses(query, cancellationToken);
        // Every word must match ("eye lift" finds Eyelid lift). If nothing matches all of them,
        // services matching any word are shown instead ("botox filler" finds both treatments).
        var all = await ToResponses(words.Aggregate(query, (q, word) => q.Where(Matches(word))), cancellationToken);
        if (all.Count > 0 || words.Count == 1) return all;
        var anyWord = words.Select(Matches).Aggregate((a, b) => Or(a, b));
        return await ToResponses(query.Where(anyWord), cancellationToken);
    }

    // Words of the search text, made forgiving: case is ignored by the database, and a plural
    // "s" is dropped so "lifts" also finds "lift". LIKE wildcards are escaped so "100%" means the text.
    public static List<string> SearchWords(string? text) =>
        (text ?? "").Split([' ', ',', '-', '/'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(w => w.Length > 3 && w.EndsWith('s') && !w.EndsWith("ss") ? w[..^1] : w)
            .Select(w => w.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_").Replace("[", @"\["))
            .Distinct(StringComparer.OrdinalIgnoreCase).Take(10).ToList();

    private static System.Linq.Expressions.Expression<Func<ClinicService, bool>> Matches(string word)
    {
        var pattern = "%" + word + "%";
        return x => EF.Functions.Like(x.Name, pattern, @"\") || EF.Functions.Like(x.Description ?? "", pattern, @"\")
            || EF.Functions.Like(x.Category!.Name, pattern, @"\");
    }

    private static System.Linq.Expressions.Expression<Func<ClinicService, bool>> Or(
        System.Linq.Expressions.Expression<Func<ClinicService, bool>> a, System.Linq.Expressions.Expression<Func<ClinicService, bool>> b)
    {
        var x = System.Linq.Expressions.Expression.Parameter(typeof(ClinicService), "x");
        return System.Linq.Expressions.Expression.Lambda<Func<ClinicService, bool>>(System.Linq.Expressions.Expression.OrElse(
            System.Linq.Expressions.Expression.Invoke(a, x), System.Linq.Expressions.Expression.Invoke(b, x)), x);
    }

    private static Task<List<ServiceResponse>> ToResponses(IQueryable<ClinicService> query, CancellationToken cancellationToken) =>
        query.OrderBy(x => x.CategoryId).ThenBy(x => x.Name)
            .Select(x => new ServiceResponse(x.Id, x.Name, x.Description, x.DurationMinutes, x.Price, x.CategoryId, x.Category!.Name, x.IsActive))
            .ToListAsync(cancellationToken);

    public Task<List<CategoryResponse>> GetCategoriesAsync(CancellationToken cancellationToken) =>
        db.Categories.AsNoTracking().OrderBy(x => x.Id).Select(x => new CategoryResponse(x.Id, x.Name, x.Description)).ToListAsync(cancellationToken);

    public Task<List<PractitionerResponse>> GetPractitionersAsync(CancellationToken cancellationToken) =>
        db.Practitioners.AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.Name).Select(x => new PractitionerResponse(x.Id, x.Name, x.Specialty)).ToListAsync(cancellationToken);
}
