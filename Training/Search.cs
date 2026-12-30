using Strategio;

namespace SelfPlay;

// Each seat has its own return. A Plague victory gives BOTH players -1,
// and the last player of a round can open the next one.
readonly record struct Values(float Zero, float One)
{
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
    internal Values Estimate { get; private set; }
    internal ReadOnlySpan<float> Priors => prior;
    internal int Visits => visits;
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

    // Ahrens-Dieter GS sampler for Gamma(alpha, 1) with alpha below one.
    // Normalizing independent samples gives a symmetric Dirichlet vector.
    static double Gamma(Random rng)
    {
        const double alpha = .3;
        const double b = 1 + alpha / Math.E;
        while (true)
        {
            double p = b * rng.NextDouble();
            if (p == 0) continue;
            if (p <= 1)
            {
                double x = Math.Pow(p, 1 / alpha);
                if (rng.NextDouble() <= Math.Exp(-x)) return x;
            }
            else
            {
                double x = -Math.Log((b - p) / alpha);
                if (rng.NextDouble() <= Math.Pow(x, alpha - 1)) return x;
            }
        }
    }

    public unsafe void Evaluate(float* prediction, Random exploration = null)
    {
        if (State.Finished)
        {
            Estimate = Values.Terminal(State);
            return;
        }
        int k = Choices.Length;
        // The network reports (to move, opponent). Store absolute seats so
        // repeated moves and a shared loss never require negating a value.
        int seat = State.Seat;
        Estimate = new Values(prediction[k + seat], prediction[k + 1 - seat]);
        if (!float.IsFinite(Estimate.Zero) || !float.IsFinite(Estimate.One))
            throw new InvalidOperationException("Invalid neural values.");
        prior ??= new float[Count];
        double mass = 0;
        for (int i = 0; i < Count; i++)
        {
            if (prediction[i] < 0) throw new InvalidOperationException("Negative policy probability.");
            mass += prediction[i];
        }
        if (!(mass > 0) || !double.IsFinite(mass)) throw new InvalidOperationException("Invalid policy mass.");
        for (int i = 0; i < Count; i++) prior[i] = (float)(prediction[i] / mass);

        if (exploration == null || Parent != null || Count == 1) return;
        Span<double> noise = stackalloc double[Count];
        double total = 0;
        for (int i = 0; i < Count; i++) total += noise[i] = Gamma(exploration);
        for (int i = 0; i < Count; i++)
            prior[i] = (float)(.75 * prior[i] + .25 * noise[i] / total);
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
            // PUCT uses the sum of outgoing visits. A non-root node's first
            // evaluation backed up its incoming edge only. Start at unit
            // scale so the first simulation follows the highest prior.
            int outgoing = node.visits - (node.Parent == null ? 0 : 1);
            float explore = 2.4f * MathF.Sqrt(Math.Max(1, outgoing));
            float max = float.NegativeInfinity;
            for (int i = 0; i < node.Count; i++)
            {
                var child = node.children[i];
                float q = child == null ? 0 :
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
            node.sum0 += Estimate.Zero;
            node.sum1 += Estimate.One;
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
        if (State.Turn * 2 >= State.TotalTurns) return MostVisited();
        int ticket = rng.Next(visits);
        for (int i = 0; i < Count; i++)
            if ((ticket -= VisitsAt(i)) < 0) return i;
        throw new InvalidOperationException("Search has no matching visit.");
    }
}

sealed class Actor
{
    public const int InfoSize = 13;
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
        leaf.Evaluate(prediction, evaluation ? null : rng);
        if (!first) leaf.Backup();
    }

    public unsafe void Commit(float* output, int sims)
    {
        // Python reuses this row for predictions. Republish the first final
        // result until every other match in the paired batch has finished.
        if (finalRow != null)
        {
            finalRow.AsSpan().CopyTo(new Span<float>(output, k + InfoSize));
            return;
        }
        if (sims < 1 || root.Visits != sims) throw new InvalidOperationException("Incomplete search.");
        int selected = evaluation ? root.MostVisited() : root.PlayIndex(rng);
        for (int i = 0; i < k; i++)
            output[i] = i < root.Count ? root.VisitsAt(i) / (float)sims : 0;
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
        info[1] = !game.Finished ? 0 : game.PlagueWins ? 4 :
            game.Map.Scores[0] > game.Map.Scores[1] ? 1 : game.Map.Scores[1] > game.Map.Scores[0] ? 2 : 3;
        if (evaluation && game.Finished) finalRow = new ReadOnlySpan<float>(output, k + InfoSize).ToArray();
        root = leaf = null;
    }
}
