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
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();

app.UseMiddleware<DomainExceptionMiddleware>();

if (app.Environment.IsDevelopment() || app.Environment.IsEnvironment("Testing"))
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

await using (var scope = app.Services.CreateAsyncScope())
{
    var database = scope.ServiceProvider.GetRequiredService<EnrollmentDbContext>();
    await database.Database.EnsureCreatedAsync();
}

app.MapGet("/", () => Results.Ok(new { service = "CharlesSchwabAI Course Enrollment API" }));
app.MapControllers();

app.Run();

public partial class Program;
