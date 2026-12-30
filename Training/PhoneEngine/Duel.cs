using System.Text.Json;
using Strategio;

namespace SelfPlay;

// One worker per match. Only the server sees the private neural observation.
// Spectators see scores throughout play. Human duels follow tabletop scouting rules.
sealed class Duel
{
    const int Human = 0, Ai = 1;
    Match game;
    Node candidates, leaf;
    int remaining;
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
        int? slot, int? transform, int? x, int? y, int? kind, int? index, int? targetX, int? targetY,
        bool watch = false, int simulations = 0, float[] prediction = null);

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
                if (request.kind is not (>= 0 and <= 5)) return Error("Unknown action.");
                if (game.FinalRound && request.kind != 0) return Error("Final round. Place a shape.");
                if (request.slot is not int slot || (uint)slot >= game.Bag.Count) return Error("Select a shape in your tray.");
                if (request.transform is < 0 or > 7) return Error("Invalid orientation.");
                if (request.kind is 0 or 1 or 2 or 4 && (request.x == null || request.y == null)) return Error("Select a square.");
                if (request.kind is 1 or 2 or 4 && (request.targetX == null || request.targetY == null))
                    return Error("Choose a target next to your placement.");
                return Apply(new Choice(slot, request.transform ?? 0, request.x ?? 0, request.y ?? 0,
                                        request.kind.Value, request.targetX ?? -1, request.targetY ?? -1));
            case "observe":
                if (!AiTurn) return Error("It is your turn.");
                if (request.simulations is < 0 or > 64) return Error("Invalid search budget.");
                candidates = new Node(game, k, rng);
                remaining = request.simulations;
                leaf = remaining > 0 ? candidates : null;
                return Observation(candidates);
            case "search":
                if (!AiTurn || candidates == null) return Error("No pending AI decision.");
                return Search(request.prediction);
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
        candidates = leaf = null;
        lastMove = null;
        rng = new Random(seed ^ 0x135799);
        Array.Clear(deal);
        foreach (var shape in game.Tray(Human)) deal[Encoder.TypeOf(shape)]++;
        return State();
    }

    unsafe object Observation(Node node)
    {
        var observation = new byte[Encoder.Bytes(side, k)];
        fixed (byte* ptr = observation) Encoder.Write(ptr, side, node.State, node, deal);
        // System.Text.Json serializes byte arrays as base64.
        return new { observation };
    }

    // Only the local Python worker can send predictions. Search on forks with
    // fresh simulated outbreaks, keeping the live position untouched until choose.
    unsafe object Search(float[] prediction)
    {
        if (leaf == null || prediction == null || prediction.Length != k + 2 ||
            !prediction.All(float.IsFinite) || prediction.Take(k).Any(p => p < 0) ||
            prediction.Take(leaf.Count).Sum() <= 0) return Error("Invalid search prediction.");
        fixed (float* scores = prediction) leaf.Evaluate(scores, rng, training: true);
        if (leaf != candidates) leaf.Backup();
        while (remaining > 0)
        {
            remaining--;
            leaf = candidates.Descend(rng, out _);
            if (!leaf.State.Finished) return Observation(leaf);
            leaf.Evaluate(null, rng, training: true);
            leaf.Backup();
        }
        int best = 0;
        for (int i = 1; i < candidates.Count; i++)
            if (candidates.VisitsAt(i) > candidates.VisitsAt(best)) best = i;
        leaf = null;
        return new { index = best };
    }

    int Index(Cell p) => p.y * game.Setup.Width + p.x;

    object Apply(Choice move)
    {
        // Commit only validated moves. A rejected request must also leave the
        // engine's selected slot and orientation untouched.
        var next = game.Fork();
        next.Select(move.Slot);
        int? target = null;
        bool absorbed = false;
        bool clearedPlague = false;
        if (move.Kind is 1 or 2 or 4)
        {
            if (move.Transform >= 4) next.Flip();
            for (int i = move.Transform % 4; i > 0; i--) next.Rotate(true);
            var victim = new Cell(move.TargetX, move.TargetY);
            string reason = next.TacticError(new Cell(move.X, move.Y), victim, move.Kind == 2, move.Kind == 4);
            if (reason != null) return Error(reason);
            target = game.Board[victim.x, victim.y];
            int id = game.PieceId[victim.x, victim.y];
            absorbed = move.Kind == 1 && game.Fortified(id);
            clearedPlague = target == Plague.Black && move.Kind != 2 && !absorbed && game.SizeOf(id) == game.Map.Plagued;
        }
        if (move.Kind == 5 ? !next.Scout() : !move.Apply(next))
            return Error("Choose a legal placement.");
        int[] cells = move.Kind is 0 or 1 or 4 ? move.Cells(game).Select(Index).ToArray() : Array.Empty<int>();
        bool reseeded = clearedPlague && next.LastBlack.Count > 0;
        lastMove = new { seat = game.Seat, kind = move.Kind, cells, target, absorbed, reseeded,
                         converted = next.LastConversions.Count, brokenShields = next.LastShieldBreaks.Count,
                         skipped = next.LastSkipped };
        game = next;
        candidates = leaf = null;
        return State();
    }

    object State()
    {
        int width = game.Setup.Width, height = game.Setup.Height;
        int[] board = new int[width * height], ids = new int[board.Length];
        bool reveal = watch || game.Reveal;
        int[] territory = reveal ? new int[board.Length] : null;
        var shields = new HashSet<int>();
        var pierceable = new List<int>();
        for (int i = 0; i < board.Length; i++)
        {
            int x = i % width, y = i / width;
            board[i] = game.Board[x, y];
            ids[i] = game.PieceId[x, y];
            if (game.Fortified(ids[i]) && shields.Add(ids[i]) && game.CanPierceTarget(new Cell(x, y)))
                pierceable.Add(ids[i]);
            // A scored square can belong to any combination of Azure (1),
            // Crimson (2) and the Plague (4). A trapped player tile scores zero.
            if (reveal)
            {
                int shared = game.Map.SharedBy[x, y];
                territory[i] = shared != 0 ? shared : game.Map.Owner[x, y] switch
                {
                    Human => 1, Ai => 2, Plague.Black => 4, _ => 0
                };
            }
        }
        string winner = !game.Finished ? null : game.PlagueWins ? "plague" :
            game.Winners.Length > 1 ? "shared" : game.Winners[0] == Human ? "human" : "ai";
        int selectedSlot = game.CanAct && !AiTurn ? game.Selected : -1;
        int selectedTransform = selectedSlot < 0 ? 0 : Array.FindIndex(Orientations.Of(game.Bag[selectedSlot]).Shapes,
            shape => shape.Cells.All(game.Hand.Cells.Contains));
        return new
        {
            rulesVersion = "4.6",
            width, height, watch, plague = game.Setup.PlagueEnabled, seat = game.Seat, turn = game.Turn, total = game.TotalTurns,
            round = game.Round, rounds = game.Setup.Deal, finished = game.Finished, scouting = game.Scouting,
            finalRound = game.FinalRound, singleFallback = game.SingleFallback,
            board, ids, shields, pierceable,
            skipsNext = new[] { game.SkipsNext(Human), game.SkipsNext(Ai) },
            skipCount = new[] { game.SkipCount(Human), game.SkipCount(Ai) },
            tiles = new[] { game.TileCount(Human), game.TileCount(Ai) },
            black = game.Map.Plagued, plagueScore = (double)game.Map.PlagueScore / Territory.Unit,
            topScore = reveal ? (double?)game.Map.TopScore / Territory.Unit : null,
            // Legacy fields for 4.4 phone pages that are still open until the next refresh.
            combined = reveal ? (double?)game.Map.Combined / Territory.Unit : null,
            canPierce = pierceable.Count > 0,
            smallerNextDraw = false,
            tray = game.Tray(Human).Select(s => s.Cells.Select(c => new[] { c.x, c.y })),
            selectedSlot, selectedTransform,
            lastGrowth = game.LastGrowth.ToString(), lastBlack = game.LastBlack.Select(Index),
            lastConversions = game.LastConversions.Select(Index), lastShieldBreaks = game.LastShieldBreaks.Select(Index),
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
