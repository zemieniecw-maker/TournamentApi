using System.Text.RegularExpressions;

namespace TournamentApi.Models;

public sealed class Bracket
{
    public int Id { get; set; }
    public int TournamentId { get; set; }
    public Tournament Tournament { get; set; } = default!;

    public List<Match> Matches { get; set; } = new();
}