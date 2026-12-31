using System;
using System.Collections.Generic;
using System.Linq;
using DevTools.Testing;
using UnityEngine.Assertions;
using Verse;

namespace DevTools.Tests;

/// <summary>
/// Every retried test fails on its first attempt only. The last test checks the recorded results.
/// </summary>
[TestFixture(TestType.MainMenu)]
internal class Test_Retry
{
  private readonly Dictionary<string, int> attempts = [];

  private bool IsFirstAttempt(string test)
  {
    attempts.TryGetValue(test, out int count);
    attempts[test] = count + 1;
    return count == 0;
  }

  [Test]
  [Retry(1)]
  private void FailsExpectOnce()
  {
    Expect.IsFalse(IsFirstAttempt(nameof(FailsExpectOnce)), "First attempt");
  }

  [Test]
  [Retry(1)]
  private void ThrowsOnce()
  {
    if (IsFirstAttempt(nameof(ThrowsOnce)))
      throw new InvalidOperationException("First attempt");
  }

  [Test]
  [Retry(1)]
  private void LogsWarningOnce()
  {
    if (IsFirstAttempt(nameof(LogsWarningOnce)))
      Log.Warning("First attempt");
  }

  [TestCase(1)]
  [Retry(1)]
  private void FailsWithArgumentsOnce(int _)
  {
    Expect.IsFalse(IsFirstAttempt(nameof(FailsWithArgumentsOnce)), "First attempt");
  }

  [Test]
  [ExecutionPriority(Priority.Last)]
  private void PassedRetriesLeaveNoFailure()
  {
    ITestGroup fixtureGroup = Test.Current.Parent;
    AssertNoFailure(fixtureGroup);
    foreach (ITestGroup group in fixtureGroup.Children)
    {
      AssertNoFailure(group);
      foreach (ITestGroup testCase in group.Children)
      {
        AssertNoFailure(testCase);
      }
    }
    Assert.IsTrue(attempts.Values.All(count => count == 2));
  }

  private static void AssertNoFailure(ITestGroup group)
  {
    Assert.AreNotEqual(Status.Failed, group.Status, group.Label);
    Assert.IsNull(group.TestContext, group.Label);
    Assert.IsNull(group.FailLabel, group.Label);
    Assert.IsNull(group.FailMessage, group.Label);
    Assert.IsNull(group.Exception, group.Label);
    Assert.IsNull(group.StackTrace, group.Label);
  }
}
