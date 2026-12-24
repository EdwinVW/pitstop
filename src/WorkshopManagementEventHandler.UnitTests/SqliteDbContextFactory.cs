namespace Pitstop.WorkshopManagementEventHandler.UnitTests;

/// <summary>
/// Creates WorkshopManagementDBContext instances on one in-memory SQLite database.
/// </summary>
/// <remarks>
/// An in-memory SQLite database lives as long as its connection is open, so all contexts share one open
/// connection. Every context is still a separate instance with its own change tracker, like in production.
/// </remarks>
public sealed class SqliteDbContextFactory : IDbContextFactory<WorkshopManagementDBContext>, IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<WorkshopManagementDBContext> _options;

    public SqliteDbContextFactory()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        _options = new DbContextOptionsBuilder<WorkshopManagementDBContext>()
            .UseSqlite(_connection)
            .Options;

        // The migrations are SQL Server specific, so the schema is created from the model instead.
        using var dbContext = CreateDbContext();
        dbContext.Database.EnsureCreated();
    }

    public WorkshopManagementDBContext CreateDbContext()
    {
        return new WorkshopManagementDBContext(_options);
    }

    public void Dispose()
    {
        _connection.Dispose();
    }
}
