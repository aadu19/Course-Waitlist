using Microsoft.Data.Sqlite;
using CharlesSchwabAI.Api.Services;

namespace CharlesSchwabAI.Api.Middleware;

public sealed class DomainExceptionMiddleware(
    RequestDelegate next,
    ILogger<DomainExceptionMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (DomainException exception)
        {
            context.Response.StatusCode = exception.StatusCode;
            await context.Response.WriteAsJsonAsync(new
            {
                type = "about:blank",
                title = exception.Code,
                status = exception.StatusCode,
                detail = exception.Message
            });
        }
        catch (Exception exception) when (IsSqliteLockConflict(exception))
        {
            logger.LogWarning(exception, "SQLite is busy while handling {Path}.", context.Request.Path);
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            context.Response.Headers["Retry-After"] = "1";
            await context.Response.WriteAsJsonAsync(new
            {
                type = "about:blank",
                title = "database_busy",
                status = StatusCodes.Status503ServiceUnavailable,
                detail = "The database is temporarily busy. Retry the request."
            });
        }
    }

    private static bool IsSqliteLockConflict(Exception exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is SqliteException { SqliteErrorCode: 5 or 6 })
            {
                return true;
            }
        }

        return false;
    }
}
