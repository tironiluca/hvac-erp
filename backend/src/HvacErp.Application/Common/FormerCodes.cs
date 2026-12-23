using Microsoft.EntityFrameworkCore;

namespace HvacErp.Application.Common;

/// <summary>Finds clients by the code of one that was merged into them.</summary>
internal static class FormerCodes
{
    /// <summary>
    /// The clients that others with <paramref name="term"/> (lower case) in their code became, at most fifty. Asked by itself:
    /// inside the search it would keep Postgres from using the search's indexes.
    /// </summary>
    public static Task<List<int>> ClientsFormerlyAsync(this IAppDbContext context, string term, CancellationToken cancellationToken) =>
        context.ClientFormerCodes.Where(c => c.Code.ToLower().Contains(term)).OrderBy(c => c.Id).Take(50).Select(c => c.ClientId)
            .ToListAsync(cancellationToken);
}
