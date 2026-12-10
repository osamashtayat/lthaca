using Ithaca.Application.Common;
using Ithaca.Domain.Imports;
using Microsoft.EntityFrameworkCore;

namespace Ithaca.Application.Imports;

/// <summary>
/// Job rule 6 (api-contract.md §13), its one home: only a user's latest import keeps its not-found list; older ones keep
/// their counts. Used when an import starts (<see cref="ImportService"/>) and when imports move to an account (ADR-0039).
/// </summary>
public static class ImportNotFoundLists
{
    /// <summary>Empties the lists of the user's other imports that are finished (an active one still needs its rows).</summary>
    public static async Task KeepOnlyAsync(IAppDbContext db, Guid userId, Guid keptJobId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        var older = db.ImportJobs.Where(j => j.UserId == userId && j.Id != keptJobId
            && j.Status != ImportStatus.Queued && j.Status != ImportStatus.Running);
        await db.ImportItems.Where(i => older.Any(j => j.Id == i.ImportJobId)).ExecuteDeleteAsync(ct);
        await older.Where(j => j.NotFoundListKept).ExecuteUpdateAsync(s => s.SetProperty(j => j.NotFoundListKept, false), ct);
    }
}
