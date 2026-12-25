// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using AwesomeAssertions;
using Xunit;

namespace EricksonLopez.Events.Performance.Tests;

[Trait("Category", "Performance")]
public sealed class Section43BenchmarkInterpolationAdversarialTests
{
    private readonly Func<IReadOnlyList<double>, double, double> _computePercentile;

    public Section43BenchmarkInterpolationAdversarialTests()
    {
        // Dynamically load the compiled EricksonLopez.Events.Benchmarks assembly to challenge the exact production method
        var benchmarksAssemblyPath = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory,
            "..", "..", "..", "..", "..",
            "benchmarks", "EricksonLopez.Events.Benchmarks", "bin", "Release", "net10.0", "EricksonLopez.Events.Benchmarks.dll"));

        if (!File.Exists(benchmarksAssemblyPath))
        {
            // Fallback for debug/current configurations
            benchmarksAssemblyPath = Path.GetFullPath(Path.Combine(
                AppContext.BaseDirectory,
                "..", "..", "..", "..", "..",
                "benchmarks", "EricksonLopez.Events.Benchmarks", "bin", "Debug", "net10.0", "EricksonLopez.Events.Benchmarks.dll"));
        }

        File.Exists(benchmarksAssemblyPath).Should().BeTrue($"Benchmarks assembly must exist at {benchmarksAssemblyPath}");

        var assembly = Assembly.LoadFrom(benchmarksAssemblyPath);
        var p999Type = assembly.GetType("EricksonLopez.Events.Benchmarks.P999Column");
        p999Type.Should().NotBeNull("P999Column must exist in EricksonLopez.Events.Benchmarks");

        var method = p999Type!.GetMethod("ComputePercentile", BindingFlags.Public | BindingFlags.Static);
        method.Should().NotBeNull("ComputePercentile must be a public static method on P999Column");

        _computePercentile = method!.CreateDelegate<Func<IReadOnlyList<double>, double, double>>();
    }

    [Fact]
    public void ComputePercentile_N1_ReturnsSingleSampleDirectly()
    {
        // Case 1: N = 1 sample
        var samples = new[] { 42.75 };

        double result = _computePercentile(samples, 0.999);

        result.Should().Be(42.75, "N=1 sample distribution must return the single sample value");
    }

    [Fact]
    public void ComputePercentile_N2_InterpolatesBetweenMinAndMax()
    {
        // Case 2: N = 2 samples
        // r = 0.999 * (2 - 1) = 0.999, k = 0, d = 0.999
        // Q(0.999) = 10.0 + 0.999 * (20.0 - 10.0) = 19.99
        var samples = new[] { 10.0, 20.0 };

        double result = _computePercentile(samples, 0.999);

        result.Should().BeApproximately(19.99, 1e-9, "N=2 samples must interpolate between min (10.0) and max (20.0)");
    }

    [Fact]
    public void ComputePercentile_N3_VerifiesHyndmanFanType7Formula()
    {
        // Case 3: N = 3 samples
        // Given sorted samples x0 = 100.0, x1 = 200.0, x2 = 300.0
        // r = 0.999 * (3 - 1) = 1.998
        // k = floor(1.998) = 1
        // d = 1.998 - 1 = 0.998
        // Q(0.999) = x1 + 0.998 * (x2 - x1) = 200.0 + 0.998 * (300.0 - 200.0) = 299.8
        var samples = new[] { 100.0, 200.0, 300.0 };

        double result = _computePercentile(samples, 0.999);

        double expected = samples[1] + 0.998 * (samples[2] - samples[1]);
        expected.Should().Be(299.8);
        result.Should().BeApproximately(expected, 1e-9, "N=3 samples must yield x1 + 0.998 * (x2 - x1)");
    }

    [Fact]
    public void ComputePercentile_N1000_AccuratelyComputes999thPercentile()
    {
        // Case 4: N = 1000 sorted samples: 1.0, 2.0, ..., 1000.0
        // r = 0.999 * (1000 - 1) = 0.999 * 999 = 998.001
        // k = floor(998.001) = 998
        // d = 998.001 - 998 = 0.001
        // x998 = 999.0, x999 = 1000.0
        // Q(0.999) = 999.0 + 0.001 * (1000.0 - 999.0) = 999.001
        var samples = new double[1000];
        for (int i = 0; i < 1000; i++)
        {
            samples[i] = i + 1.0;
        }

        double result = _computePercentile(samples, 0.999);

        result.Should().BeApproximately(999.001, 1e-9, "N=1000 linear distribution must yield exactly 999.001");
    }

    [Fact]
    public void ComputePercentile_UnsortedSamples_SortsBeforeInterpolating()
    {
        // Unsorted inputs must produce identical results to sorted inputs
        var unsortedN3 = new[] { 300.0, 100.0, 200.0 };
        double resultN3 = _computePercentile(unsortedN3, 0.999);
        resultN3.Should().BeApproximately(299.8, 1e-9);

        // Reverse sorted N=1000
        var reverseN1000 = new double[1000];
        for (int i = 0; i < 1000; i++)
        {
            reverseN1000[i] = 1000.0 - i;
        }
        double resultReverse = _computePercentile(reverseN1000, 0.999);
        resultReverse.Should().BeApproximately(999.001, 1e-9);
    }

    [Fact]
    public void ComputePercentile_UniformSamples_ReturnsUniformConstant()
    {
        var uniform = Enumerable.Repeat(77.7, 50).ToArray();
        double result = _computePercentile(uniform, 0.999);
        result.Should().BeApproximately(77.7, 1e-9);
    }

    [Fact]
    public void ComputePercentile_BoundaryPercentiles_ReturnsMinAndMax()
    {
        var samples = new[] { 10.0, 20.0, 30.0, 40.0, 50.0 };

        // p = 0.0 -> min
        double pMin = _computePercentile(samples, 0.0);
        pMin.Should().Be(10.0);

        // p = 1.0 -> max
        double pMax = _computePercentile(samples, 1.0);
        pMax.Should().Be(50.0);

        // p = 0.5 -> median
        double pMedian = _computePercentile(samples, 0.5);
        pMedian.Should().Be(30.0);
    }

    [Fact]
    public void ComputePercentile_NegativeValues_InterpolatesCorrectly()
    {
        // [-100.0, 0.0, 100.0]
        // r = 1.998, k = 1, d = 0.998
        // Q = 0.0 + 0.998 * (100.0 - 0.0) = 99.8
        var samples = new[] { -100.0, 0.0, 100.0 };
        double result = _computePercentile(samples, 0.999);
        result.Should().BeApproximately(99.8, 1e-9);
    }

    [Fact]
    public void ComputePercentile_HighSampleVolume_N10000_YieldsAccurateP999()
    {
        // N = 10,000 samples: 1.0 ... 10000.0
        // r = 0.999 * (10,000 - 1) = 0.999 * 9999 = 9989.001
        // k = 9989
        // d = 0.001
        // x[9989] = 9990.0, x[9990] = 9991.0
        // Q = 9990.0 + 0.001 * 1.0 = 9990.001
        var samples = new double[10_000];
        for (int i = 0; i < 10_000; i++)
        {
            samples[i] = i + 1.0;
        }

        double result = _computePercentile(samples, 0.999);
        result.Should().BeApproximately(9990.001, 1e-9);
    }
}
