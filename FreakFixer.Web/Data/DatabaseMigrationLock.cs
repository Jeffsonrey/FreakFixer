using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace FreakFixer.Web.Data;

// Applies migrations under an app lock so the website and the API (which share the
// database) never migrate at the same time. The lock lives in the app's own database.
// Only when that database doesn't exist yet (a fresh local SQL Server) is it created
// through master; on Azure SQL the database is created ahead of time, so master is never used.
public static class DatabaseMigrationLock
{
    private const int CannotOpenDatabase = 4060;
    private const int DatabaseAlreadyExists = 1801;

    public static async Task ApplyMigrationsAsync(DatabaseFacade database, CancellationToken cancellationToken = default)
    {
        var connectionString = database.GetDbConnection().ConnectionString;
        await using var lockConnection = await OpenAsync(connectionString, cancellationToken);
        var lockAcquired = false;
        try
        {
            await using var command = lockConnection.CreateCommand();
            command.CommandText = "DECLARE @result int; EXEC @result = sp_getapplock @Resource=N'FreakFixerClinicSchema', @LockMode='Exclusive', @LockOwner='Session', @LockTimeout=120000; SELECT @result;";
            command.CommandTimeout = 150;
            var result = Convert.ToInt32(await command.ExecuteScalarAsync(cancellationToken));
            if (result < 0) throw new TimeoutException($"Could not acquire the database migration lock (SQL result {result}).");
            lockAcquired = true;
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

    // Opens the app database, creating it first if it's missing. Retries for about two
    // minutes so a SQL Server that is still starting, or an Azure SQL database waking up
    // from auto-pause, doesn't stop the app from starting.
    private static async Task<SqlConnection> OpenAsync(string connectionString, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            var connection = new SqlConnection(connectionString);
            try
            {
                await connection.OpenAsync(cancellationToken);
                return connection;
            }
            catch (SqlException ex) when (ex.Number == CannotOpenDatabase && attempt < 24)
            {
                await connection.DisposeAsync();
                await CreateDatabaseAsync(connectionString, cancellationToken);
            }
            catch (SqlException) when (attempt < 24)
            {
                await connection.DisposeAsync();
                await Task.Delay(TimeSpan.FromSeconds(5), cancellationToken);
            }
        }
    }

    private static async Task CreateDatabaseAsync(string connectionString, CancellationToken cancellationToken)
    {
        var builder = new SqlConnectionStringBuilder(connectionString);
        var databaseName = builder.InitialCatalog;
        builder.InitialCatalog = "master";
        await using var master = new SqlConnection(builder.ConnectionString);
        await master.OpenAsync(cancellationToken);
        await using var create = master.CreateCommand();
        create.CommandText = "IF DB_ID(@databaseName) IS NULL BEGIN DECLARE @sql nvarchar(max) = N'CREATE DATABASE ' + QUOTENAME(@databaseName); EXEC(@sql); END;";
        create.Parameters.AddWithValue("@databaseName", databaseName);
        try { await create.ExecuteNonQueryAsync(cancellationToken); }
        catch (SqlException ex) when (ex.Number == DatabaseAlreadyExists) { } // the other app created it first
    }
}
