using Microsoft.Data.Sqlite;

namespace Ppapd.Daemon;

/// <summary>SQL on a connection with its values bound by name, never written into the text.</summary>
internal static class SqliteCommands
{
    /// <summary>A command for <paramref name="sql"/> with each of <paramref name="parameters"/> bound; the caller disposes it.</summary>
    public static SqliteCommand Command(this SqliteConnection connection, string sql, params (string Name, object Value)[] parameters)
    {
        var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }
        return command;
    }

    /// <summary>Runs <paramref name="sql"/>, which returns no rows, with each of <paramref name="parameters"/> bound.</summary>
    public static void Execute(this SqliteConnection connection, string sql, params (string Name, object Value)[] parameters)
    {
        using var command = connection.Command(sql, parameters);
        command.ExecuteNonQuery();
    }
}
