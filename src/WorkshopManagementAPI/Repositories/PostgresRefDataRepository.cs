namespace Pitstop.WorkshopManagementAPI.Repositories;

using Pitstop.WorkshopManagementAPI.Repositories.Model;

/// <summary>
/// Reads the customers and vehicles from the WorkshopManagement database, which the WorkshopManagementEventHandler
/// creates and fills. Its tables and columns have lowercase names; the unquoted PascalCase names in the SQL below
/// fold to lowercase, and Dapper maps the columns to the properties case-insensitively.
/// </summary>
public class PostgresRefDataRepository : IVehicleRepository, ICustomerRepository
{
    private readonly string _connectionString;

    public PostgresRefDataRepository(string connectionString)
    {
        _connectionString = connectionString;
    }

    public async Task<IEnumerable<Customer>> GetCustomersAsync()
    {
        List<Customer> customers = new List<Customer>();
        using (NpgsqlConnection conn = new NpgsqlConnection(_connectionString))
        {
            try
            {
                var customersSelection = await conn.QueryAsync<Customer>("select * from Customer");

                if (customersSelection != null)
                {
                    customers.AddRange(customersSelection);
                }
            }
            catch (PostgresException ex) when (IsDatabaseMissing(ex))
            {
                throw CreateDatabaseNotCreatedException(ex);
            }
        }

        return customers;
    }


    public async Task<IEnumerable<Model.Vehicle>> GetVehiclesAsync()
    {
        List<Vehicle> vehicles = new List<Vehicle>();
        using (NpgsqlConnection conn = new NpgsqlConnection(_connectionString))
        {
            try
            {
                var vehicleSelection = await conn.QueryAsync<Vehicle>("select * from Vehicle");

                if (vehicleSelection != null)
                {
                    vehicles.AddRange(vehicleSelection);
                }
            }
            catch (PostgresException ex) when (IsDatabaseMissing(ex))
            {
                throw CreateDatabaseNotCreatedException(ex);
            }
        }

        return vehicles;
    }

    public async Task<Vehicle> GetVehicleAsync(string licenseNumber)
    {
        using (NpgsqlConnection conn = new NpgsqlConnection(_connectionString))
        {
            try
            {
                return await conn.QueryFirstOrDefaultAsync<Vehicle>("select * from Vehicle where LicenseNumber = @LicenseNumber",
                    new { LicenseNumber = licenseNumber });
            }
            catch (PostgresException ex) when (IsDatabaseMissing(ex))
            {
                throw CreateDatabaseNotCreatedException(ex);
            }
        }
    }

    public async Task<Customer> GetCustomerAsync(string customerId)
    {
        using (NpgsqlConnection conn = new NpgsqlConnection(_connectionString))
        {
            try
            {
                return await conn.QueryFirstOrDefaultAsync<Customer>("select * from Customer where CustomerId = @CustomerId",
                    new { CustomerId = customerId });
            }
            catch (PostgresException ex) when (IsDatabaseMissing(ex))
            {
                throw CreateDatabaseNotCreatedException(ex);
            }
        }
    }

    // Opening a connection to a database that doesn't exist fails with 'invalid catalog name' (3D000).
    // Other errors are not caught and keep their original stack trace.
    private static bool IsDatabaseMissing(PostgresException ex)
    {
        return ex.SqlState == PostgresErrorCodes.InvalidCatalogName;
    }

    private static DatabaseNotCreatedException CreateDatabaseNotCreatedException(PostgresException ex)
    {
        return new DatabaseNotCreatedException(
            "WorkshopManagement database not found. This database is automatically created by the WorkshopManagementEventHandler. Run this service first.",
            ex);
    }
}
