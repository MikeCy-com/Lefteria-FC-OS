using Npgsql;

namespace LefteriaFc.Api.Zev;

/// <summary>Independent opt-in and credentials; the database also starts paused.</summary>
public sealed class ZevMonitorSettings
{
    public bool Enabled { get; }
    internal string ConnectionString { get; } = "";

    public ZevMonitorSettings(IConfiguration configuration)
    {
        Enabled=string.Equals(configuration["Zev:MonitorEnabled"],"true",StringComparison.OrdinalIgnoreCase);
        if(!Enabled)return;
        try
        {
            var raw=configuration["Zev:MonitorConnection"];
            if(string.IsNullOrWhiteSpace(raw))throw new ArgumentException();
            var connection=new NpgsqlConnectionStringBuilder(raw);
            if(string.IsNullOrWhiteSpace(connection.Host) || string.IsNullOrWhiteSpace(connection.Database) ||
                string.IsNullOrWhiteSpace(connection.Username) || string.IsNullOrWhiteSpace(connection.Password) ||
                connection.Database is "postgres" or "template0" or "template1")
                throw new ArgumentException();
            connection.Timeout=5;
            connection.CommandTimeout=5;
            connection.MaxPoolSize=2;
            connection.IncludeErrorDetail=false;
            connection.ApplicationName="lefteria-zev-monitor";
            ConnectionString=connection.ConnectionString;
        }
        catch(ArgumentException)
        {
            throw new InvalidOperationException("ZEV monitor requires an explicit dedicated database connection.");
        }
    }
}
