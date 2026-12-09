using FreakFixer.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace FreakFixer.Api.Data;

// Demo catalog: 4 categories, 22 services, 6 practitioners. Seeding is repeatable: each start adds
// whatever is missing (matched by name) and never changes or duplicates what is already there.
public static class CatalogSeed
{
    public static readonly (string Name, string Description)[] Categories =
    [
        ("Consultations", "Personalized assessments and treatment planning."),
        ("Injectables & Non-surgical", "Non-surgical cosmetic treatments."),
        ("Facial Surgery", "Surgical facial procedures."),
        ("Body Surgery", "Surgical body procedures.")
    ];

    public static readonly (string Name, int Minutes, decimal Price, string Category, string Description)[] Services =
    [
        ("Initial consultation", 30, 100, "Consultations", "A first meeting to discuss your goals and options."),
        ("Follow-up consultation", 30, 75, "Consultations", "A check-in after a treatment or to adjust your plan."),
        ("Surgical consultation", 30, 150, "Consultations", "A surgeon reviews your case before any procedure."),
        ("Virtual consultation", 30, 80, "Consultations", "A video call with a practitioner, from home."),
        ("Skin assessment", 30, 90, "Consultations", "An analysis of your skin with a personalized care plan."),
        ("Botox treatment", 45, 350, "Injectables & Non-surgical", "Softens expression lines on the forehead and around the eyes."),
        ("Dermal fillers", 45, 500, "Injectables & Non-surgical", "Restores volume to cheeks, lips or folds."),
        ("Chemical peel", 45, 250, "Injectables & Non-surgical", "Removes damaged outer skin for a smoother tone."),
        ("Lip filler", 45, 550, "Injectables & Non-surgical", "Adds shape and volume to the lips."),
        ("PRP skin rejuvenation", 60, 600, "Injectables & Non-surgical", "Uses your own platelets to improve skin texture."),
        ("Laser hair removal", 45, 300, "Injectables & Non-surgical", "Long-lasting hair reduction with a medical laser."),
        ("Microneedling", 60, 350, "Injectables & Non-surgical", "Stimulates collagen to reduce scars and fine lines."),
        ("Rhinoplasty", 150, 8500, "Facial Surgery", "Reshapes the nose for appearance or breathing."),
        ("Eyelid lift", 120, 6000, "Facial Surgery", "Removes excess eyelid skin for a more rested look."),
        ("Facelift", 180, 12000, "Facial Surgery", "Tightens the lower face and neck."),
        ("Brow lift", 150, 7000, "Facial Surgery", "Raises the brows and smooths the forehead."),
        ("Otoplasty", 120, 5500, "Facial Surgery", "Reshapes or pins back the ears."),
        ("Liposuction", 210, 9000, "Body Surgery", "Removes stubborn fat from targeted areas."),
        ("Tummy tuck", 240, 11000, "Body Surgery", "Flattens the abdomen and tightens the muscles."),
        ("Breast lift", 210, 10000, "Body Surgery", "Lifts and reshapes the breasts."),
        ("Arm lift", 180, 8000, "Body Surgery", "Removes loose skin from the upper arms."),
        ("Thigh lift", 210, 9500, "Body Surgery", "Tightens the skin of the inner or outer thighs.")
    ];

    public static readonly (string Name, string Specialty)[] Practitioners =
    [
        ("Dr. Alex Morgan", "Plastic Surgeon"),
        ("Dr. Samira Patel", "Plastic Surgeon"),
        ("Dr. Chloé Tremblay", "Dermatologist"),
        ("Jordan Lee, RN", "Nurse Injector"),
        ("Marc Dubois, RN", "Nurse Injector"),
        ("Taylor Bennett", "Consultant")
    ];

    public static async Task EnsureSeededAsync(ClinicDbContext db, CancellationToken cancellationToken = default)
    {
        var categories = await db.Categories.ToListAsync(cancellationToken);
        foreach (var (name, description) in Categories.Where(c => categories.All(x => x.Name != c.Name)))
        {
            var category = new ServiceCategory { Name = name, Description = description };
            db.Categories.Add(category);
            categories.Add(category);
        }

        var existing = await db.Services.ToListAsync(cancellationToken);
        var serviceNames = existing.Select(x => x.Name).ToList();
        // Early versions seeded a placeholder description; replace only that placeholder, never an admin's text.
        foreach (var service in existing)
            if (service.Description == $"{service.DurationMinutes}-minute FreakFixer Clinic appointment." && Services.FirstOrDefault(s => s.Name == service.Name) is { Name: not null } seed)
                service.Description = seed.Description;
        foreach (var s in Services.Where(s => !serviceNames.Contains(s.Name)))
            db.Services.Add(new ClinicService { Name = s.Name, DurationMinutes = s.Minutes, Price = s.Price, Description = s.Description, Category = categories.Single(x => x.Name == s.Category) });

        var practitionerNames = await db.Practitioners.Select(x => x.Name).ToListAsync(cancellationToken);
        foreach (var (name, specialty) in Practitioners.Where(p => !practitionerNames.Contains(p.Name)))
            db.Practitioners.Add(new Practitioner { Name = name, Specialty = specialty });

        await db.SaveChangesAsync(cancellationToken);
    }
}
