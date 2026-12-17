
using AssetManagement.Repositories.IRepos.IDbChecker;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace AssetManagement.Repositories.Repos.DbChecker
{
    public class DbChecker(ILogger<DbChecker> logger) : IDbChecker
    {
        private readonly ILogger<DbChecker> _logger = logger;

        public async Task<bool> IsDbConnectedAsync(string connectionString)
        {
            try
            {
                await using var connection = new NpgsqlConnection(connectionString);
                await connection.OpenAsync();
                return true;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Database connection failed.");
                return false;
            }
        }
    }
}