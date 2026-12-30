using System.Text.Json;
using Strategio;

namespace SelfPlay;

// One worker per match. Only the server sees the private neural observation.
// Spectators see scores throughout play. Human duels follow tabletop scouting rules.
sealed class Duel
{
    const int Human = 0, Ai = 1;
    Match game;
    Node candidates;
    Random rng;
    int side, k;
    bool watch;
    bool AiTurn => watch || game.Seat == Ai;
    readonly int[] deal = new int[21];
    object lastMove;

    static object Error(string error) => new { error };

    // Nullable fields distinguish a missing argument from a legitimate zero.
    internal sealed record Request(
        string op, int? width, int? height, bool? plague, int? seed, int? side, int? k,
        int? slot, int? transform, int? x, int? y, int? kind, int? index, bool watch = false);

    public object Handle(Request request)
    {
        if (request?.op == null) return Error("Missing command.");
        if (request.op == "start") return Start(request);
        if (game == null) return Error("Start a duel first.");
        if (request.op == "state") return State();
        if (game.Finished) return Error("The duel is over.");
        if (request.op == "endScout")
        {
            if (!game.Scouting) return Error("You are not scouting.");
            game.EndScout();
            return State();
        }
        if (game.Scouting) return Error("End scouting first.");
        switch (request.op)
        {
            case "move":
                if (watch) return Error("Both seats are controlled by the AI.");
                if (game.Seat != Human) return Error("Wait for Crimson to play.");
                if (request.kind is not (>= 0 and <= 4)) return Error("Unknown action.");
                if (request.slot is not int slot || (uint)slot >= game.Bag.Count) return Error("Select a shape in your tray.");
                if (request.transform is < 0 or > 7) return Error("Invalid orientation.");
                if (request.kind <= 2 && (request.x == null || request.y == null)) return Error("Select a square.");
                return Apply(new Choice(slot, request.transform ?? 0, request.x ?? 0, request.y ?? 0, request.kind.Value));
            case "observe":
                if (!AiTurn) return Error("It is your turn.");
                return Observe();
            case "choose":
                if (!AiTurn || candidates == null) return Error("No pending AI decision.");
                if (request.index is not int index || (uint)index >= candidates.Count) return Error("Invalid AI selection.");
                return Apply(candidates.Choices[index]);
            default:
                return Error("Unknown command.");
        }
    }

    object Start(Request request)
    {
        if (request.width is not (>= 8 and <= 20) || request.height is not (>= 8 and <= 20))
            return Error("Set each board dimension between 8 and 20.");
        if (request.plague is not bool plague || request.seed is not int seed)
            return Error("Missing match settings.");
        var rules = new Rules { Players = 2, Width = request.width.Value, Height = request.height.Value, PlagueEnabled = plague };
        if (request.side is not int size || size < Math.Max(rules.Width, rules.Height) || size > 64 ||
            request.k is not (>= 4 and <= 256)) return Error("Invalid policy dimensions.");
        side = size;
        k = request.k.Value;
        watch = request.watch;
        game = new Match(rules, seed, Match.DrawOpeningSeat(seed, 2));
        candidates = null;
        lastMove = null;
        rng = new Random(seed ^ 0x135799);
        Array.Clear(deal);
        foreach (var shape in game.Tray(Human)) deal[Encoder.TypeOf(shape)]++;
        return State();
    }

    unsafe object Observe()
    {
        candidates = new Node(game, k, rng);
        var observation = new byte[Encoder.Bytes(side, k)];
        fixed (byte* ptr = observation) Encoder.Write(ptr, side, game, candidates, deal);
        // System.Text.Json serializes byte arrays as base64.
        return new { observation };
    }

    int Index(Cell p) => p.y * game.Setup.Width + p.x;

    object Apply(Choice move)
    {
        // Commit only validated moves. A rejected request must also leave the
        // engine's selected slot and orientation untouched.
        var next = game.Fork();
        next.Select(move.Slot);
        if (move.Kind is 1 or 2)
        {
            string reason = next.TargetError(new Cell(move.X, move.Y), move.Kind == 2);
            if (reason != null) return Error(reason);
        }
        if (move.Kind == 4 ? !next.Scout() : !move.Apply(next))
            return Error(move.Kind == 0 ? "Place the entire shape on empty squares." : "Only building is allowed in the final round.");
        // Siege victims may be gone, so collect affected cells on the original board.
        int[] cells = move.Kind >= 3 ? Array.Empty<int>() : move.Cells(game).Select(Index).ToArray();
        lastMove = new { seat = game.Seat, kind = move.Kind, cells };
        game = next;
        candidates = null;
        return State();
    }

    object State()
    {
        int width = game.Setup.Width, height = game.Setup.Height;
        int[] board = new int[width * height], ids = new int[board.Length];
        bool reveal = watch || game.Reveal;
        int[] territory = reveal ? new int[board.Length] : null;
        var shields = new HashSet<int>();
        for (int i = 0; i < board.Length; i++)
        {
            int x = i % width, y = i / width;
            board[i] = game.Board[x, y];
            ids[i] = game.PieceId[x, y];
            if (game.Fortified(ids[i])) shields.Add(ids[i]);
            if (reveal) territory[i] = game.Map.SharedBy[x, y] != 0 ? 2 : game.Map.Owner[x, y];
        }
        string winner = !game.Finished ? null : game.PlagueWins ? "plague" :
            game.Winners.Length > 1 ? "shared" : game.Winners[0] == Human ? "human" : "ai";
        int selectedSlot = game.CanAct && !AiTurn ? game.Selected : -1;
        int selectedTransform = selectedSlot < 0 ? 0 : Array.FindIndex(Orientations.Of(game.Bag[selectedSlot]).Shapes,
            shape => shape.Cells.All(game.Hand.Cells.Contains));
        return new
        {
            width, height, watch, plague = game.Setup.PlagueEnabled, seat = game.Seat, turn = game.Turn, total = game.TotalTurns,
            round = game.Round, rounds = game.Setup.Deal, finished = game.Finished, scouting = game.Scouting,
            finalRound = game.FinalRound, singleFallback = game.SingleFallback,
            board, ids, shields,
            @protected = new[] { game.Protected(Human), game.Protected(Ai) },
            sieges = new[] { game.SiegeLeft(Human), game.SiegeLeft(Ai) },
            tiles = new[] { game.TileCount(Human), game.TileCount(Ai) },
            black = game.Map.Plagued, smallerNextDraw = game.SmallerNextDraw,
            tray = game.Tray(Human).Select(s => s.Cells.Select(c => new[] { c.x, c.y })),
            selectedSlot, selectedTransform,
            lastBlack = game.LastBlack.Select(Index),
            scores = reveal ? game.Map.Scores.Select(score => (double)score / Territory.Unit) : null,
            territory, winner, lastMove
        };
    }

    static void Main()
    {
        var duel = new Duel();
        while (Console.ReadLine() is string line)
        {
            object response;
            try
            {
                response = duel.Handle(JsonSerializer.Deserialize<Request>(line));
            }
            catch (JsonException)
            {
                response = Error("Invalid duel request.");
            }
            Console.WriteLine(JsonSerializer.Serialize(response));
        }
    }
}
