using APRSlocus.Core.Aprs;
using APRSlocus.Core.Messaging;
using Microsoft.Data.Sqlite;

namespace APRSlocus.Core.Storage;

/// <summary>SQLite 持久化：消息历史、收藏台站、台站备注。WAL 模式，低延迟。</summary>
public sealed class AprsDatabase : IDisposable
{
    private readonly string _connectionString;
    private readonly object _sync = new();

    public AprsDatabase(string path)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared,
            Pooling = true
        }.ToString();
        Initialize();
    }

    private SqliteConnection Open()
    {
        var conn = new SqliteConnection(_connectionString);
        conn.Open();
        return conn;
    }

    private void Initialize()
    {
        lock (_sync)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                PRAGMA journal_mode=WAL;
                PRAGMA synchronous=NORMAL;
                CREATE TABLE IF NOT EXISTS messages (
                    id TEXT NOT NULL,
                    peer TEXT NOT NULL,
                    from_call TEXT NOT NULL,
                    to_call TEXT NOT NULL,
                    text TEXT NOT NULL,
                    time_utc TEXT NOT NULL,
                    direction INTEGER NOT NULL,
                    delivery INTEGER NOT NULL,
                    channel INTEGER NOT NULL,
                    raw TEXT NULL,
                    is_group INTEGER NOT NULL DEFAULT 0,
                    created_at TEXT NOT NULL DEFAULT (datetime('now')),
                    PRIMARY KEY (id, time_utc, direction)
                );
                CREATE INDEX IF NOT EXISTS idx_messages_time ON messages(time_utc DESC);
                CREATE INDEX IF NOT EXISTS idx_messages_peer ON messages(peer, time_utc DESC);
                CREATE TABLE IF NOT EXISTS favorites (
                    call TEXT PRIMARY KEY,
                    note TEXT NULL,
                    created_at TEXT NOT NULL
                );
                CREATE TABLE IF NOT EXISTS station_notes (
                    call TEXT PRIMARY KEY,
                    note TEXT NOT NULL
                );
                """;
            cmd.ExecuteNonQuery();
        }
    }

    public void AddMessage(ChatMessage m)
    {
        try
        {
            lock (_sync)
            {
                using var conn = Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = """
                    INSERT OR REPLACE INTO messages
                    (id, peer, from_call, to_call, text, time_utc, direction, delivery, channel, raw, is_group)
                    VALUES ($id,$peer,$from,$to,$text,$time,$dir,$delivery,$channel,$raw,$group)
                    """;
                cmd.Parameters.AddWithValue("$id", m.Id);
                cmd.Parameters.AddWithValue("$peer", m.Peer);
                cmd.Parameters.AddWithValue("$from", m.From);
                cmd.Parameters.AddWithValue("$to", m.To);
                cmd.Parameters.AddWithValue("$text", m.Text);
                cmd.Parameters.AddWithValue("$time", m.Time.ToString("O"));
                cmd.Parameters.AddWithValue("$dir", (int)m.Direction);
                cmd.Parameters.AddWithValue("$delivery", (int)m.Delivery);
                cmd.Parameters.AddWithValue("$channel", (int)m.Channel);
                cmd.Parameters.AddWithValue("$raw", (object?)m.RawLine ?? DBNull.Value);
                cmd.Parameters.AddWithValue("$group", m.IsGroup ? 1 : 0);
                cmd.ExecuteNonQuery();
            }
        }
        catch { /* 历史记录失败不影响收发 */ }
    }

    public void UpdateMessage(ChatMessage m)
    {
        try
        {
            lock (_sync)
            {
                using var conn = Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "UPDATE messages SET delivery=$delivery WHERE id=$id AND time_utc=$time";
                cmd.Parameters.AddWithValue("$delivery", (int)m.Delivery);
                cmd.Parameters.AddWithValue("$id", m.Id);
                cmd.Parameters.AddWithValue("$time", m.Time.ToString("O"));
                cmd.ExecuteNonQuery();
            }
        }
        catch { }
    }

    public List<ChatMessage> LoadMessages(int limit = 2000)
    {
        var result = new List<ChatMessage>();
        try
        {
            lock (_sync)
            {
                using var conn = Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = """
                    SELECT id, peer, from_call, to_call, text, time_utc, direction, delivery, channel, raw, is_group
                    FROM messages ORDER BY time_utc DESC LIMIT $limit
                    """;
                cmd.Parameters.AddWithValue("$limit", limit);
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    result.Add(new ChatMessage
                    {
                        Id = reader.GetString(0),
                        Peer = reader.GetString(1),
                        From = reader.GetString(2),
                        To = reader.GetString(3),
                        Text = reader.GetString(4),
                        Time = DateTime.Parse(reader.GetString(5)).ToUniversalTime(),
                        Direction = (MessageDirection)reader.GetInt32(6),
                        Delivery = (MessageDelivery)reader.GetInt32(7),
                        Channel = (AprsChannel)reader.GetInt32(8),
                        RawLine = reader.IsDBNull(9) ? null : reader.GetString(9),
                        IsGroup = reader.GetInt32(10) != 0
                    });
                }
            }
        }
        catch { }
        result.Reverse();
        return result;
    }

    public void SetFavorite(string call, bool favorite, string? note = null)
    {
        try
        {
            lock (_sync)
            {
                using var conn = Open();
                using var cmd = conn.CreateCommand();
                if (favorite)
                {
                    cmd.CommandText = """
                        INSERT INTO favorites(call, note, created_at) VALUES($call,$note,$created)
                        ON CONFLICT(call) DO UPDATE SET note=excluded.note
                        """;
                    cmd.Parameters.AddWithValue("$call", call.ToUpperInvariant());
                    cmd.Parameters.AddWithValue("$note", (object?)note ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("$created", DateTime.UtcNow.ToString("O"));
                }
                else
                {
                    cmd.CommandText = "DELETE FROM favorites WHERE call=$call";
                    cmd.Parameters.AddWithValue("$call", call.ToUpperInvariant());
                }
                cmd.ExecuteNonQuery();
            }
        }
        catch { }
    }

    public HashSet<string> LoadFavorites()
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            lock (_sync)
            {
                using var conn = Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT call FROM favorites";
                using var reader = cmd.ExecuteReader();
                while (reader.Read()) set.Add(reader.GetString(0));
            }
        }
        catch { }
        return set;
    }

    public void SaveNote(string call, string note)
    {
        try
        {
            lock (_sync)
            {
                using var conn = Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = """
                    INSERT INTO station_notes(call, note) VALUES($call,$note)
                    ON CONFLICT(call) DO UPDATE SET note=excluded.note
                    """;
                cmd.Parameters.AddWithValue("$call", call.ToUpperInvariant());
                cmd.Parameters.AddWithValue("$note", note);
                cmd.ExecuteNonQuery();
            }
        }
        catch { }
    }

    public string? LoadNote(string call)
    {
        try
        {
            lock (_sync)
            {
                using var conn = Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT note FROM station_notes WHERE call=$call";
                cmd.Parameters.AddWithValue("$call", call.ToUpperInvariant());
                return cmd.ExecuteScalar() as string;
            }
        }
        catch { return null; }
    }

    public void Dispose() { }
}
