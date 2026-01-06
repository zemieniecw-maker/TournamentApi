namespace TournamentApi.Models;

public sealed class Tournament
{
    public int Id { get; set; }
    public string Name { get; set; } = default!;
    public DateTime StartDate { get; set; }
    public string Status { get; set; } = "Draft"; // Draft, Started, Finished

    public int? BracketId { get; set; }
    public Bracket? Bracket { get; set; }

    public List<TournamentParticipant> Participants { get; set; } = new();
}
