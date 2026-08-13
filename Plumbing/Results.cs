namespace CrdbEfConcurrency.Plumbing;

public static class Results
{
    private static readonly List<(string Name, bool Ok)> Recorded = new();

    public static void Record(string name, bool ok) => Recorded.Add((name, ok));

    public static bool PrintSummary()
    {
        Console.WriteLine("\nSUMMARY\n=======");
        foreach (var (name, ok) in Recorded)
            Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {name}");

        return Recorded.All(r => r.Ok);
    }
}
