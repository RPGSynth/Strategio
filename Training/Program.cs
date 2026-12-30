using System.Globalization;
using System.IO.MemoryMappedFiles;

namespace SelfPlay;

static class Program
{
    // One mapped buffer and blocking pipe signals for each search phase. Each
    // side owns the buffer until it explicitly passes control to the other.
    static unsafe int Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "--test") return WorkerTests.Run();
        if (args.Length != 9 && !(args.Length == 10 && args[9] == "--square-only"))
        {
            Console.Error.WriteLine("Start this worker through train.py");
            return 2;
        }
        int batch = int.Parse(args[1]), min = int.Parse(args[2]), max = int.Parse(args[3]);
        int k = int.Parse(args[4]), sims = int.Parse(args[5]), seed = int.Parse(args[6]);
        int threads = int.Parse(args[7]);
        double plagueRate = double.Parse(args[8], CultureInfo.InvariantCulture);
        if (sims < 1)
        {
            Console.Error.WriteLine("Every move requires at least one search simulation.");
            return 2;
        }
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
        var workers = new Actor[batch];
        for (int i = 0; i < batch; i++)
            workers[i] = new Actor(unchecked(seed + 65537 * i), min, max, k, plagueRate, squareOnly: args.Length == 10);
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
            Action<int> observe = i => workers[i].Observe((byte*)start + i * bytes, true);
            Action<int> advance = i =>
            {
                var actor = workers[i];
                float* prediction = (float*)replies + i * (k + Actor.InfoSize);
                actor.Accept(prediction, round == 0);
                if (round == sims) actor.Commit(prediction, sims);
                else actor.Observe((byte*)start + i * bytes, false);
            };
            while (true)
            {
                Parallel.For(0, batch, parallel, observe);
                if (Signal('R') != '.') return 0;
                for (round = 0; round <= sims; round++)
                {
                    if (round > 0 && Signal('S') != '.') return 0;
                    Parallel.For(0, batch, parallel, advance);
                }
                if (Signal('T') != '.') return 0;
            }
        }
        finally { view.SafeMemoryMappedViewHandle.ReleasePointer(); }
    }
}
