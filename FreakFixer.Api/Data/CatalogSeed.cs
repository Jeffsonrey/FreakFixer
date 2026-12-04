using FreakFixer.Api.Models;

namespace FreakFixer.Api.Data;

public static class CatalogSeed
{
    public static (List<ServiceCategory> Categories, List<ClinicService> Services, List<Practitioner> Practitioners) Create()
    {
        var categories = new List<ServiceCategory>
        {
            new() { Name = "Consultations", Description = "Personalized assessments and treatment planning." },
            new() { Name = "Injectables & Non-surgical", Description = "Non-surgical cosmetic treatments." },
            new() { Name = "Facial Surgery", Description = "Surgical facial procedures." },
            new() { Name = "Body Surgery", Description = "Surgical body procedures." }
        };
        var services = new List<ClinicService>
        {
            Service("Initial consultation", 30, 100, 1), Service("Follow-up consultation", 30, 75, 1), Service("Surgical consultation", 30, 150, 1),
            Service("Botox treatment", 45, 350, 2), Service("Dermal fillers", 45, 500, 2), Service("Chemical peel", 45, 250, 2),
            Service("Rhinoplasty", 150, 8500, 3), Service("Eyelid lift", 120, 6000, 3), Service("Facelift", 180, 12000, 3),
            Service("Liposuction", 210, 9000, 4), Service("Tummy tuck", 240, 11000, 4), Service("Breast lift", 210, 10000, 4)
        };
        var practitioners = new List<Practitioner>
        {
            new() { Name = "Dr. Alex Morgan", Specialty = "Plastic Surgeon" },
            new() { Name = "Dr. Samira Patel", Specialty = "Plastic Surgeon" },
            new() { Name = "Jordan Lee, RN", Specialty = "Nurse Injector" },
            new() { Name = "Taylor Bennett", Specialty = "Consultant" }
        };
        return (categories, services, practitioners);
    }

    private static ClinicService Service(string name, int minutes, decimal price, int categoryId) =>
        new() { Name = name, DurationMinutes = minutes, Price = price, CategoryId = categoryId, Description = $"{minutes}-minute FreakFixer Clinic appointment." };
}
