using System.Globalization;
using Myosteady.Core.Simulation;

var markdown = BenchmarkRunner.ToMarkdown(BenchmarkRunner.RunAll());

if (args.Length >= 2 && args[0] == "--out")
{
    var path = Path.GetFullPath(args[1]);
    Directory.CreateDirectory(Path.GetDirectoryName(path) ?? ".");
    File.WriteAllText(path, markdown);
    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"Wrote benchmark table to {path}"));
    return 0;
}

Console.Write(markdown);
return 0;
