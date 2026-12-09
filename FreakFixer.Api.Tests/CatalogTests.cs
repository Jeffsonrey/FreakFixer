using FreakFixer.Api.Data;
using FreakFixer.Api.Services;

namespace FreakFixer.Api.Tests;

// FR-1/2 and FR-12: browsing, searching and filtering the seeded catalog.
public sealed class CatalogTests : IDisposable
{
    private readonly TestDatabase _db = new();
    public void Dispose() => _db.Dispose();

    private async Task<List<ServiceResponse>> Search(string? text = null, int? category = null, decimal? maxPrice = null, int? maxDuration = null, DateOnly? date = null)
    {
        await using var db = _db.NewContext();
        return await new CatalogService(db, _db.Clock).SearchServicesAsync(new ServiceSearch(text, category, maxPrice, maxDuration, date), CancellationToken.None);
    }

    // FR-2 "availability on a given date": only services that still have a free time that day.
    [Fact]
    public async Task On_a_free_weekday_every_service_is_available_with_its_free_times()
    {
        var all = await Search();
        var available = await Search(date: ClinicTime.Monday);
        Assert.Equal(all.Count, available.Count);
        // 9:00 to 16:30, every 30 minutes: 16 start times for a 30-minute service.
        Assert.All(available.Where(x => x.DurationMinutes == 30), x => Assert.Equal(16, x.FreeTimes));
        Assert.All(available, x => Assert.True(x.FreeTimes > 0));
    }

    [Fact]
    public async Task Nothing_is_available_on_a_weekend()
    {
        Assert.Empty(await Search(date: ClinicTime.Saturday));
    }

    [Fact]
    public async Task Services_too_long_for_the_time_left_that_day_are_left_out()
    {
        // One practitioner working, booked from 9:00 to 16:00: only 16:00 to 17:00 is free.
        var keep = _db.PractitionerId("Taylor Bennett");
        await using (var db = _db.NewContext())
        {
            foreach (var p in db.Practitioners.Where(x => x.Id != keep)) p.IsActive = false;
            await db.SaveChangesAsync();
        }
        var hour = (await Search()).First(x => x.DurationMinutes == 60);
        for (var h = 9; h < 16; h++)
            Assert.NotNull((await _db.BookAsync($"client-{h}", hour.Id, keep, ClinicTime.At(ClinicTime.Monday, h))).Appointment);

        var available = await Search(date: ClinicTime.Monday);
        Assert.NotEmpty(available);
        Assert.All(available, x => Assert.True(x.DurationMinutes <= 60));
        Assert.Equal(1, available.Single(x => x.Id == hour.Id).FreeTimes);
        Assert.Equal(2, available.First(x => x.DurationMinutes == 30).FreeTimes);
        // Another day is not affected.
        Assert.Equal((await Search()).Count, (await Search(date: ClinicTime.Monday.AddDays(1))).Count);
    }

    [Fact]
    public async Task A_cancelled_appointment_frees_its_time_again()
    {
        var keep = _db.PractitionerId("Taylor Bennett");
        await using (var db = _db.NewContext())
        {
            foreach (var p in db.Practitioners.Where(x => x.Id != keep)) p.IsActive = false;
            await db.SaveChangesAsync();
        }
        var shortest = (await Search()).First(x => x.DurationMinutes == 30);
        var booked = (await _db.BookAsync("client-a", shortest.Id, keep, ClinicTime.At(ClinicTime.Monday, 9))).Appointment!;
        Assert.Equal(15, (await Search(date: ClinicTime.Monday)).Single(x => x.Id == shortest.Id).FreeTimes);

        await using (var db = _db.NewContext())
            await _db.NewService(db).CancelAsync(booked.Id, "client-a", isAdmin: false, CancellationToken.None);
        Assert.Equal(16, (await Search(date: ClinicTime.Monday)).Single(x => x.Id == shortest.Id).FreeTimes);
    }

    [Fact]
    public async Task The_date_filter_combines_with_the_other_filters()
    {
        var cheap = await Search(maxPrice: 100);
        var cheapOnMonday = await Search(maxPrice: 100, date: ClinicTime.Monday);
        Assert.Equal(cheap.Select(x => x.Id), cheapOnMonday.Select(x => x.Id));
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
