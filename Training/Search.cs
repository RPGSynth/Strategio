using Strategio;

namespace SelfPlay;

// Each seat has its own return. A Plague victory gives BOTH players -1,
// and the last player of a round can open the next one.
readonly record struct Values(float Zero, float One)
{
    public float For(int seat) => seat == 0 ? Zero : One;
    public static Values Terminal(Match game)
    {
        if (game.PlagueWins) return new(-1, -1);
        int score = game.Map.Scores[0].CompareTo(game.Map.Scores[1]);
        return new(score, -score);
    }
}

sealed class Node
{
    internal readonly Match State;
    internal readonly Choice[] Choices;
    internal readonly int Count;
    float[] prior;
    Node[] children;
    internal readonly Node Parent;
    int visits;
    float sum0, sum1;
    Values initial;
    public int VisitsAt(int i) => children?[i]?.visits ?? 0;

    public Node(Match m, int k, Random rng, Node parent = null, Choice[] storage = null)
    {
        State = m;
        Parent = parent;
        if (m.Finished) return;
        Choices = storage ?? new Choice[k];
        Count = Actions.Generate(m, rng, Choices);
        if (Count == 0) throw new InvalidOperationException("No legal action in a live state.");
    }

    // One network evaluation per new leaf, amortized over many games.
    // A small score/material estimate gives an untrained net a useful
    // starting signal. Supervision always uses real game results.
    public unsafe void Evaluate(float* prediction, Random rng, bool training)
    {
        if (State.Finished)
        {
            initial = Values.Terminal(State);
            return;
        }
        int k = Choices.Length;
        prior ??= new float[Count];
        float noise = training && Parent == null ? .22f : 0;
        Span<float> random = stackalloc float[Count];
        float total = 0;
        if (noise > 0)
            for (int i = 0; i < Count; i++)
            {
                random[i] = -MathF.Log(1 - (float)(.999999 * rng.NextDouble()));
                total += random[i];
            }
        // Temper the network prior during search. With a small search
        // budget a premature spike can otherwise lock in the first tactic.
        float norm = 0;
        for (int i = 0; i < Count; i++)
            norm += prior[i] = MathF.Sqrt(prediction[i]);
        for (int i = 0; i < Count; i++)
            prior[i] = (1 - noise) * prior[i] / norm + (noise == 0 ? 0 : noise * random[i] / total);
        if (!training) return;
        int seat = State.Seat;
        float a = prediction[k + seat], b = prediction[k + 1 - seat];
        // Project both scores independently. A seat with more playable
        // material can overtake the current leader before the final count.
        float score0 = (float)State.Map.Scores[0] / Territory.Unit + State.PlayableTiles(0);
        float score1 = (float)State.Map.Scores[1] / Territory.Unit + State.PlayableTiles(1);
        float hint = MathF.Tanh((score0 - score1) / 4f);
        float plague = (float)State.Map.PlagueScore / Territory.Unit + (float)State.ProjectedGrowth;
        // This is a leaf heuristic only. Final labels come from Match.
        float risk = State.Map.Plagued > 0 ?
            .5f * (1 - MathF.Tanh((MathF.Max(score0, score1) - plague) / MathF.Sqrt(4 + 2 * State.Remaining))) : 0;
        float difference = hint * (1 - risk);
        initial = new(.68f * a + .32f * (difference - risk), .68f * b + .32f * (-difference - risk));
    }

    public Node Descend(Random rng, out int depth, Choice[] storage = null)
    {
        Node node = this;
        depth = 0;
        while (!node.State.Finished)
        {
            // Most leaves are evaluated only once and never have children.
            node.children ??= new Node[node.Count];
            int seat = node.State.Seat, best = 0;
            float explore = 2.4f * MathF.Sqrt(1 + node.visits);
            float max = float.NegativeInfinity;
            for (int i = 0; i < node.Count; i++)
            {
                var child = node.children[i];
                float q = child == null ? node.initial.For(seat) - .04f :
                    (seat == 0 ? child.sum0 : child.sum1) / child.visits;
                float utility = q + explore * node.prior[i] / (1 + (child?.visits ?? 0));
                if (utility > max) { best = i; max = utility; }
            }
            depth++;
            if (node.children[best] == null)
            {
                // Sample a hypothetical response when the edge is first
                // expanded. Never use the actual game's future random seed.
                var next = node.State.Fork(rng.Next());
                if (!node.Choices[best].Apply(next)) throw new InvalidOperationException("Illegal search action");
                return node.children[best] = new Node(next, node.Choices.Length, rng, node, storage);
            }
            node = node.children[best];
        }
        return node;
    }

    public void Backup()
    {
        for (Node node = this; node != null; node = node.Parent)
        {
            node.visits++;
            node.sum0 += initial.Zero;
            node.sum1 += initial.One;
        }
    }

    public int MostVisited()
    {
        int best = 0;
        for (int i = 1; i < Count; i++)
            if (VisitsAt(i) > VisitsAt(best)) best = i;
        return best;
    }

    public int PlayIndex(Random rng)
    {
        // Sample visit counts, cooling in the second half of a match.
        float power = State.Turn * 2 < State.TotalTurns ? 1f : 2.5f;
        Span<float> weights = stackalloc float[Count];
        for (int i = 0; i < Count; i++) weights[i] = MathF.Pow(VisitsAt(i), power);
        return SampleVisits(weights, rng.NextDouble());
    }

    internal static int SampleVisits(ReadOnlySpan<float> weights, double draw)
    {
        // A draw just below 1 can round to 1 in float. Accumulate in the
        // same order twice so subtractive rounding never loses the tail.
        double total = 0;
        int last = -1;
        for (int i = 0; i < weights.Length; i++)
        {
            if (weights[i] > 0) last = i;
            total += weights[i];
        }
        if (last < 0 || !double.IsFinite(total)) throw new InvalidOperationException("Invalid search policy");
        double threshold = draw * total, cumulative = 0;
        for (int i = 0; i < last; i++)
            if (threshold < (cumulative += weights[i])) return i;
        return last;
    }
}

sealed class Actor
{
    public const int InfoSize = 14;
    readonly Random rng;
    readonly Random deals;
    readonly int min, max, k;
    readonly bool evaluation, squareOnly;
    readonly double plagueRate;
    readonly int[] deal = new int[21];
    // At most one new nonterminal node per evaluation. Keep just its value
    // buffer across turns, never the tree or a reference to a past board.
    readonly List<Choice[]> buffers = new();
    Match game;
    bool searched;
    Node root, leaf;
    int evaluations, maxDepth;
    float[] finalRow;
    public int DecisionSeat => finalRow == null ? game.Seat : -1;

    public Actor(int seed, int min, int max, int k, double plagueRate, bool evaluation = false, bool squareOnly = false)
    {
        this.min = min;
        this.max = max;
        this.k = k;
        this.plagueRate = plagueRate;
        this.evaluation = evaluation;
        this.squareOnly = squareOnly;
        rng = new Random(seed ^ 0x135799);
        deals = new Random(seed);
    }

    Choice[] BufferAt(int index)
    {
        if (index == buffers.Count) buffers.Add(new Choice[k]);
        return buffers[index];
    }

    void Start()
    {
        searched = false;
        bool enabled = deals.NextDouble() < plagueRate;
        int low = enabled ? Math.Max(min, Rules.Minimum) : min;
        int w = deals.Next(low, max + 1);
        int h = squareOnly || deals.Next(2) == 0 ? w : deals.Next(low, max + 1);
        var rules = new Rules { Width = w, Height = h, Players = 2, PlagueEnabled = enabled };
        game = new Match(rules, deals.Next(), deals.Next(2));
        Array.Clear(deal);
        foreach (var shape in game.Tray(0)) deal[Encoder.TypeOf(shape)]++;
    }

    public unsafe void Observe(byte* row, bool first)
    {
        if (finalRow != null) return;
        if (first)
        {
            if (game == null || game.Finished) Start();
            root = leaf = new Node(game, k, rng, storage: BufferAt(0));
            evaluations = 1;
            maxDepth = 0;
        }
        else
        {
            leaf = root.Descend(rng, out int depth, BufferAt(evaluations));
            maxDepth = Math.Max(maxDepth, depth);
            if (leaf.State.Finished)
            {
                // This slot is ignored on backup, and reusing its last
                // observation keeps all CUDA batches a fixed shape.
                return;
            }
            evaluations++;
        }
        Encoder.Write(row, max, leaf.State, leaf, deal);
    }

    public unsafe void Accept(float* prediction, bool first)
    {
        if (finalRow != null) return;
        leaf.Evaluate(prediction, rng, training: true);
        if (!first) leaf.Backup();
    }

    public unsafe void Commit(float* output, int sims, bool direct = false)
    {
        // Python reuses this row for predictions. Republish the first final
        // result until every other match in the paired batch has finished.
        if (finalRow != null)
        {
            finalRow.AsSpan().CopyTo(new Span<float>(output, k + InfoSize));
            return;
        }
        // A fast move uses only the model's legal root weights. Read them
        // before clearing the visit targets in this same shared-memory row.
        int selected = 0;
        if (direct && game.Setup.PlagueEnabled)
        {
            // Greedy duels against a shared hazard overuse sieges. Preserve
            // the learned mix of builds and tactics on these fast turns.
            selected = Node.SampleVisits(new ReadOnlySpan<float>(output, root.Count), rng.NextDouble());
        }
        else if (direct)
        {
            for (int i = 1; i < root.Count; i++)
                if (output[i] > output[selected]) selected = i;
            if (!(output[selected] > 0) || !float.IsFinite(output[selected]))
                throw new InvalidOperationException("Invalid direct policy");
        }
        else selected = evaluation ? root.MostVisited() : root.PlayIndex(rng);
        for (int i = 0; i < k; i++)
            output[i] = i < root.Count && sims > 0 ? root.VisitsAt(i) / (float)sims : 0;
        float* info = output + k;
        info[0] = game.Seat;
        info[2] = game.Setup.PlagueEnabled ? 1 : 0;
        info[3] = game.Setup.Width; info[4] = game.Setup.Height;
        info[5] = game.Turn; info[6] = game.TotalTurns;
        info[7] = (float)game.Map.Scores[0] / Territory.Unit;
        info[8] = (float)game.Map.Scores[1] / Territory.Unit;
        info[9] = (float)game.Map.PlagueScore / Territory.Unit;
        var action = root.Choices[selected];
        info[10] = action.Kind;
        info[11] = evaluations;
        info[12] = maxDepth;
        if (!action.Apply(game) || game.Scouting) throw new InvalidOperationException("Illegal self-play move");
        searched |= !direct;
        // Even a very short game must supply a real search target. After
        // this move the next action can consume its own slot, the other
        // seat's outstanding skips and up to two new skips for the actor.
        info[13] = !searched && !game.Finished &&
            game.Remaining <= 1 + game.SkipCount(1 - game.Seat) +
            (game.CanPierce ? 2 : game.CanUseTactics ? 1 : 0) ? 1 : 0;
        info[1] = !game.Finished ? 0 : game.PlagueWins ? 4 :
            game.Map.Scores[0] > game.Map.Scores[1] ? 1 : game.Map.Scores[1] > game.Map.Scores[0] ? 2 : 3;
        if (evaluation && game.Finished) finalRow = new ReadOnlySpan<float>(output, k + InfoSize).ToArray();
        root = leaf = null;
    }
}
