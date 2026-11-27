using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;

namespace CharlesSchwabAI.Tests;

public sealed class EnrollmentApiFactory : WebApplicationFactory<Program>
{
    private readonly string _connectionString =
        $"Data Source=EnrollmentApiTests-{Guid.NewGuid():N};Mode=Memory;Cache=Shared;Default Timeout=1";
    private readonly SqliteConnection _anchor;

    public string ConnectionString => _connectionString;

    public EnrollmentApiFactory()
    {
        _anchor = new SqliteConnection(_connectionString);
        _anchor.Open();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration((_, configuration) =>
        {
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:EnrollmentDatabase"] = _connectionString
            });
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            _anchor.Dispose();
        }
    }
}
