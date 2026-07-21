using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace AzureJobScheduler.Web.Data;

internal static class DbUpdateExceptionExtensions
{
    public static bool IsUniqueConstraintViolation(
        this DbUpdateException exception,
        string constraintName)
    {
        if (exception.InnerException is PostgresException postgresException)
        {
            return postgresException.SqlState == PostgresErrorCodes.UniqueViolation &&
                   postgresException.ConstraintName == constraintName;
        }

        // The test suite uses SQLite as its fast relational provider.
        return exception.InnerException?.Message.Contains("UNIQUE", StringComparison.OrdinalIgnoreCase) == true;
    }
}
