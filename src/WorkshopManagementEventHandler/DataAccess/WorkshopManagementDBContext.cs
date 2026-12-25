using Microsoft.EntityFrameworkCore.Metadata;

namespace Pitstop.WorkshopManagementEventHandler.DataAccess;

public class WorkshopManagementDBContext : DbContext
{
    private const string TIMESTAMP_WITHOUT_TIME_ZONE = "timestamp without time zone";

    public WorkshopManagementDBContext()
    { }

    public WorkshopManagementDBContext(DbContextOptions<WorkshopManagementDBContext> options) : base(options)
    { }

    public DbSet<Vehicle> Vehicles { get; set; }
    public DbSet<Customer> Customers { get; set; }
    public DbSet<MaintenanceJob> MaintenanceJobs { get; set; }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.Entity<Vehicle>().HasKey(entity => entity.LicenseNumber);
        builder.Entity<Vehicle>().ToTable("Vehicle");

        builder.Entity<Customer>().HasKey(entity => entity.CustomerId);
        builder.Entity<Customer>().ToTable("Customer");

        builder.Entity<MaintenanceJob>().HasKey(entity => entity.Id);
        builder.Entity<MaintenanceJob>().ToTable("MaintenanceJob");
        // The start/end times and the planning date of a job are workshop wall-clock times (Kind=Unspecified, as
        // planned in the WebApp), so they keep the default mapping to timestamp without time zone.

        base.OnModelCreating(builder);

        UseLowercaseNames(builder);
    }

    /// <summary>
    /// <c>DateTime</c> properties are mapped to <c>timestamp without time zone</c> by default. Npgsql only writes a
    /// <c>DateTime</c> with <c>Kind=Utc</c> to <c>timestamp with time zone</c> and any other <c>Kind</c> to
    /// <c>timestamp without time zone</c> (a mismatch throws), so every column states which of the two it holds:
    /// wall-clock times use the default, UTC instants are mapped to <c>timestamp with time zone</c> explicitly.
    /// </summary>
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<DateTime>().HaveColumnType(TIMESTAMP_WITHOUT_TIME_ZONE);
        configurationBuilder.Properties<DateTime?>().HaveColumnType(TIMESTAMP_WITHOUT_TIME_ZONE);
    }

    /// <summary>
    /// Use lowercase names (without separators) for all tables, columns, keys, foreign keys and indexes.
    /// EF Core quotes names in its SQL, PostgreSQL folds unquoted names in hand-written SQL to lowercase:
    /// with lowercase names, both <c>"customer"</c> and <c>select * from Customer</c> refer to the same table.
    /// </summary>
    /// <remarks>
    /// Every service has its own copy of this method on purpose: each service owns its persistence.
    /// </remarks>
    private static void UseLowercaseNames(ModelBuilder builder)
    {
        foreach (IMutableEntityType entityType in builder.Model.GetEntityTypes())
        {
            // The table name goes first: the default key, foreign key and index names are derived from it.
            entityType.SetTableName(entityType.GetTableName().ToLowerInvariant());

            foreach (IMutableProperty property in entityType.GetProperties())
            {
                property.SetColumnName(property.GetColumnName().ToLowerInvariant());
            }
            foreach (IMutableKey key in entityType.GetKeys())
            {
                key.SetName(key.GetName().ToLowerInvariant());
            }
            foreach (IMutableForeignKey foreignKey in entityType.GetForeignKeys())
            {
                foreignKey.SetConstraintName(foreignKey.GetConstraintName().ToLowerInvariant());
            }
            foreach (IMutableIndex index in entityType.GetIndexes())
            {
                index.SetDatabaseName(index.GetDatabaseName().ToLowerInvariant());
            }
        }
    }
}