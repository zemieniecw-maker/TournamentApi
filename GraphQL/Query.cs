using System.Security.Claims;
using HotChocolate.Authorization;
using Microsoft.EntityFrameworkCore;
using TournamentApi.Data;
using TournamentApi.Models;

namespace TournamentApi.GraphQL;

public sealed class Query
{
    [Authorize]
    public async Task<List<Match>> MyMatches(
        ClaimsPrincipal claims,
        AppDbContext db,
        CancellationToken ct)
    {
        var sub = claims.FindFirstValue(ClaimTypes.NameIdentifier)
                  ?? claims.FindFirstValue("sub");

        if (!int.TryParse(sub, out var userId))
            throw new GraphQLException("Invalid token subject.");

        return await db.Matches
            .Include(m => m.Player1)
            .Include(m => m.Player2)
            .Include(m => m.Winner)
            .Where(m => m.Player1Id == userId || m.Player2Id == userId)
            .OrderBy(m => m.Round)
            .ThenBy(m => m.Id)
            .ToListAsync(ct);
    }
}