using System.Security.Claims;
using HotChocolate.Authorization;
using Microsoft.EntityFrameworkCore;
using TournamentApi.Data;
using TournamentApi.Models;
using TournamentApi.Services;

namespace TournamentApi.GraphQL;

public sealed record AuthPayload(string Token);

public sealed class Mutation
{
    // --- Auth ---
    public async Task<User> Register(
        string firstName,
        string lastName,
        string email,
        string password,
        AppDbContext db,
        PasswordHasher hasher,
        CancellationToken ct)
    {
        email = email.Trim().ToLowerInvariant();

        var exists = await db.Users.AnyAsync(u => u.Email == email, ct);
        if (exists) throw new GraphQLException("Email already registered.");

        var user = new User
        {
            FirstName = firstName.Trim(),
            LastName = lastName.Trim(),
            Email = email,
            PasswordHash = hasher.Hash(password)
        };

        db.Users.Add(user);
        await db.SaveChangesAsync(ct);
        return user;
    }

    public async Task<AuthPayload> Login(
        string email,
        string password,
        AppDbContext db,
        PasswordHasher hasher,
        JwtTokenService jwt,
        CancellationToken ct)
    {
        email = email.Trim().ToLowerInvariant();

        var user = await db.Users.SingleOrDefaultAsync(u => u.Email == email, ct);
        if (user is null) throw new GraphQLException("Invalid credentials.");

        if (!hasher.Verify(password, user.PasswordHash))
            throw new GraphQLException("Invalid credentials.");

        var token = jwt.CreateToken(user);
        return new AuthPayload(token);
    }

    // --- Tournament ---
    public async Task<Tournament> CreateTournament(
        string name,
        DateTime startDate,
        AppDbContext db,
        CancellationToken ct)
    {
        var t = new Tournament
        {
            Name = name.Trim(),
            StartDate = startDate,
            Status = "Draft"
        };

        db.Tournaments.Add(t);
        await db.SaveChangesAsync(ct);
        return t;
    }

    // Tournament.addParticipant(user)
    public async Task<Tournament> AddParticipant(
        int tournamentId,
        int userId,
        AppDbContext db,
        CancellationToken ct)
    {
        var tournament = await db.Tournaments
            .Include(t => t.Participants)
            .FirstOrDefaultAsync(t => t.Id == tournamentId, ct)
            ?? throw new GraphQLException("Tournament not found.");

        if (tournament.Status != "Draft")
            throw new GraphQLException("Cannot add participants after tournament start.");

        var userExists = await db.Users.AnyAsync(u => u.Id == userId, ct);
        if (!userExists) throw new GraphQLException("User not found.");

        var already = await db.TournamentParticipants
            .AnyAsync(tp => tp.TournamentId == tournamentId && tp.UserId == userId, ct);

        if (already) return tournament;

        db.TournamentParticipants.Add(new TournamentParticipant
        {
            TournamentId = tournamentId,
            UserId = userId
        });

        await db.SaveChangesAsync(ct);

        return await db.Tournaments
            .Include(t => t.Participants).ThenInclude(tp => tp.User)
            .Include(t => t.Bracket)
            .FirstAsync(t => t.Id == tournamentId, ct);
    }

    // Tournament.start()
    public async Task<Tournament> StartTournament(
        int tournamentId,
        AppDbContext db,
        CancellationToken ct)
    {
        var tournament = await db.Tournaments
            .Include(t => t.Participants)
            .FirstOrDefaultAsync(t => t.Id == tournamentId, ct)
            ?? throw new GraphQLException("Tournament not found.");

        if (tournament.Status != "Draft")
            throw new GraphQLException("Tournament already started/finished.");

        tournament.Status = "Started";
        await db.SaveChangesAsync(ct);
        return tournament;
    }

    // Tournament.finish()
    public async Task<Tournament> FinishTournament(
        int tournamentId,
        AppDbContext db,
        CancellationToken ct)
    {
        var tournament = await db.Tournaments
            .FirstOrDefaultAsync(t => t.Id == tournamentId, ct)
            ?? throw new GraphQLException("Tournament not found.");

        tournament.Status = "Finished";
        await db.SaveChangesAsync(ct);
        return tournament;
    }

    // --- Bracket ---
    // Bracket.generateBracket(participants)
    public async Task<Bracket> GenerateBracket(
        int tournamentId,
        AppDbContext db,
        CancellationToken ct)
    {
        var tournament = await db.Tournaments
            .Include(t => t.Participants).ThenInclude(tp => tp.User)
            .Include(t => t.Bracket).ThenInclude(b => b!.Matches)
            .FirstOrDefaultAsync(t => t.Id == tournamentId, ct)
            ?? throw new GraphQLException("Tournament not found.");

        if (tournament.Status != "Started")
            throw new GraphQLException("Tournament must be Started to generate bracket.");

        if (tournament.Bracket is not null)
            throw new GraphQLException("Bracket already generated.");

        var participants = tournament.Participants.Select(tp => tp.User).ToList();
        if (participants.Count < 2)
            throw new GraphQLException("At least 2 participants required.");

        // Losowa kolejność
        participants = participants.OrderBy(_ => Guid.NewGuid()).ToList();

        var bracket = new Bracket
        {
            TournamentId = tournamentId,
            Matches = new List<Match>()
        };

        // Round 1: parujemy kolejnych po 2
        int round = 1;
        for (int i = 0; i < participants.Count; i += 2)
        {
            if (i + 1 >= participants.Count)
                throw new GraphQLException("Odd number of participants is not supported in this simplified bracket.");

            var p1 = participants[i];
            var p2 = participants[i + 1];

            bracket.Matches.Add(new Match
            {
                Round = round,
                Player1Id = p1.Id,
                Player2Id = p2.Id
            });
        }

        db.Brackets.Add(bracket);
        await db.SaveChangesAsync(ct);

        return await db.Brackets
            .Include(b => b.Matches).ThenInclude(m => m.Player1)
            .Include(b => b.Matches).ThenInclude(m => m.Player2)
            .Include(b => b.Matches).ThenInclude(m => m.Winner)
            .FirstAsync(b => b.TournamentId == tournamentId, ct);
    }

    // Bracket.getMatchesForRound(round)
    public async Task<List<Match>> GetMatchesForRound(
        int tournamentId,
        int round,
        AppDbContext db,
        CancellationToken ct)
    {
        var bracket = await db.Brackets
            .Include(b => b.Matches).ThenInclude(m => m.Player1)
            .Include(b => b.Matches).ThenInclude(m => m.Player2)
            .Include(b => b.Matches).ThenInclude(m => m.Winner)
            .FirstOrDefaultAsync(b => b.TournamentId == tournamentId, ct)
            ?? throw new GraphQLException("Bracket not found.");

        return bracket.Matches
            .Where(m => m.Round == round)
            .OrderBy(m => m.Id)
            .ToList();
    }

    // --- Match ---
    // Match.play(winner)
    public async Task<Match> PlayMatch(
        int matchId,
        int winnerUserId,
        AppDbContext db,
        CancellationToken ct)
    {
        var match = await db.Matches
            .Include(m => m.Player1)
            .Include(m => m.Player2)
            .Include(m => m.Winner)
            .FirstOrDefaultAsync(m => m.Id == matchId, ct)
            ?? throw new GraphQLException("Match not found.");

        if (match.WinnerId is not null)
            throw new GraphQLException("Match already has a winner.");

        if (winnerUserId != match.Player1Id && winnerUserId != match.Player2Id)
            throw new GraphQLException("Winner must be either player1 or player2.");

        match.WinnerId = winnerUserId;

        await db.SaveChangesAsync(ct);

        return await db.Matches
            .Include(m => m.Player1)
            .Include(m => m.Player2)
            .Include(m => m.Winner)
            .FirstAsync(m => m.Id == matchId, ct);
    }
}