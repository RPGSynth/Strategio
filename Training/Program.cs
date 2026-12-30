using System.Globalization;
using System.IO.MemoryMappedFiles;

namespace SelfPlay;

static class Program
{
    internal static Actor[] CreateActors(int batch, int min, int max, int k, int seed, double plagueRate,
        bool evaluation, bool squareOnly = false)
    {
        var workers = new Actor[batch];
        if (!evaluation)
        {
            for (int i = 0; i < batch; i++)
                workers[i] = new Actor(unchecked(seed + 65537 * i), min, max, k, plagueRate, squareOnly: squareOnly);
            return workers;
        }

        // Adjacent rows play the same deal with the models swapped by Python.
        // Stratify the modes across pairs without changing an actor's RNG.
        if (batch < 2 || batch % 2 != 0) throw new ArgumentException("Evaluation requires complete pairs.");
        var modes = new bool[batch / 2];
        Array.Fill(modes, true, 0, (int)Math.Round(modes.Length * plagueRate));
        new Random(seed ^ 0x2548197).Shuffle(modes.AsSpan());
        for (int i = 0; i < batch; i++)
            workers[i] = new Actor(unchecked(seed + 65537 * (i / 2)), min, max, k,
                modes[i / 2] ? 1 : 0, evaluation: true, squareOnly: squareOnly);
        return workers;
    }

    // One mapped buffer, two small blocking pipe signals per batch. Each
    // side owns the buffer until it explicitly passes control to the other.
    static unsafe int Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "--test") return WorkerTests.Run();
        if (args.Length != 10 && !(args.Length == 11 && args[10] == "--square-only"))
        {
            Console.Error.WriteLine("Start this worker through train.py");
            return 2;
        }
        int batch = int.Parse(args[1]), min = int.Parse(args[2]), max = int.Parse(args[3]);
        int k = int.Parse(args[4]), sims = int.Parse(args[5]), seed = int.Parse(args[6]);
        int threads = int.Parse(args[7]);
        double plagueRate = double.Parse(args[8], CultureInfo.InvariantCulture);
        if (args[9] is not ("play" or "duel"))
        {
            Console.Error.WriteLine("Expected worker mode 'play' or 'duel'.");
            return 2;
        }
        bool test = args[9] == "duel";
        int bytes = Encoder.Bytes(max, k);
        using var file = new FileStream(args[0], FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
        using var buffer = MemoryMappedFile.CreateFromFile(file, null, 0, MemoryMappedFileAccess.ReadWrite,
            HandleInheritability.None, leaveOpen: true);
        using var view = buffer.CreateViewAccessor();
        if (file.Length != (long)batch * (bytes + 4 * (k + Actor.InfoSize))) throw new InvalidOperationException("Protocol size mismatch");
        using var input = Console.OpenStandardInput();
        using var output = Console.OpenStandardOutput();
        int Signal(char stage)
        {
            output.WriteByte((byte)stage);
            output.Flush();
            return input.ReadByte();
        }
        if (test && sims < 1) throw new ArgumentException("Evaluation requires at least one simulation.");
        var workers = CreateActors(batch, min, max, k, seed, plagueRate, test, squareOnly: args.Length == 11);
        var parallel = new ParallelOptions { MaxDegreeOfParallelism = threads };
        byte* ptr = null;
        view.SafeMemoryMappedViewHandle.AcquirePointer(ref ptr);
        try
        {
            nint start = (nint)ptr;
            nint replies = start + batch * bytes;
            // Each actor owns both of its rows. Accept the previous prediction
            // and prepare the next leaf (or commit) in a single parallel pass.
            int round = 0;
            Action<int> observe = i =>
            {
                workers[i].Observe((byte*)start + i * bytes, true);
                // The deciding model evaluates its entire tree, even when
                // the simulated leaf belongs to the opposite seat.
                if (test) ((float*)replies)[i * (k + Actor.InfoSize) + k] = workers[i].DecisionSeat;
            };
            Action<int> advance = i =>
            {
                var actor = workers[i];
                float* prediction = (float*)replies + i * (k + Actor.InfoSize);
                actor.Accept(prediction, round == 0);
                if (round == sims) actor.Commit(prediction, sims);
                else actor.Observe((byte*)start + i * bytes, false);
            };
            Action<int> fast = i => workers[i].Commit((float*)replies + i * (k + Actor.InfoSize), 0, direct: true);
            while (true)
            {
                Parallel.For(0, batch, parallel, observe);
                int command = Signal(test ? 'D' : 'R');
                if (command == 'F' && args[9] == "play")
                    Parallel.For(0, batch, parallel, fast);
                else
                {
                    if (command != '.') return 0;
                    for (round = 0; round <= sims; round++)
                    {
                        if (round > 0 && Signal('S') != '.') return 0;
                        Parallel.For(0, batch, parallel, advance);
                    }
                }
                if (Signal('T') != '.') return 0;
            }
        }
        finally { view.SafeMemoryMappedViewHandle.ReleasePointer(); }
    }
}
