using Microsoft.EntityFrameworkCore.Metadata;

namespace Pitstop.WorkshopManagementEventHandler.UnitTests;

/// <summary>
/// Tests on the PostgreSQL model of the WorkshopManagementDBContext.
/// The model is built with the Npgsql provider; no database connection is needed for that.
/// </summary>
[TestClass]
public class WorkshopManagementDBContextTests
{
    private const string TIMESTAMP_WITHOUT_TIME_ZONE = "timestamp without time zone";

    [TestMethod]
    public void Model_Should_Use_Lowercase_Table_Names()
    {
        // arrange
        using var dbContext = CreatePostgresContext();

        // act
        string[] tableNames = dbContext.Model.GetRelationalModel().Tables.Select(t => t.Name).ToArray();

        // assert
        CollectionAssert.AreEquivalent(new[] { "customer", "vehicle", "maintenancejob" }, tableNames);
    }

    [TestMethod]
    public void Model_Should_Use_Lowercase_Column_Key_And_Index_Names()
    {
        // arrange
        using var dbContext = CreatePostgresContext();

        // act
        IRelationalModel model = dbContext.Model.GetRelationalModel();

        // assert
        foreach (ITable table in model.Tables)
        {
            foreach (IColumn column in table.Columns)
            {
                AssertLowercase(column.Name);
            }
            AssertLowercase(table.PrimaryKey.Name);
            foreach (IForeignKeyConstraint foreignKey in table.ForeignKeyConstraints)
            {
                AssertLowercase(foreignKey.Name);
            }
            foreach (ITableIndex index in table.Indexes)
            {
                AssertLowercase(index.Name);
            }
        }

        // the foreign key column of MaintenanceJob.Vehicle is read by WorkshopManagementAPI with unquoted SQL
        Assert.IsNotNull(model.FindTable("maintenancejob", null).FindColumn("vehiclelicensenumber"));
    }

    [TestMethod]
    [DataRow("starttime")]
    [DataRow("endtime")]
    [DataRow("actualstarttime")]
    [DataRow("actualendtime")]
    [DataRow("workshopplanningdate")]
    public void MaintenanceJob_Times_Should_Be_Mapped_To_Timestamp_Without_Time_Zone(string columnName)
    {
        // arrange: the times are workshop wall-clock times (Kind=Unspecified)
        using var dbContext = CreatePostgresContext();

        // act
        string storeType = GetStoreType(dbContext, "maintenancejob", columnName);

        // assert
        Assert.AreEqual(TIMESTAMP_WITHOUT_TIME_ZONE, storeType);
    }

    private static void AssertLowercase(string name)
    {
        Assert.AreEqual(name.ToLowerInvariant(), name, $"Name '{name}' must be lowercase.");
    }

    private static string GetStoreType(DbContext dbContext, string tableName, string columnName)
    {
        ITable table = dbContext.Model.GetRelationalModel().FindTable(tableName, null);
        Assert.IsNotNull(table, $"Table '{tableName}' not found.");
        IColumn column = table.FindColumn(columnName);
        Assert.IsNotNull(column, $"Column '{columnName}' not found in table '{tableName}'.");
        return column.StoreType;
    }

    private static WorkshopManagementDBContext CreatePostgresContext()
    {
        var options = new DbContextOptionsBuilder<WorkshopManagementDBContext>().UseNpgsql("Host=unused").Options;
        return new WorkshopManagementDBContext(options);
    }
}
