using Ithaca.Application.Realtime;

namespace Ithaca.Api.Hubs;

/// <summary>
/// Tracks which SignalR connections are currently in each room's group, keyed by <c>(roomId, memberId)</c>, so
/// leaving a room or closing it evicts open connections immediately (issue #40), and when a member's last connection
/// closed, so a member who stays away leaves (<see cref="IRoomPresence"/>, ADR-0042). In-memory, valid for a single
/// instance (ADR-0016).
/// </summary>
internal sealed class RoomConnectionRegistry(TimeProvider time) : IRoomPresence
{
    private readonly Lock _gate = new();
    private readonly Dictionary<(Guid RoomId, Guid MemberId), HashSet<string>> _byMember = [];
    private readonly Dictionary<string, HashSet<(Guid RoomId, Guid MemberId)>> _byConnection = new(StringComparer.Ordinal);

    /// <summary>When each member's last connection in a room closed; cleared when they leave or the room closes.</summary>
    private readonly Dictionary<(Guid RoomId, Guid MemberId), DateTimeOffset> _disconnectedAt = [];

    public DateTimeOffset TrackingSince { get; } = time.GetUtcNow();

    public MemberPresence PresenceOf(Guid roomId, Guid memberId)
    {
        lock (_gate)
        {
            var key = (roomId, memberId);
            return _byMember.ContainsKey(key)
                ? new MemberPresence(Connected: true, LastDisconnectedAt: null)
                : new MemberPresence(Connected: false, _disconnectedAt.TryGetValue(key, out var at) ? at : null);
        }
    }

    public void Add(string connectionId, Guid roomId, Guid memberId)
    {
        lock (_gate)
        {
            var key = (roomId, memberId);
            if (!_byMember.TryGetValue(key, out var connections))
            {
                connections = new HashSet<string>(StringComparer.Ordinal);
                _byMember[key] = connections;
            }

            connections.Add(connectionId);
            _disconnectedAt.Remove(key);

            if (!_byConnection.TryGetValue(connectionId, out var rooms))
            {
                rooms = [];
                _byConnection[connectionId] = rooms;
            }

            rooms.Add(key);
        }
    }

    public void Remove(string connectionId, Guid roomId)
    {
        lock (_gate)
        {
            if (!_byConnection.TryGetValue(connectionId, out var keys))
            {
                return;
            }

            List<(Guid RoomId, Guid MemberId)>? removed = null;
            foreach (var key in keys)
            {
                if (key.RoomId == roomId)
                {
                    (removed ??= []).Add(key);
                }
            }

            if (removed is null)
            {
                return;
            }

            foreach (var key in removed)
            {
                keys.Remove(key);
                RemoveMemberConnectionLocked(key, connectionId);
            }

            if (keys.Count == 0)
            {
                _byConnection.Remove(connectionId);
            }
        }
    }

    public void RemoveConnection(string connectionId)
    {
        lock (_gate)
        {
            if (!_byConnection.Remove(connectionId, out var keys))
            {
                return;
            }

            foreach (var key in keys)
            {
                RemoveMemberConnectionLocked(key, connectionId);
            }
        }
    }

    public string[] TakeMemberConnections(Guid roomId, Guid memberId)
    {
        lock (_gate)
        {
            var key = (roomId, memberId);
            _disconnectedAt.Remove(key);
            if (!_byMember.Remove(key, out var connections))
            {
                return [];
            }

            foreach (var connectionId in connections)
            {
                RemoveConnectionKeyLocked(connectionId, key);
            }

            return [.. connections];
        }
    }

    public string[] TakeRoomConnections(Guid roomId)
    {
        lock (_gate)
        {
            foreach (var key in _disconnectedAt.Keys.Where(k => k.RoomId == roomId).ToList())
            {
                _disconnectedAt.Remove(key);
            }

            List<(Guid RoomId, Guid MemberId)>? keys = null;
            foreach (var key in _byMember.Keys)
            {
                if (key.RoomId == roomId)
                {
                    (keys ??= []).Add(key);
                }
            }

            if (keys is null)
            {
                return [];
            }

            var evicted = new HashSet<string>(StringComparer.Ordinal);
            foreach (var key in keys)
            {
                if (!_byMember.Remove(key, out var connections))
                {
                    continue;
                }

                foreach (var connectionId in connections)
                {
                    evicted.Add(connectionId);
                    RemoveConnectionKeyLocked(connectionId, key);
                }
            }

            return [.. evicted];
        }
    }

    private void RemoveMemberConnectionLocked((Guid RoomId, Guid MemberId) key, string connectionId)
    {
        if (_byMember.TryGetValue(key, out var connections))
        {
            connections.Remove(connectionId);
            if (connections.Count == 0)
            {
                // The member's last connection in this room closed: away from now on, until one opens again.
                _byMember.Remove(key);
                _disconnectedAt[key] = time.GetUtcNow();
            }
        }
    }

    private void RemoveConnectionKeyLocked(string connectionId, (Guid RoomId, Guid MemberId) key)
    {
        if (_byConnection.TryGetValue(connectionId, out var keys))
        {
            keys.Remove(key);
            if (keys.Count == 0)
            {
                _byConnection.Remove(connectionId);
            }
        }
    }
}
