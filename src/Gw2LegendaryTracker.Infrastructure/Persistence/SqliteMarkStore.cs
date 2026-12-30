using Gw2LegendaryTracker.Core.Collections;
using Microsoft.Data.Sqlite;

using System.Numerics;
using System.Runtime.InteropServices;

namespace Gw2LegendaryTracker.Infrastructure.Persistence;

/// <summary>Own marks ("markeer hier", user data) and the markers of imported marker packs.</summary>
public sealed class SqliteMarkStore : IMarkStore
{
    private readonly SqliteDatabase _database;

    public SqliteMarkStore(SqliteDatabase database) => _database = database;

    public async Task<IReadOnlyList<OwnMark>> LoadOwnMarksAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await _database.OpenAsync(cancellationToken).ConfigureAwait(false);
        return await Sql.ReadAsync(connection,
            "SELECT achievement_id, bit, map_id, x, height, z, created_utc FROM own_mark ORDER BY achievement_id, bit;",
            r => new OwnMark(r.GetInt32(0), r.GetInt32(1), r.GetInt32(2), r.GetDouble(3), r.GetDouble(4), r.GetDouble(5), Sql.ParseDate(r.GetString(6))),
            cancellationToken).ConfigureAwait(false);
    }

    public async Task SetOwnMarkAsync(OwnMark mark, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(mark);
        await using var connection = await _database.OpenAsync(cancellationToken).ConfigureAwait(false);
        await Sql.ExecuteAsync(connection, null, """
            INSERT INTO own_mark (achievement_id, bit, map_id, x, height, z, created_utc) VALUES ($id, $bit, $map, $x, $h, $z, $at)
            ON CONFLICT(achievement_id, bit) DO UPDATE SET
                map_id = excluded.map_id, x = excluded.x, height = excluded.height, z = excluded.z, created_utc = excluded.created_utc;
            """, cancellationToken,
            ("$id", mark.AchievementId), ("$bit", mark.Bit), ("$map", mark.MapId), ("$x", mark.XMeters), ("$h", mark.Height), ("$z", mark.ZMeters),
            ("$at", Sql.Date(mark.CreatedUtc))).ConfigureAwait(false);
    }

    public async Task RemoveOwnMarkAsync(int achievementId, int bit, CancellationToken cancellationToken = default)
    {
        await using var connection = await _database.OpenAsync(cancellationToken).ConfigureAwait(false);
        await Sql.ExecuteAsync(connection, null, "DELETE FROM own_mark WHERE achievement_id = $id AND bit = $bit;", cancellationToken,
            ("$id", achievementId), ("$bit", bit)).ConfigureAwait(false);
    }

    public async Task ReplaceOwnMarksAsync(IReadOnlyCollection<OwnMark> marks, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(marks);
        await using var connection = await _database.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await Sql.ExecuteAsync(connection, transaction, "DELETE FROM own_mark;", cancellationToken).ConfigureAwait(false);
        await Sql.InsertAllAsync(connection, transaction,
            "INSERT OR REPLACE INTO own_mark (achievement_id, bit, map_id, x, height, z, created_utc) VALUES ($id, $bit, $map, $x, $h, $z, $at);",
            marks, m => [m.AchievementId, m.Bit, m.MapId, m.XMeters, m.Height, m.ZMeters, Sql.Date(m.CreatedUtc)],
            cancellationToken, "$id", "$bit", "$map", "$x", "$h", "$z", "$at").ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<PackMarker>> LoadPackMarkersAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await _database.OpenAsync(cancellationToken).ConfigureAwait(false);
        return await Sql.ReadAsync(connection,
            "SELECT pack, achievement_id, bit, map_id, x, height, z, trail FROM pack_marker ORDER BY pack, achievement_id, bit, rowid;",
            r => new PackMarker(r.GetString(0), r.GetInt32(1), r.GetInt32(2), r.GetInt32(3), r.GetDouble(4), r.GetDouble(5), r.GetDouble(6))
            {
                Trail = r.IsDBNull(7) ? null : MemoryMarshal.Cast<byte, Vector3>(r.GetFieldValue<byte[]>(7).AsSpan()).ToArray(),
            },
            cancellationToken).ConfigureAwait(false);
    }

    public async Task ReplacePackAsync(string pack, IReadOnlyCollection<PackMarker> markers, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pack);
        ArgumentNullException.ThrowIfNull(markers);
        await using var connection = await _database.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await Sql.ExecuteAsync(connection, transaction, "DELETE FROM pack_marker WHERE pack = $pack;", cancellationToken, ("$pack", pack)).ConfigureAwait(false);
        await Sql.InsertAllAsync(connection, transaction,
            "INSERT INTO pack_marker (pack, achievement_id, bit, map_id, x, height, z, trail) VALUES ($pack, $id, $bit, $map, $x, $h, $z, $trail);",
            markers, m => [pack, m.AchievementId, m.Bit, m.MapId, m.XMeters, m.Height, m.ZMeters,
                m.Trail is null ? null : MemoryMarshal.AsBytes(m.Trail.ToArray().AsSpan()).ToArray()],
            cancellationToken, "$pack", "$id", "$bit", "$map", "$x", "$h", "$z", "$trail").ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task RemovePackAsync(string pack, CancellationToken cancellationToken = default)
    {
        await using var connection = await _database.OpenAsync(cancellationToken).ConfigureAwait(false);
        await Sql.ExecuteAsync(connection, null, "DELETE FROM pack_marker WHERE pack = $pack;", cancellationToken, ("$pack", pack)).ConfigureAwait(false);
    }
}
