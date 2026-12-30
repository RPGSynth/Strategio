using Strategio;

namespace SelfPlay;

static class WorkerTests
{
    static void Check(bool ok, string issue)
    {
        if (!ok) throw new InvalidOperationException("Worker self-test failed: " + issue);
    }

    public static unsafe int Run()
    {
        // With cooled visits 3:2, a rounded-up float draw left a residual
        // of 4.77e-7 after both weights were subtracted, aborting training.
        float[] tail = { 0, MathF.Pow(3, 2.5f), MathF.Pow(2, 2.5f), 0 };
        Check(Node.SampleVisits(tail, Math.BitDecrement(1d)) == 2, "visit sampler upper endpoint");
        Check(Node.SampleVisits(tail, 0) == 1, "visit sampler lower endpoint");
        Check(Node.SampleVisits(new float[] { 1, 0, 1 }, .5) == 2, "visit sampler zero-weight gap");
        const int side = 16, k = 16, sims = 8;
        byte* row = stackalloc byte[Encoder.Bytes(side, k)];
        float* globals = (float*)row;
        short* moves = (short*)(globals + Encoder.Globals);
        byte* board = (byte*)(moves + k * Encoder.ActionShorts);
        var rng = new Random(4080);
        int broken = 0, smallerDraws = 0, kinds = 0, tested = 0, rescues = 0, losses = 0, wins = 0;
        int blackTactics = 0, openingTactics = 0, skips = 0, finalBuilds = 0, penultimateTactics = 0, bonus = 0;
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
                game.Map.Plagued == game.LastBlack.Count && (game.Map.Plagued > 0) == plague, "pre-action Plague state");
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
                if (game.Map.PlagueScore > game.Map.Plagued * Territory.Unit) bonus++;
                Check(globals[12] == 0 && globals[19] == game.SkipCount(1 - seat), "skip observation");
                Check(globals[13] == 0 && globals[20] == 0, "reserved checkpoint inputs");
                Check(globals[95] == (game.SmallerNextDraw ? 1 : 0), "siege response flag");
                if (game.SmallerNextDraw) smallerDraws++;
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
                    if (move.Kind is 1 or 2 or 4)
                    {
                        int id = game.PieceId[move.TargetX, move.TargetY];
                        var target = game.PieceCells(id);
                        int paid = branch.LastSkipped.Count(p => p == seat) + branch.SkipCount(seat);
                        Check(paid == (move.Kind == 4 ? 2 : 1), "tactic pays scheduled turns");
                        if (move.Kind == 4)
                            Check(game.CanPierce && game.Fortified(id) && !branch.Fortified(id) &&
                                branch.PieceId[move.TargetX, move.TargetY] != id, "piercing kills a shielded target");
                        if (move.Kind == 1 && game.Fortified(id))
                        {
                            Check(!branch.Fortified(id) && branch.PieceId[move.TargetX, move.TargetY] == id, "shield stripped");
                            broken++;
                        }
                        if (move.Kind == 2)
                            Check(!game.Fortified(id) && branch.Fortified(id) &&
                                branch.TileCount(seat) == game.TileCount(seat), "sacrificed reinforcement");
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
                        Check((branch.PieceId[p.x, p.y] == turn + 1) == (move.Kind != 2), "placed or sacrificed shape");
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
            bool lost = plague && game.Map.Combined <= game.Map.PlagueScore;
            Check(Values.Terminal(game) == (lost ? new Values(-1, -1) : new Values(sign, -sign)), "terminal returns");
            if (lost) losses++;
            else if (sign != 0) wins++;
        }
        Check(openingTactics == 6, "missing opening Plague attacks or shields");
        Check(finalBuilds > 0 && penultimateTactics == 6, "missing build-only final turns or preceding tactics");
        Check(blackTactics == 22 && broken > 0 && skips > 0 && bonus > 0, "missing black tactics, skips, or territory");
        Check(smallerDraws > 0, "missing siege response in observations");
        Check(kinds == 31 && losses > 0 && wins > 0 && rescues > 0, "missing outcome, tactic or fallback coverage");

        // Drive the same observation / reply cycle as the mapped worker using
        // uniform policy weights and neutral value estimates in place of CUDA.
        var actor = new Actor(105, 4, side, k, .5, -1);
        float* reply = stackalloc float[k + 13];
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
        Console.WriteLine($"Worker self-test passed: {tested} choices, {rescues} rescues, {losses} Plague losses, 96 searches.");
        return 0;
    }
}
