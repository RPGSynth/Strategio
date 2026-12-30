using System.Globalization;
using System.IO.MemoryMappedFiles;

namespace SelfPlay;

static class Program
{
    // One mapped buffer, two small blocking pipe signals per batch. Each
    // side owns the buffer until it explicitly passes control to the other.
    static unsafe int Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "--test") return WorkerTests.Run();
        if (args.Length != 10)
        {
            Console.Error.WriteLine("Start this worker through train.py");
            return 2;
        }
        int batch = int.Parse(args[1]), min = int.Parse(args[2]), max = int.Parse(args[3]);
        int k = int.Parse(args[4]), sims = int.Parse(args[5]), seed = int.Parse(args[6]);
        int threads = int.Parse(args[7]);
        double plagueRate = double.Parse(args[8], CultureInfo.InvariantCulture);
        bool test = args[9] == "eval";
        int bytes = Encoder.Bytes(max, k);
        using var file = new FileStream(args[0], FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
        using var buffer = MemoryMappedFile.CreateFromFile(file, null, 0, MemoryMappedFileAccess.ReadWrite,
            HandleInheritability.None, leaveOpen: true);
        using var view = buffer.CreateViewAccessor();
        if (file.Length != (long)batch * (bytes + 4 * (k + 13))) throw new InvalidOperationException("Protocol size mismatch");
        using var input = Console.OpenStandardInput();
        using var output = Console.OpenStandardOutput();
        bool Signal(char stage)
        {
            output.WriteByte((byte)stage);
            output.Flush();
            return input.ReadByte() == '.';
        }
        var workers = new Actor[batch];
        var parallel = new ParallelOptions { MaxDegreeOfParallelism = threads };
        for (int i = 0; i < batch; i++)
            workers[i] = new Actor(unchecked(seed + 65537 * (test ? i / 2 : i)), min, max, k, plagueRate, test ? i % 2 : -1);
        byte* ptr = null;
        view.SafeMemoryMappedViewHandle.AcquirePointer(ref ptr);
        try
        {
            nint start = (nint)ptr;
            nint replies = start + batch * bytes;
            while (true)
            {
                for (int j = 0; j <= sims; j++)
                {
                    bool first = j == 0;
                    Parallel.For(0, batch, parallel, i => workers[i].Observe((byte*)start + i * bytes, first));
                    if (!Signal(first ? 'R' : 'S')) return 0;
                    Parallel.For(0, batch, parallel, i => workers[i].Accept((float*)replies + i * (k + 13), first));
                }
                Parallel.For(0, batch, parallel, i => workers[i].Commit((float*)replies + i * (k + 13), sims));
                if (!Signal('T')) return 0;
            }
        }
        finally { view.SafeMemoryMappedViewHandle.ReleasePointer(); }
    }
}
