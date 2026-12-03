using System.Diagnostics;
using DevTools.Benchmarking;
using DevTools.Testing;
using UnityEngine.Assertions;

namespace DevTools.Tests;

[TestFixture(TestType.MainMenu)]
internal class Test_BenchmarkResult
{
  [TestCase(Benchmark.Measurement.Auto)]
  [TestCase(Benchmark.Measurement.Seconds)]
  [TestCase(Benchmark.Measurement.Milliseconds)]
  [TestCase(Benchmark.Measurement.Microseconds)]
  [TestCase(Benchmark.Measurement.Nanoseconds)]
  private void ElapsedMillisecondsDoesNotDependOnTheMeasurement(Benchmark.Measurement measurement)
  {
    long second = Stopwatch.Frequency;
    Benchmark.Result result = new([second, 2 * second], samples: 2, measurement);
    Assert.AreEqual(3000L, result.ElapsedMilliseconds);
  }
}
