using Strategio;

namespace SelfPlay;

static class WorkerTests
{
    static void Check(bool ok, string issue)
    {
        if (!ok) throw new InvalidOperationException("Worker self-test failed: " + issue);
    }

    static unsafe void CheckConversion()
    {
        // Wrap the corner seed with five tiles. Converting either neighbor
        // leaves one isolated tip and a connected group of three.
        const int side = 8, k = 16;
        var game = new Match(new Rules { Width = side, Height = side, Players = 2, Rounds = 4 }, 69);
        var deal = new int[21];
        foreach (var shape in game.Bag) deal[Encoder.TypeOf(shape)]++;
        Check(game.Board[0, 0] == Plague.Black && new Choice(1, 3, 0, 0, 0).Apply(game) &&
            game.LastGrowth == Plague.Growth.Convert && game.LastConversions.Count == 1, "corner wall conversion");
        var wall = game.LastConversions[0];
        var tip = wall + wall;
        int single = game.PieceId[tip.x, tip.y], group = game.PieceId[1, 1];
        Check(single > 0 && group > 0 && single != group && game.SizeOf(single) == 1 && game.SizeOf(group) == 3,
            "conversion splits the target");

        var node = new Node(game, k, new Random(17));
        int slot = Enumerable.Range(0, game.Bag.Count).First(i => game.Bag[i].Cells.Length == 1);
        var anchor = tip + wall;
        node.Choices[0] = new Choice(slot, 0, anchor.x, anchor.y, 1, tip.x, tip.y);
        byte* row = stackalloc byte[Encoder.Bytes(side, k)];
        Encoder.Write(row, side, game, node, deal);
        float* globals = (float*)row;
        Check(globals[13] == (1 + wall.x + side * wall.y) / (float)(side * side) && globals[20] == 0,
            "converted square is newest, no breach pending");
        short* attack = (short*)((float*)row + Encoder.Globals);
        byte* board = (byte*)(attack + k * Encoder.ActionShorts);
        Check(attack[24] == 1 + tip.x + side * tip.y && attack[25] == 0 && attack[30] == 1,
            "only the chosen fragment is encoded as the attack target");
        Check(board[Encoder.Planes * (1 + side) + 9] == 3 &&
            board[Encoder.Planes * (wall.x + side * wall.y) + 3] == 1, "fragment size and converted tile observation");
        var fork = game.Fork();
        Check(node.Choices[0].Apply(fork) && fork.TileCount(0) == 3 && fork.SizeOf(group) == 3 &&
            game.TileCount(0) == 4 && game.PieceId[tip.x, tip.y] == single, "independent fragment attack in search");

        // The same deal can seal three corner tiles with a single W piece.
        // Reinforce it just before the Plague tries to break out.
        game = new Match(game.Setup, 69);
        Encoder.Write(row, side, game, new Node(game, k, new Random(17)), deal);
        Check(globals[13] == 1f / (side * side) && globals[20] == 0, "corner seed is distinct from absence");
        Check(game.Pass() && new Choice(1, 1, 0, 0, 0).Apply(game) && game.Map.Plagued == 3,
            "sealed three-tile corner");
        var newest = game.LastBlack.Single();
        Check(new Choice(2, 0, 3, 0, 2, 2, 0).Apply(game) && game.LastGrowth == Plague.Growth.BreakShield &&
            game.LastShieldBreaks.Count == 1 && game.LastBlack.Count == 0 && game.Map.Plagued == 3 &&
            game.TileCount(1) == 5 && !game.Fortified(game.PieceId[2, 0]), "shield absorbs one growth");
        var breach = game.LastShieldBreaks[0];
        fork = game.Fork(127);
        Encoder.Write(row, side, fork, new Node(fork, k, new Random(17)), deal);
        Check(globals[13] == (1 + newest.x + side * newest.y) / (float)(side * side) &&
            globals[20] == (1 + breach.x + side * breach.y) / (float)(side * side),
            "shield break preserves the newest tile and marks its pending target on a search fork");
        Check(fork.Pass() && fork.LastConversions.Contains(breach) && game.Board[breach.x, breach.y] == 1,
            "the same wall square is converted if the Plague stays enclosed");
        Encoder.Write(row, side, fork, new Node(fork, k, new Random(17)), deal);
        Check(globals[20] == 0 && globals[95] == 0, "breach input clears after conversion");
    }

    static void CheckAutomaticDeals()
    {
        var rng = new Random(6014);
        var choices = new Choice[24];
        foreach (var (side, plague, rounds) in new[] { (8, true, 8), (8, false, 10), (16, true, 32), (16, false, 42),
            (20, true, 50), (20, false, 66), (30, true, 112), (30, false, 150) })
        {
            var game = new Match(new Rules { Width = side, Height = side, Players = 2, PlagueEnabled = plague }, 326);
            Check(game.Setup.Deal == rounds && game.Setup.AutomaticRounds == rounds && game.TotalTurns == rounds * 2,
                "automatic duel length");
            int budget = side * side / 2 - (plague ? rounds : 0);
            Check(game.Tray(0).Sum(s => s.Cells.Length) == budget && game.Tray(1).Sum(s => s.Cells.Length) == budget,
                "physical tile budget includes the divisible remainder");
            while (!game.Finished)
            {
                int count = Actions.Generate(game, rng, choices);
                int index = Array.FindIndex(choices, 0, count, c => c.Kind == 0);
                Check(index >= 0 && choices[index].Apply(game), "a legal build remains throughout a full deal");
            }
            Check(game.Tray(0).Count == 0 && game.Tray(1).Count == 0 &&
                game.Map.Plagued == (plague ? game.TotalTurns : 0), "both trays played and every growth resolved");
        }
    }

    static unsafe void CheckNeuralSearch()
    {
        const int k = 256;
        var rng = new Random(231);
        var game = new Match(new Rules { Width = 4, Height = 4, Players = 2, PlagueEnabled = false }, 37, 1);
        float* prediction = stackalloc float[k + 2];
        foreach (bool late in new[] { false, true })
        {
            if (late) Check(game.Pass() && game.Pass(), "reach second half");
            var root = new Node(game, k, rng);
            Check(root.Count >= 2 && root.Count < k, "test both valid and padded probabilities");
            for (int i = 0; i < k; i++) prediction[i] = i < root.Count ? 0 : 100;
            prediction[0] = 3;
            prediction[1] = 1;
            prediction[k] = .25f;
            prediction[k + 1] = -.875f;
            root.Evaluate(prediction);
            Check(root.Priors[0] == .75f && root.Priors[1] == .25f && root.Priors.Length == root.Count,
                "normalized legal model probabilities without root noise");
            Check(root.Estimate == (game.Seat == 0 ? new Values(.25f, -.875f) : new Values(-.875f, .25f)),
                "neural values stored in absolute seat order");
            // A losing value for the first candidate must make PUCT visit
            // the second one next, despite a 3:1 prior advantage.
            for (int step = 0; step < 2; step++)
            {
                var leaf = root.Descend(rng, out int depth);
                Check(depth == 1, "PUCT switches branches after a negative result");
                for (int i = 0; i < k; i++) prediction[i] = i == 0 ? 1 : 0;
                prediction[k] = prediction[k + 1] = -1;
                leaf.Evaluate(prediction, rng);
                if (!leaf.State.Finished) Check(leaf.Priors[0] == 1, "no exploration noise below root");
                leaf.Backup();
                Check(root.VisitsAt(step) == 1 && root.Visits == step + 1, "one visit per simulation");
            }
            Check(root.MostVisited() == 0, "first maximum wins a visit tie");
            int seen = 0;
            for (int t = 0; t < 64; t++) seen |= 1 << root.PlayIndex(rng);
            Check(seen == (late ? 1 : 3), "sample early visits and choose the maximum late");
        }
    }

    static unsafe void CheckRootNoise()
    {
        const int k = 8, trials = 2048;
        var rng = new Random(742);
        var game = new Match(new Rules { Width = 8, Height = 8, Players = 2 }, 412);
        var root = new Node(game, k, rng);
        Check(root.Count == k, "full root for noise test");
        float* prediction = stackalloc float[k + 2];
        new Span<float>(prediction, k + 2).Clear();
        prediction[0] = 1;
        var means = new double[k];
        double squares = 0;
        for (int t = 0; t < trials; t++)
        {
            root.Evaluate(prediction, rng);
            double sum = 0;
            for (int i = 0; i < k; i++)
            {
                double component = 4 * (double)root.Priors[i] - (i == 0 ? 3 : 0);
                Check(component >= 0, "root retains 75 percent of its neural prior");
                means[i] += component;
                squares += component * component;
                sum += component;
            }
            Check(Math.Abs(sum - 1) < 1e-6, "normalized root noise");
        }
        // For a symmetric Dirichlet, E[sum x_i²] = (1 + alpha)/(1 + k*alpha).
        Check(means.All(x => Math.Abs(x / trials - 1d / k) < .02) &&
            Math.Abs(squares / trials - 1.3 / (1 + .3 * k)) < .02, "symmetric Dirichlet alpha .3");
        root.Evaluate(prediction);
        Check(root.Priors[0] == 1 && root.Priors[1] == 0, "no noise on an evaluation root");
    }

    static unsafe void CheckSearchProtocol()
    {
        const int side = 8, k = 16;
        Check(Actor.InfoSize == 13, "shared reply has thirteen metadata fields");
        var actor = new Actor(678, side, side, k, 1);
        byte* row = stackalloc byte[Encoder.Bytes(side, k)];
        float* reply = stackalloc float[k + Actor.InfoSize + 1];
        for (int i = 0; i < k; i++) reply[i] = 1;
        reply[k] = reply[k + 1] = 0;
        reply[k + Actor.InfoSize] = 42;
        actor.Observe(row, true);
        actor.Accept(reply, true);
        foreach (int budget in new[] { 0, 1 })
        {
            bool rejected = false;
            try { actor.Commit(reply, budget); }
            catch (InvalidOperationException) { rejected = true; }
            Check(rejected, "cannot commit without the requested simulations");
        }
        actor.Observe(row, false);
        actor.Accept(reply, false);
        actor.Commit(reply, 1);
        Check(reply[k + 11] == 2 && reply[k + 12] == 1 && reply[k + Actor.InfoSize] == 42,
            "one-simulation result stays inside its reply row");
    }

    static unsafe void CheckPairedEvaluation()
    {
        const int side = 8, k = 16, sims = 4;
        int bytes = Encoder.Bytes(side, k);
        byte* a = stackalloc byte[bytes];
        byte* b = stackalloc byte[bytes];
        float* u = stackalloc float[k + Actor.InfoSize];
        float* v = stackalloc float[k + Actor.InfoSize];
        foreach (var (batch, rate) in new[] { (256, .5), (14, .2), (8, 0d), (8, 1d) })
        {
            var workers = Program.CreateActors(batch, 4, side, k, 349, rate, true);
            int enabled = 0;
            for (int i = 0; i < batch; i += 2)
            {
                workers[i].Observe(a, true);
                workers[i + 1].Observe(b, true);
                Check(new ReadOnlySpan<byte>(a, bytes).SequenceEqual(new ReadOnlySpan<byte>(b, bytes)) &&
                    workers[i].DecisionSeat == workers[i + 1].DecisionSeat, "paired deal and first decision");
                if (((float*)a)[0] == 1) enabled++;
            }
            Check(enabled == Math.Round(rate * batch / 2), "stratified Plague evaluation pairs");
        }

        // Identical model replies on both sides must give identical trees,
        // including sampled candidates, skipped seats and simulated outbreaks.
        var actors = Program.CreateActors(4, side, side, k, 301, .5, true);
        var kinds = new int[k];
        for (int i = 0; i < actors.Length; i += 2)
        {
            var left = actors[i];
            var right = actors[i + 1];
            float[] final = null;
            int seats = 0, frozen = 0;
            for (int turn = 0; turn < 24; turn++)
            {
                for (int step = 0; step <= sims; step++)
                {
                    left.Observe(a, step == 0);
                    right.Observe(b, step == 0);
                    Check(left.DecisionSeat == right.DecisionSeat &&
                        new ReadOnlySpan<byte>(a, bytes).SequenceEqual(new ReadOnlySpan<byte>(b, bytes)), "paired search");
                    if (step == 0)
                    {
                        if (final != null) Check(left.DecisionSeat == -1, "finished pair has no decision seat");
                        else
                        {
                            Check(left.DecisionSeat is 0 or 1, "duel root seat");
                            seats |= 1 << left.DecisionSeat;
                        }
                        for (int j = 0; j < k; j++)
                        {
                            short* move = (short*)(a + 4 * Encoder.Globals) + j * Encoder.ActionShorts;
                            kinds[j] = move[23] != 0 ? 4 : move[9] != 0 ? 3 : move[8] != 0 ? 2 : move[7] != 0 ? 1 : 0;
                        }
                    }
                    for (int j = 0; j < k; j++) u[j] = v[j] = 1f / k;
                    u[k] = v[k] = .25f;
                    u[k + 1] = v[k + 1] = -.25f;
                    left.Accept(u, step == 0);
                    right.Accept(v, step == 0);
                }
                int seat = left.DecisionSeat;
                left.Commit(u, sims);
                right.Commit(v, sims);
                var result = new ReadOnlySpan<float>(u, k + Actor.InfoSize);
                Check(result.SequenceEqual(new ReadOnlySpan<float>(v, result.Length)), "paired commit");
                if (final != null)
                {
                    Check(result.SequenceEqual(final), "first terminal result stays frozen");
                    frozen++;
                    continue;
                }
                int best = 0;
                float mass = 0;
                for (int j = 0; j < k; j++)
                {
                    mass += u[j];
                    if (u[j] > u[best]) best = j;
                }
                Check(mass == 1 && u[k] == seat && u[k + 10] == kinds[best] && u[k + 12] >= 1,
                    "duel uses the most visited root action for the deciding seat");
                if (u[k + 1] != 0) final = result.ToArray();
            }
            Check(seats == 3 && frozen > 1, "both duel seats act and stop after exactly one game");
        }
    }

    static unsafe void CheckNeighbors(Match game, Cell[] cells, short* action)
    {
        Span<int> counts = stackalloc int[5];
        counts.Clear();
        foreach (var p in cells)
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dy == 0) continue;
                    var q = new Cell(p.x + dx, p.y + dy);
                    if (!game.InBounds(q)) continue;
                    int owner = game.Board[q.x, q.y];
                    bool diagonal = dx != 0 && dy != 0;
                    if (owner >= 0) counts[(diagonal ? 3 : 0) + (owner == game.Seat ? 0 : 1)]++;
                    else if (owner == Plague.Black && !diagonal) counts[2]++;
                }
        for (int i = 0; i < counts.Length; i++) Check(action[17 + i] == counts[i], "neighbor counts");
    }

    public static unsafe int Run()
    {
        CheckConversion();
        CheckAutomaticDeals();
        CheckNeuralSearch();
        CheckRootNoise();
        CheckSearchProtocol();
        CheckPairedEvaluation();
        const int side = 16, k = 16, sims = 8;
        byte* row = stackalloc byte[Encoder.Bytes(side, k)];
        float* globals = (float*)row;
        short* moves = (short*)(globals + Encoder.Globals);
        byte* board = (byte*)(moves + k * Encoder.ActionShorts);
        var rng = new Random(4080);
        int broken = 0, kinds = 0, tested = 0, rescues = 0, losses = 0, wins = 0;
        int blackTactics = 0, openingTactics = 0, skips = 0, finalBuilds = 0, penultimateTactics = 0, bonus = 0;
        int leaderLosses = 0, blackBreaks = 0;
        for (int seed = 0; seed < 96; seed++)
        {
            var (w, h, plague) = (seed % 4) switch
            {
                0 => (4, 4, false),
                1 => (8, 8, true),
                2 => (13, 9, false),
                _ => seed % 8 == 3 ? (9, 13, true) : (16, 16, true)
            };
            var game = new Match(new Rules { Width = w, Height = h, Players = 2, PlagueEnabled = plague }, seed, seed / 2 % 2);
            Check(game.Turn == 0 && game.LastGrowth == (plague ? Plague.Growth.Seed : Plague.Growth.None) &&
                game.Map.Plagued == game.LastBlack.Count && game.Map.Plagued == (plague ? 1 : 0), "pre-action Plague state");
            int[] deal = new int[21];
            foreach (var shape in game.Bag) deal[Encoder.TypeOf(shape)]++;
            while (!game.Finished)
            {
                int seat = game.Seat, turn = game.Turn;
                var hand = game.Hand;
                var node = new Node(game, k, rng);
                Encoder.Write(row, side, game, node, deal);
                float scale = MathF.Sqrt(w * h);
                Check(globals[0] == (plague ? 1 : 0) && globals[8] == (float)game.Map.PlagueScore / Territory.Unit / scale, "Plague observation");
                Check(globals[25] == (float)(game.Map.Scores.Max() - game.Map.PlagueScore) / Territory.Unit / scale,
                    "leader margin against the Plague");
                if (game.Map.PlagueScore > game.Map.Plagued * Territory.Unit) bonus++;
                Check(globals[12] == 0 && globals[19] == game.SkipCount(1 - seat), "skip observation");
                float Position(Cell p) => (1 + p.x + w * p.y) / (float)(w * h);
                int newestId = game.PieceId.Cast<int>().Min();
                Check(globals[13] == (newestId < 0 ? Position(game.PieceCells(newestId).Single()) : 0) &&
                    globals[20] == (game.PendingBreach is Cell wall ? Position(wall) : 0),
                    "Plague history uses the actual board dimensions");
                Check(globals[95] == 0, "reserved siege input");
                Check(game.ProjectedGrowth == (plague ? game.Remaining - 1 : 0), "one growth attempt per future duel slot");
                Check(globals[6] == (game.SingleFallback ? 1 : 0), "fallback flag");
                for (int x = 0; x < side; x++)
                    for (int y = 0; y < side; y++)
                    {
                        byte* p = board + (y * side + x) * Encoder.Planes;
                        Check((p[0] != 0) == (x < w && y < h), "board padding");
                        if (p[0] == 0) continue;
                        int owner = game.Board[x, y];
                        Check((p[1] != 0) == (owner == seat) && (p[2] != 0) == (owner == 1 - seat) &&
                            (p[3] != 0) == (owner == Plague.Black), "seat-relative tiles");
                        int id = game.PieceId[x, y];
                        if (owner == Plague.Black) Check(id < 0 && p[9] == 1, "each black tile is a separate piece");
                        Check(p[9] == (id == 0 ? 0 : game.SizeOf(id)) && (p[8] == 1) == game.Fortified(id), "piece size and shield");
                        Check((p[6] != 0) == (game.Map.Owner[x,y] == Plague.Black || (game.Map.SharedBy[x,y] & 4) != 0),
                            "Plague territory plane");
                    }
                for (int i = 0; i < 2; i++)
                    Check(globals[10 + 7 * i] == (float)game.Map.Scores[seat ^ i] / Territory.Unit / scale, "relative score");
                int build = -1;
                for (int j = 0; j < k; j++)
                {
                    short* action = moves + j * Encoder.ActionShorts;
                    Check(action[5] == (j < node.Count ? 1 : 0), "legal mask or stale padding");
                    if (j >= node.Count) continue;
                    var move = node.Choices[j];
                    var cells = move.Cells(game);
                    CheckNeighbors(game, cells, action);
                    if (game.FinalRound)
                    {
                        Check(move.Kind == 0, "search must only propose builds in the final round");
                        finalBuilds++;
                    }
                    Check(move.Kind is >= 0 and <= 4 && action[6 + (move.Kind == 4 ? 1 : move.Kind)] == 1 &&
                        action[23] == (move.Kind == 4 ? 1 : 0), "action type and piercing choice");
                    Check(action[10] == game.Bag[move.Slot].Cells.Length && action[11] == cells.Length, "action cost or footprint");
                    var branch = game.Fork();
                    Check(move.Apply(branch) && !branch.Scouting && branch.Turn == turn + 1 + branch.LastSkipped.Count,
                        "illegal action or Scout");
                    skips += branch.LastSkipped.Count;
                    int draws = branch.LastSkipped.Count + (branch.Finished ? 0 : 1);
                    Check(branch.LastBlack.Count + branch.LastShieldBreaks.Count == (plague ? draws : 0),
                        "one black tile or one shield break per scheduled duel slot including skips");
                    var conversions = branch.LastConversions;
                    if (move.Kind is 1 or 2 or 4)
                    {
                        int id = game.PieceId[move.TargetX, move.TargetY];
                        var target = game.PieceCells(id);
                        bool breached = conversions.Any(p => game.PieceId[p.x, p.y] == id) ||
                            branch.LastShieldBreaks.Any(p => game.PieceId[p.x, p.y] == id);
                        int paid = branch.LastSkipped.Count(p => p == seat) + branch.SkipCount(seat);
                        int expectedCost = id < 0 || move.Kind == 2 ? 0 : move.Kind == 4 ? 2 : 1;
                        Check(paid == expectedCost && game.TacticSkipCost(new Cell(move.TargetX, move.TargetY), move.Kind == 4) == paid,
                            "only attacks on rival pieces cost future turns");
                        if (move.Kind == 4)
                            Check((id < 0 || game.Round <= game.Setup.Deal - 2) && game.Fortified(id) && !branch.Fortified(id) &&
                                branch.PieceId[move.TargetX, move.TargetY] != id, "piercing kills a shielded target");
                        if (move.Kind == 1 && game.Fortified(id))
                        {
                            Check(!branch.Fortified(id) && (breached || branch.PieceId[move.TargetX, move.TargetY] == id),
                                "shield stripped");
                            broken++;
                            if (id < 0) blackBreaks++;
                        }
                        if (move.Kind == 2)
                            Check(branch.Tray(seat).Count == game.Tray(seat).Count - 1 &&
                                !game.Fortified(id) && branch.Fortified(id) == !breached &&
                                branch.TileCount(seat) == game.TileCount(seat) - conversions.Count(p => game.Board[p.x, p.y] == seat),
                                "sacrificed reinforcement and subsequent wall conversions");
                        if (turn == 0)
                        {
                            Check(id == -1, "opening tactic must target the seed");
                            openingTactics |= 1 << move.Kind;
                            if (move.Kind == 1) Check(branch.Map.Plagued > 0 && branch.SizeOf(-2) > 0 &&
                                branch.LastGrowth == Plague.Growth.Seed, "the search reseeds a wiped-out Plague");
                        }
                        if (id < 0) blackTactics |= 1 << move.Kind;
                        if (game.Round == game.Setup.Deal - 1) penultimateTactics |= 1 << move.Kind;
                        Check(action[30] == target.Count && action[29] == (id < 0 ? 1 : 0) &&
                              action[22] == (game.Fortified(id) ? 1 : 0), "target metadata");
                        for (int j2 = 0; j2 < target.Count; j2++)
                            Check(action[24+j2] == 1 + target[j2].x + side * target[j2].y, "target coordinate");
                    }
                    for (int t = 0; t < cells.Length; t++)
                    {
                        var p = cells[t];
                        Check(action[t] == 1 + p.x + side * p.y, "padded action coordinate");
                        if (move.Kind == 2)
                            Check(branch.Board[p.x, p.y] != seat, "sacrificed shape");
                        else if (conversions.Contains(p))
                            Check(branch.Board[p.x, p.y] == Plague.Black, "new wall tile converted");
                        else
                        {
                            int id = branch.PieceId[p.x, p.y];
                            Check(branch.Board[p.x, p.y] == seat && (id == turn + 1 || id > branch.TotalTurns) &&
                                branch.PieceCells(id).Contains(p), "placed shape or surviving fragment");
                        }
                    }
                    if (move.Kind == 0) build = j;
                    kinds |= 1 << move.Kind;
                    tested++;
                }
                Check(build >= 0 && game.Turn == turn && game.Hand == hand, "generation modified state or omitted placement");
                if (game.SingleFallback)
                {
                    Check(node.Choices[build].Cells(game).Length == 1, "single-square rescue");
                    rescues++;
                }
                int pick = w == 4 ? build : rng.Next(node.Count);
                Check(node.Choices[pick].Apply(game), "commit");
            }
            int sign = game.Map.Scores[0].CompareTo(game.Map.Scores[1]);
            bool lost = plague && game.Map.Scores.Max() <= game.Map.PlagueScore;
            var terminal = new Node(game, k, rng);
            terminal.Evaluate(null);
            Check(terminal.Estimate == (lost ? new Values(-1, -1) : new Values(sign, -sign)) &&
                terminal.Priors.IsEmpty, "terminal leaf ignores predictions and scores both seats exactly");
            if (lost && game.Map.Scores.Sum() > game.Map.PlagueScore) leaderLosses++;
            if (lost) losses++;
            else if (sign != 0) wins++;
        }
        Check(openingTactics == 6, "missing opening Plague attacks or shields");
        Check(leaderLosses > 0, "no Plague win below the sum of player scores");
        Check(finalBuilds > 0 && penultimateTactics == 22, "missing build-only final turns or penultimate black pierce");
        Check(blackTactics == 22 && broken > blackBreaks && blackBreaks > 0 && skips > 0 && bonus > 0, "missing black tactics, skips, or territory");
        Check(kinds == 31 && losses > 0 && wins > 0 && rescues > 0, "missing outcome, tactic or fallback coverage");

        // Drive the same observation / reply cycle as the mapped worker using
        // uniform policy weights and neutral value estimates in place of CUDA.
        var actor = new Actor(105, 4, side, k, .5);
        float* reply = stackalloc float[k + Actor.InfoSize];
        for (int turn = 0; turn < 96; turn++)
        {
            int legal = 0;
            for (int j = 0; j <= sims; j++)
            {
                actor.Observe(row, j == 0);
                int count = 0;
                while (count < k && moves[count * Encoder.ActionShorts + 5] != 0) count++;
                if (j == 0) legal = count;
                for (int i = 0; i < k; i++) reply[i] = i < count ? 1f / count : 0;
                reply[k] = reply[k + 1] = 0;
                actor.Accept(reply, j == 0);
            }
            actor.Commit(reply, sims);
            float sum = 0;
            for (int i = 0; i < k; i++)
            {
                Check(reply[i] >= 0 && (i < legal || reply[i] == 0), "visits to padded actions");
                sum += reply[i];
            }
            Check(sum == 1 && reply[k + 12] >= 1, "search depth or normalized visit count");
        }
        Console.WriteLine($"Worker self-test passed: {tested} choices, {rescues} rescues, Plague wins {losses}, 96 searches.");
        return 0;
    }
}
