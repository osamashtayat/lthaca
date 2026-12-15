using System.ComponentModel.DataAnnotations;
using Ithaca.Application.Common;

namespace Ithaca.Application.Rooms;

/// <summary><c>Rooms</c> section: when a member without a live connection counts as away and leaves (ADR-0042).</summary>
public sealed class RoomPresenceOptions : IConfigSection
{
    public static string SectionName => "Rooms";

    /// <summary>The background sweep runs (default true). Tests switch it off and call the sweep themselves.</summary>
    public bool SweepEnabled { get; init; } = true;

    /// <summary>How long a member may have no live hub connection before they leave the room (ADR-0042: 3 minutes).</summary>
    [Range(typeof(TimeSpan), "00:00:10", "1.00:00:00")]
    public TimeSpan AwayAfter { get; init; } = TimeSpan.FromMinutes(3);

    /// <summary>How often the sweep looks for away members (default 30 seconds).</summary>
    [Range(typeof(TimeSpan), "00:00:01", "01:00:00")]
    public TimeSpan SweepInterval { get; init; } = TimeSpan.FromSeconds(30);
}
