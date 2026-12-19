using System.Reflection;
using System.Runtime.Loader;

namespace Gist.Api.Parity;

internal static class Program
{
    private const string InventoryResourceSuffix = "contract-inventory.json";

    private static int Main(string[] args)
    {
        try
        {
            return Run(args, Console.Out, Console.Error);
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"parity failed: {exception.GetType().Name}: {exception.Message}");
            return 1;
        }
    }

    internal static int Run(string[] args, TextWriter stdout, TextWriter stderr)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(stdout);
        ArgumentNullException.ThrowIfNull(stderr);
        if (args.Length > 1)
        {
            stderr.WriteLine("usage: dotnet run --project tools/Parity -- [path/to/contract.md]");
            return 2;
        }

        string? contractPath = args.Length == 1 ? args[0] : null;
        ContractInventory inventory;
        try
        {
            inventory = InventoryParser.Parse(LoadEmbeddedInventory());
        }
        catch (FormatException exception)
        {
            stderr.WriteLine($"malformed inventory: {exception.Message}");
            return 1;
        }

        ContractInventory? contract = null;
        if (contractPath is not null)
        {
            if (!File.Exists(contractPath))
            {
                stderr.WriteLine($"contract file not found: {contractPath}");
                return 1;
            }

            try
            {
                contract = ContractParser.Parse(File.ReadAllText(contractPath));
            }
            catch (FormatException exception)
            {
                stderr.WriteLine($"malformed contract '{contractPath}': {exception.Message}");
                return 1;
            }
        }

        string? repoRoot = FindRepoRoot(Directory.GetCurrentDirectory())
            ?? FindRepoRoot(AppContext.BaseDirectory);
        if (repoRoot is null)
        {
            stderr.WriteLine("could not locate repository root (Gist.Api.sln) for test discovery");
            return 1;
        }

        string testAssemblyPath;
        try
        {
            testAssemblyPath = FindTestAssembly(repoRoot);
        }
        catch (FileNotFoundException exception)
        {
            stderr.WriteLine(exception.Message);
            return 1;
        }

        Assembly testAssembly;
        try
        {
            testAssembly = LoadTestAssembly(testAssemblyPath);
        }
        catch (Exception exception) when (exception is BadImageFormatException or FileLoadException or IOException)
        {
            stderr.WriteLine($"failed to load test assembly '{testAssemblyPath}': {exception.Message}");
            return 1;
        }

        ApiInspection api = ApiInspector.Inspect(typeof(Gist.Api.GistClient).Assembly);
        TestDiscoveryResult discovery = TestDiscovery.Discover(testAssembly);
        ParityResult result = ParityChecker.Evaluate(inventory, contract, api, discovery);
        foreach (string line in result.ReportLines)
        {
            stdout.WriteLine(line);
        }

        if (!result.Success)
        {
            foreach (string error in result.Errors)
            {
                stderr.WriteLine($"ERROR: {error}");
            }

            stderr.WriteLine($"parity failed with {result.Errors.Count} error(s)");
            return 1;
        }

        return 0;
    }

    private static string LoadEmbeddedInventory()
    {
        Assembly assembly = typeof(ParityChecker).Assembly;
        string? resourceName = assembly
            .GetManifestResourceNames()
            .SingleOrDefault(name => name.EndsWith(InventoryResourceSuffix, StringComparison.Ordinal));
        if (resourceName is null)
        {
            throw new FormatException("embedded contract-inventory.json resource was not found");
        }

        using Stream? stream = assembly.GetManifestResourceStream(resourceName);
        if (stream is null)
        {
            throw new FormatException("embedded contract-inventory.json resource could not be opened");
        }

        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static string? FindRepoRoot(string start)
    {
        if (string.IsNullOrWhiteSpace(start))
        {
            return null;
        }

        DirectoryInfo? directory = new(Path.GetFullPath(start));
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Gist.Api.sln")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        return null;
    }

    private static string FindTestAssembly(string repoRoot)
    {
        string baseDirectory = Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);
        string configuration = Path.GetFileName(Path.GetDirectoryName(baseDirectory) ?? string.Empty);
        string[] configurations = configuration is "Debug" or "Release"
            ? [configuration, configuration == "Debug" ? "Release" : "Debug"]
            : ["Debug", "Release"];
        foreach (string candidateConfiguration in configurations)
        {
            string candidate = Path.Combine(
                repoRoot,
                "tests",
                "Gist.Api.Tests",
                "bin",
                candidateConfiguration,
                "net10.0",
                "Gist.Api.Tests.dll");
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new FileNotFoundException(
            $"test assembly not found under {Path.Combine(repoRoot, "tests", "Gist.Api.Tests", "bin")}; build the tests before running parity");
    }

    private static Assembly LoadTestAssembly(string path)
    {
        string fullPath = Path.GetFullPath(path);
        string directory = Path.GetDirectoryName(fullPath)!;
        AssemblyLoadContext.Default.Resolving += (_, name) =>
        {
            string candidate = Path.Combine(directory, $"{name.Name}.dll");
            return File.Exists(candidate) ? AssemblyLoadContext.Default.LoadFromAssemblyPath(candidate) : null;
        };
        return AssemblyLoadContext.Default.LoadFromAssemblyPath(fullPath);
    }
}
