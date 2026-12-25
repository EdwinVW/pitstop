using Microsoft.EntityFrameworkCore.Metadata;

namespace Pitstop.CustomerManagementAPI.UnitTests;

/// <summary>
/// Tests on the PostgreSQL model of the CustomerManagementDBContext.
/// The model is built with the Npgsql provider; no database connection is needed for that.
/// </summary>
[TestClass]
public class CustomerManagementDBContextTests
{
    private const string TIMESTAMP_WITH_TIME_ZONE = "timestamp with time zone";

    [TestMethod]
    public void Model_Should_Use_Lowercase_Table_Names()
    {
        // arrange
        using var dbContext = CreatePostgresContext();

        // act
        string[] tableNames = dbContext.Model.GetRelationalModel().Tables.Select(t => t.Name).ToArray();

        // assert
        CollectionAssert.AreEquivalent(new[] { "customer", "outboxmessage" }, tableNames);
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
    }

    [TestMethod]
    public void OutboxMessage_CreatedAt_Should_Be_Mapped_To_Timestamp_With_Time_Zone()
    {
        // arrange: CreatedAt is set with DateTime.UtcNow (Kind=Utc)
        using var dbContext = CreatePostgresContext();

        // act
        string storeType = GetStoreType(dbContext, "outboxmessage", "createdat");

        // assert
        Assert.AreEqual(TIMESTAMP_WITH_TIME_ZONE, storeType);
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

    private static CustomerManagementDBContext CreatePostgresContext()
    {
        var options = new DbContextOptionsBuilder<CustomerManagementDBContext>().UseNpgsql("Host=unused").Options;
        return new CustomerManagementDBContext(options);
    }
}
