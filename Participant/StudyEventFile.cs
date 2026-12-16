using System.Text.Json;
using System.Threading.Channels;
using Microsoft.Data.Sqlite;
using OpenStudyKit.Collectors;

namespace Participant;

internal static class StudyEventFile
{
    public static async Task WriteAsync(string destination, string path, ChannelReader<CollectorEvent> events,
        TaskCompletionSource ready, Task<bool> record)
    {
        try
        {
            if (destination == "Sqlite")
                await WriteSqliteAsync(path, events, ready, record).ConfigureAwait(false);
            else
                await WriteCsvAsync(path, events, ready, record).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            ready.TrySetException(error);
            throw;
        }
    }

    private static async Task WriteCsvAsync(string path, ChannelReader<CollectorEvent> events,
        TaskCompletionSource ready, Task<bool> record)
    {
        await using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read, 4096, useAsync: true);
        await using var writer = new StreamWriter(file);
        await writer.WriteLineAsync("collectorId,eventType,timestamp,data").ConfigureAwait(false);
        await writer.FlushAsync().ConfigureAwait(false);
        ready.SetResult();
        if (!await record.ConfigureAwait(false)) return;
        while (await events.WaitToReadAsync().ConfigureAwait(false))
        {
            for (var i = 0; i < 128 && events.TryRead(out var item); i++)
            {
                var data = JsonSerializer.Serialize(item.Data).Replace("\"", "\"\"");
                await writer.WriteLineAsync($"{item.CollectorId},{item.EventType},{item.Timestamp:O},\"{data}\"").ConfigureAwait(false);
            }
            await writer.FlushAsync().ConfigureAwait(false);
        }
    }

    private static async Task WriteSqliteAsync(string path, ChannelReader<CollectorEvent> events,
        TaskCompletionSource ready, Task<bool> record)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path, Pooling = false
        }.ToString());
        connection.Open();
        using var schema = connection.CreateCommand();
        schema.CommandText = "CREATE TABLE events (collectorId TEXT NOT NULL, eventType TEXT NOT NULL, timestamp TEXT NOT NULL, data TEXT NOT NULL)";
        schema.ExecuteNonQuery();
        using var insert = connection.CreateCommand();
        insert.CommandText = "INSERT INTO events VALUES ($collector, $type, $timestamp, $data)";
        var collector = insert.Parameters.Add("$collector", SqliteType.Text);
        var type = insert.Parameters.Add("$type", SqliteType.Text);
        var timestamp = insert.Parameters.Add("$timestamp", SqliteType.Text);
        var data = insert.Parameters.Add("$data", SqliteType.Text);
        ready.SetResult();
        if (!await record.ConfigureAwait(false)) return;
        while (await events.WaitToReadAsync().ConfigureAwait(false))
        {
            using var transaction = connection.BeginTransaction();
            insert.Transaction = transaction;
            for (var i = 0; i < 128 && events.TryRead(out var item); i++)
            {
                collector.Value = item.CollectorId;
                type.Value = item.EventType;
                timestamp.Value = item.Timestamp.ToString("O");
                data.Value = JsonSerializer.Serialize(item.Data);
                insert.ExecuteNonQuery();
            }
            transaction.Commit();
        }
    }
}
