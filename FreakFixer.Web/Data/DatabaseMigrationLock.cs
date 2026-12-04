using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Data.SqlClient;

namespace FreakFixer.Web.Data;

public static class DatabaseMigrationLock
{
    public static async Task ApplyMigrationsAsync(DatabaseFacade database, CancellationToken cancellationToken = default)
    {
        var targetConnection = database.GetDbConnection();
        var masterConnectionString = new SqlConnectionStringBuilder(targetConnection.ConnectionString)
        {
            InitialCatalog = "master"
        }.ConnectionString;
        await using var lockConnection = new SqlConnection(masterConnectionString);
        await lockConnection.OpenAsync(cancellationToken);
        var lockAcquired = false;
        try
        {
            await using var command = lockConnection.CreateCommand();
            command.CommandText = "DECLARE @result int; EXEC @result = sp_getapplock @Resource=N'FreakFixerClinicSchema', @LockMode='Exclusive', @LockOwner='Session', @LockTimeout=120000; SELECT @result;";
            var result = Convert.ToInt32(await command.ExecuteScalarAsync(cancellationToken));
            if (result < 0) throw new TimeoutException($"Could not acquire the database migration lock (SQL result {result}).");
            lockAcquired = true;

            await using var createDatabase = lockConnection.CreateCommand();
            createDatabase.CommandText = "IF DB_ID(@databaseName) IS NULL BEGIN DECLARE @sql nvarchar(max) = N'CREATE DATABASE ' + QUOTENAME(@databaseName); EXEC(@sql); END;";
            createDatabase.Parameters.AddWithValue("@databaseName", targetConnection.Database);
            await createDatabase.ExecuteNonQueryAsync(cancellationToken);

            await database.MigrateAsync(cancellationToken);
        }
        finally
        {
            if (lockAcquired)
            {
                await using var release = lockConnection.CreateCommand();
                release.CommandText = "EXEC sp_releaseapplock @Resource=N'FreakFixerClinicSchema', @LockOwner='Session';";
                await release.ExecuteNonQueryAsync(CancellationToken.None);
            }
        }
    }
}
