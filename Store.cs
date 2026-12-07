using System;
using System.Data;
using System.Data.SqlClient;
using System.IO;
using System.Security.Cryptography;

namespace Shop;

internal sealed partial class Store
{
    internal static readonly string Root = AppContext.BaseDirectory;
    internal static string ImageDirectory => Path.Combine(Root, "images");
    private readonly string connectionString;

    internal Store()
    {
        string? configured = Environment.GetEnvironmentVariable("VELO_SQL_CONNECTION");
        connectionString = string.IsNullOrWhiteSpace(configured)
            ? new SqlConnectionStringBuilder
            {
                DataSource = @"localhost\SQLEXPRESS",
                InitialCatalog = Setup.Database,
                IntegratedSecurity = true,
                Encrypt = true
            }.ToString()
            : configured;
        using var connection = Open();
        using var check = Command(connection, "SELECT TOP (1) Id FROM dbo.Products");
        check.ExecuteScalar();
    }

    private SqlConnection Open()
    {
        var connection = new SqlConnection(connectionString);
        connection.Open();
        return connection;
    }

    private static SqlCommand Command(SqlConnection connection, string sql,
        params (string Key, object? Value)[] parameters)
    {
        var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (key, value) in parameters)
            command.Parameters.AddWithValue(key, value ?? DBNull.Value);
        return command;
    }

    internal DataTable Read(string sql, params (string, object?)[] parameters)
    {
        using var connection = Open();
        using var command = Command(connection, sql, parameters);
        using var reader = command.ExecuteReader();
        var table = new DataTable();
        for (int i = 0; i < reader.FieldCount; i++)
            table.Columns.Add(reader.GetName(i), typeof(object));
        while (reader.Read())
        {
            var values = new object[reader.FieldCount];
            reader.GetValues(values);
            table.Rows.Add(values);
        }
        return table;
    }

    internal void Write(string sql, params (string, object?)[] parameters)
    {
        using var connection = Open();
        using var command = Command(connection, sql, parameters);
        command.ExecuteNonQuery();
    }

    internal (int Role, string Name)? Login(string login, string password)
    {
        var rows = Read("SELECT RoleId, FullName, Salt, PasswordHash FROM dbo.Users WHERE Login=@login",
            ("@login", login.Trim())).Rows;
        if (rows.Count == 0)
            return null;
        var row = rows[0];
        var hash = Rfc2898DeriveBytes.Pbkdf2(password, Convert.FromHexString((string)row["Salt"]),
            100000, HashAlgorithmName.SHA256, 32);
        if (!CryptographicOperations.FixedTimeEquals(hash, Convert.FromHexString((string)row["PasswordHash"])))
            return null;
        return (Convert.ToInt32(row["RoleId"]), (string)row["FullName"]);
    }

    internal const string ProductQuery = """
        SELECT p.*, c.Name Category, s.Name Supplier, m.Name Manufacturer, u.Name Unit
        FROM dbo.Products p
        JOIN dbo.Categories c ON c.Id=p.CategoryId
        JOIN dbo.Suppliers s ON s.Id=p.SupplierId
        JOIN dbo.Manufacturers m ON m.Id=p.ManufacturerId
        JOIN dbo.Units u ON u.Id=p.UnitId
        """;
}