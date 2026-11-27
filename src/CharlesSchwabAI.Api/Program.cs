using CharlesSchwabAI.Api.Data;
using CharlesSchwabAI.Api.Middleware;
using CharlesSchwabAI.Api.Services;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<EnrollmentDbContext>(options =>
    options.UseSqlite(
        builder.Configuration.GetConnectionString("EnrollmentDatabase")
        ?? "Data Source=enrollment.db;Default Timeout=30"));
builder.Services.AddScoped<CatalogService>();
builder.Services.AddScoped<IEnrollmentService, EnrollmentService>();
builder.Services.AddControllers();

var app = builder.Build();

app.UseMiddleware<DomainExceptionMiddleware>();

await using (var scope = app.Services.CreateAsyncScope())
{
    var database = scope.ServiceProvider.GetRequiredService<EnrollmentDbContext>();
    await database.Database.EnsureCreatedAsync();
}

app.MapGet("/", () => Results.Ok(new { service = "CharlesSchwabAI Course Enrollment API" }));
app.MapControllers();

app.Run();

public partial class Program;
