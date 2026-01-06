using System.Text.RegularExpressions;

namespace TournamentApi.Models;

public sealed class User
{
    public int Id { get; set; }
    public string FirstName { get; set; } = default!;
    public string LastName { get; set; } = default!;
    public string Email { get; set; } = default!;
    public string PasswordHash { get; set; } = default!;

    public List<Match> MatchesAsPlayer1 { get; set; } = new();
    public List<Match> MatchesAsPlayer2 { get; set; } = new();
    public List<Match> MatchesWon { get; set; } = new();

    public List<TournamentParticipant> TournamentParticipants { get; set; } = new();
}