using Microsoft.Data.SqlClient;

namespace AmbulanceRush.Data;

/// <summary>
/// Small ADO.NET helper shared by the whole team.
/// ALWAYS pass values as SqlParameter (never glue user input into the SQL text),
/// otherwise the site is open to SQL injection.
/// </summary>
public class Db
{
    private readonly string _connectionString;

    public Db(IConfiguration config)
    {
        _connectionString = config.GetConnectionString("Default")
            ?? throw new InvalidOperationException("Connection string 'Default' is missing in appsettings.json");
    }

    /// <summary>Opens a connection. Use this when you need a transaction (for example bed reservation).</summary>
    public SqlConnection Open()
    {
        var con = new SqlConnection(_connectionString);
        con.Open();
        return con;
    }

    /// <summary>Runs a SELECT and turns every row into an object using the map function.</summary>
    public List<T> Query<T>(string sql, Func<SqlDataReader, T> map, params SqlParameter[] parameters)
    {
        var list = new List<T>();
        using var con = Open();
        using var cmd = new SqlCommand(sql, con);
        cmd.Parameters.AddRange(parameters);
        using var reader = cmd.ExecuteReader();
        while (reader.Read()) list.Add(map(reader));
        return list;
    }

    /// <summary>Runs INSERT / UPDATE / DELETE. Returns the number of rows changed.</summary>
    public int Execute(string sql, params SqlParameter[] parameters)
    {
        using var con = Open();
        using var cmd = new SqlCommand(sql, con);
        cmd.Parameters.AddRange(parameters);
        return cmd.ExecuteNonQuery();
    }

    /// <summary>Runs a query that returns one value (for example COUNT(*) or SCOPE_IDENTITY()).</summary>
    public object? Scalar(string sql, params SqlParameter[] parameters)
    {
        using var con = Open();
        using var cmd = new SqlCommand(sql, con);
        cmd.Parameters.AddRange(parameters);
        var result = cmd.ExecuteScalar();
        return result == DBNull.Value ? null : result;
    }
}
