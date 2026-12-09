using FreakFixer.Api.Data;
using FreakFixer.Api.Services;

namespace FreakFixer.Api.Tests;

// FR-1/2 and FR-12: browsing, searching and filtering the seeded catalog.
public sealed class CatalogTests : IDisposable
{
    private readonly TestDatabase _db = new();
    public void Dispose() => _db.Dispose();

    private async Task<List<ServiceResponse>> Search(string? text = null, int? category = null, decimal? maxPrice = null, int? maxDuration = null)
    {
        await using var db = _db.NewContext();
        return await new CatalogService(db).SearchServicesAsync(new ServiceSearch(text, category, maxPrice, maxDuration), CancellationToken.None);
    }

    [Fact]
    public async Task The_seed_has_at_least_20_services_and_seeding_again_adds_nothing()
    {
        Assert.True((await Search()).Count >= 20);
        await using var db = _db.NewContext();
        await CatalogSeed.EnsureSeededAsync(db);
        Assert.Equal(CatalogSeed.Services.Length, db.Services.Count());
        Assert.Equal(CatalogSeed.Practitioners.Length, db.Practitioners.Count());
    }

    [Fact]
    public async Task Search_matches_names_case_insensitively()
    {
        var results = await Search("LIFT");
        Assert.NotEmpty(results);
        Assert.All(results, s => Assert.Contains("lift", s.Name + " " + s.Description, StringComparison.OrdinalIgnoreCase));
        Assert.Contains(results, s => s.Name == "Facelift");
    }

    [Fact]
    public async Task Category_and_price_filters_combine()
    {
        await using var db = _db.NewContext();
        var facial = db.Categories.Single(x => x.Name == "Facial Surgery").Id;
        var results = await Search(category: facial, maxPrice: 7000);
        Assert.Equal(["Brow lift", "Eyelid lift", "Otoplasty"], results.Select(x => x.Name).Order());
    }

    [Fact]
    public async Task Archived_services_are_hidden_from_the_catalog()
    {
        await using (var db = _db.NewContext())
        {
            db.Services.Single(x => x.Name == "Botox treatment").IsActive = false;
            await db.SaveChangesAsync();
        }
        Assert.DoesNotContain(await Search("botox"), s => s.Name == "Botox treatment");
    }

    [Fact]
    public async Task Wildcard_characters_are_searched_literally()
    {
        Assert.Empty(await Search("%"));
        Assert.Empty(await Search("_"));
    }

    [Theory]
    [InlineData("eye lift", "Eyelid lift")]
    [InlineData("face lift", "Facelift")]
    [InlineData("lifts", "Facelift")]
    [InlineData("  Botox  ", "Botox treatment")]
    public async Task Search_matches_each_word_and_plurals(string text, string expected)
    {
        Assert.Contains(await Search(text), s => s.Name == expected);
    }

    [Fact]
    public async Task Every_word_must_match_when_possible()
    {
        Assert.Equal(["Eyelid lift"], (await Search("eye lift")).Select(x => x.Name));
    }

    [Fact]
    public async Task Words_that_never_match_together_show_services_matching_any_of_them()
    {
        var names = (await Search("botox filler")).Select(x => x.Name).ToList();
        Assert.Contains("Botox treatment", names);
        Assert.Contains("Dermal fillers", names);
        Assert.Contains("Lip filler", names);
    }

    [Fact]
    public async Task The_length_filter_keeps_short_services_only()
    {
        var results = await Search(maxDuration: 30);
        Assert.NotEmpty(results);
        Assert.All(results, s => Assert.True(s.DurationMinutes <= 30));
    }

    [Fact]
    public async Task The_price_filter_includes_services_at_exactly_the_maximum()
    {
        var names = (await Search(maxPrice: 100)).Select(x => x.Name).Order().ToList();
        Assert.Equal(["Follow-up consultation", "Initial consultation", "Skin assessment", "Virtual consultation"], names);
    }
}
