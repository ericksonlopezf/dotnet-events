// Copyright © Erickson Lopez. MIT License.
using System;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using EricksonLopez.Events.Showcase.Levels;

namespace EricksonLopez.Events.Showcase;

/// <summary>
/// Dual-mode executable entrypoint for the canonical EricksonLopez.Events showcase.
/// Supports non-interactive CI execution (<c>--all</c> / <c>-a</c>) and interactive console exploration.
/// </summary>
public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        if (!Console.IsOutputRedirected)
        {
            Console.OutputEncoding = Encoding.UTF8;
        }

        ILevel[] levels =
        [
            new Level00_ConceptualAndInvariantFoundation(),
            new Level01_QuickStart(),
            new Level02_ConfigurationAndAotSerialization(),
            new Level03_RealWorldDomainScenarios(),
            new Level04_PipelinesAndGenerators(),
            new Level05_ExecutionAndConcurrency(),
            new Level06_FaultModelsAndRecovery(),
            new Level07_HighThroughputAndZeroAllocation(),
            new Level08_ExtensibilityAndSeams(),
            new Level09_EcosystemAdapters(),
            new Level10_EnterpriseReferenceArchitecture(),
            new Level11_ComprehensiveApiCoverage()
        ];

        bool runAll = args.Any(static arg =>
            string.Equals(arg, "--all", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(arg, "-a", StringComparison.OrdinalIgnoreCase));

        if (runAll || Console.IsInputRedirected)
        {
            return await RunAllLevelsAsync(levels);
        }

        return await RunInteractiveMenuAsync(levels);
    }

    private static async Task<int> RunAllLevelsAsync(ILevel[] levels)
    {
        Console.WriteLine("================================================================================");
        Console.WriteLine(" EricksonLopez.Events — Canonical Executable Showcase (Levels 00 to 11)");
        Console.WriteLine("================================================================================");

        var totalStopwatch = Stopwatch.StartNew();

        foreach (ILevel level in levels.OrderBy(static l => l.LevelNumber))
        {
            Console.WriteLine();
            Console.WriteLine($"--- [LEVEL {level.LevelNumber:D2}] {level.Title} ---");

            var levelStopwatch = Stopwatch.StartNew();
            try
            {
                await level.RunAsync();
                levelStopwatch.Stop();
                Console.WriteLine($"[PASS] Level {level.LevelNumber:D2} completed in {levelStopwatch.Elapsed.TotalMilliseconds:F2} ms.");
            }
            catch (Exception ex)
            {
                levelStopwatch.Stop();
                Console.WriteLine($"[FAIL] Level {level.LevelNumber:D2} failed after {levelStopwatch.Elapsed.TotalMilliseconds:F2} ms: {ex}");
                return 1;
            }
        }

        totalStopwatch.Stop();
        Console.WriteLine();
        Console.WriteLine("================================================================================");
        Console.WriteLine($" [SUCCESS] All {levels.Length} levels passed in {totalStopwatch.Elapsed.TotalMilliseconds:F2} ms.");
        Console.WriteLine("================================================================================");
        return 0;
    }

    private static async Task<int> RunInteractiveMenuAsync(ILevel[] levels)
    {
        while (true)
        {
            if (!Console.IsOutputRedirected)
            {
                Console.Clear();
            }

            Console.WriteLine("================================================================================");
            Console.WriteLine(" EricksonLopez.Events — Interactive Showcase Menu");
            Console.WriteLine("================================================================================");
            foreach (ILevel level in levels.OrderBy(static l => l.LevelNumber))
            {
                Console.WriteLine($"  [{level.LevelNumber,2}] {level.Title}");
            }

            Console.WriteLine("  [ A] Run all levels (00-11)");
            Console.WriteLine("  [ Q] Quit");
            Console.Write("Select an option: ");

            string? input = Console.ReadLine()?.Trim();
            if (string.IsNullOrEmpty(input) || string.Equals(input, "Q", StringComparison.OrdinalIgnoreCase))
            {
                return 0;
            }

            if (string.Equals(input, "A", StringComparison.OrdinalIgnoreCase))
            {
                int exitCode = await RunAllLevelsAsync(levels);
                if (exitCode != 0)
                {
                    return exitCode;
                }
            }
            else if (int.TryParse(input, out int selected) &&
                     levels.FirstOrDefault(l => l.LevelNumber == selected) is { } level)
            {
                try
                {
                    Console.WriteLine();
                    Console.WriteLine($"--- [LEVEL {level.LevelNumber:D2}] {level.Title} ---");
                    await level.RunAsync();
                    Console.WriteLine($"[PASS] Level {level.LevelNumber:D2} completed.");
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[FAIL] Level {level.LevelNumber:D2} failed: {ex}");
                    return 1;
                }
            }
            else
            {
                Console.WriteLine("Invalid selection.");
            }

            Console.Write("Press Enter to continue...");
            Console.ReadLine();
        }
    }
}
