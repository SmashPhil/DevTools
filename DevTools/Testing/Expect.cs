using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using JetBrains.Annotations;
using UnityEngine.Assertions.Comparers;
using Verse;

namespace DevTools.Testing;

[PublicAPI]
public static class Expect
{
  public static void That(Func<bool> validator, string message = null)
  {
    Signal(validator(), nameof(That), message);
  }

  public static void IsTrue(bool condition, string message = null)
  {
    Signal(condition, nameof(IsTrue), message, MessageBuilder.BooleanFailureMessage(true));
  }

  public static void IsFalse(bool condition, string message = null)
  {
    Signal(!condition, nameof(IsFalse), message, MessageBuilder.BooleanFailureMessage(false));
  }

  public static void IsEmpty<T>(IEnumerable<T> collection, string message = null)
  {
    Signal(!collection.Any(), nameof(IsEmpty), message);
  }

  public static void IsNotEmpty<T>(IEnumerable<T> collection, string message = null)
  {
    Signal(collection.Any(), nameof(IsNotEmpty), message);
  }

  public static void All<T>(IEnumerable<T> items, Func<T, bool> validator, string message = null)
  {
    Signal(items.All(validator), nameof(All), message);
  }

  public static void Any<T>(IEnumerable<T> items, Func<T, bool> validator, string message = null)
  {
    Signal(items.Any(validator), nameof(Any), message);
  }

  public static void None<T>(IEnumerable<T> items, Func<T, bool> validator, string message = null)
  {
    Signal(!items.Any(validator), nameof(None), message);
  }

  public static void AreApproximatelyEqual(float expected, float actual, string message = null)
  {
    bool result = FloatComparer.s_ComparerWithDefaultTolerance.Equals(expected, actual);
    Signal(result, nameof(AreApproximatelyEqual), message,
      result ? null : MessageBuilder.GetEqualityMessage(expected, actual, expectEqual: true));
  }

  public static void AreNotApproximatelyEqual(float expected, float actual, string message = null)
  {
    bool result = !FloatComparer.s_ComparerWithDefaultTolerance.Equals(expected, actual);
    Signal(result, nameof(AreNotApproximatelyEqual), message,
      result ? null : MessageBuilder.GetEqualityMessage(expected, actual, expectEqual: false));
  }

  public static void ReferencesAreEqual<T>(T expected, T actual, string message = null) where T : class
  {
    bool result = ReferenceEquals(expected, actual);
    Signal(result, nameof(ReferencesAreEqual), message,
      result ? null : MessageBuilder.GetEqualityMessage(expected, actual, expectEqual: true));
  }

  public static void ReferencesAreNotEqual<T>(T expected, T actual, string message = null) where T : class
  {
    bool result = !ReferenceEquals(expected, actual);
    Signal(result, nameof(ReferencesAreNotEqual), message,
      result ? null : MessageBuilder.GetEqualityMessage(expected, actual, expectEqual: false));
  }

  public static void AreEqual<T>(T expected, T actual, string message = null)
  {
    bool result = EqualityComparer<T>.Default.Equals(expected, actual);
    Signal(result, nameof(AreEqual), message,
      result ? null : MessageBuilder.GetEqualityMessage(expected, actual, expectEqual: true));
  }

  public static void AreNotEqual<T>(T expected, T actual, string message = null)
  {
    bool result = !EqualityComparer<T>.Default.Equals(expected, actual);
    Signal(result, nameof(AreNotEqual), message,
      result ? null : MessageBuilder.GetEqualityMessage(expected, actual, expectEqual: false));
  }

  public static void GreaterThan<T>(T value, T operand, string message = null) where T : IComparable
  {
    bool result = value.CompareTo(operand) > 0;
    Signal(result, nameof(GreaterThan), message,
      result ? null : MessageBuilder.GetComparisonMessage(value, operand, MessageBuilder.NumericalComparison.GreaterThan));
  }

  public static void GreaterThanOrEqualTo<T>(T value, T operand, string message = null)
    where T : IComparable
  {
    bool result = value.CompareTo(operand) > 0 || EqualityComparer<T>.Default.Equals(value, operand);
    Signal(result, nameof(GreaterThanOrEqualTo), message,
      result ? null : MessageBuilder.GetComparisonMessage(value, operand, MessageBuilder.NumericalComparison.GreaterThanOrEqual));
  }

  public static void LessThan<T>(T value, T operand, string message = null) where T : IComparable
  {
    bool result = value.CompareTo(operand) < 0;
    Signal(result, nameof(LessThan), message,
      result ? null : MessageBuilder.GetComparisonMessage(value, operand, MessageBuilder.NumericalComparison.LessThan));
  }

  public static void LessThanOrEqualTo<T>(T value, T operand, string message = null) where T : IComparable
  {
    bool result = value.CompareTo(operand) < 0 || EqualityComparer<T>.Default.Equals(value, operand);
    Signal(result, nameof(LessThanOrEqualTo), message,
      result ? null : MessageBuilder.GetComparisonMessage(value, operand, MessageBuilder.NumericalComparison.LessThanOrEqual));
  }

  public static void IsNull<T>(T obj, string message = null) where T : class
  {
    Signal(obj == null, nameof(IsNull), message, MessageBuilder.NullFailureMessage(obj, expectNull: true));
  }

  public static void IsNotNull<T>(T obj, string message = null) where T : class
  {
    Signal(obj != null, nameof(IsNotNull), message, MessageBuilder.NullFailureMessage(obj, expectNull: false));
  }

  [DebuggerHidden]
  public static T Throws<T>([InstantHandle] Action action, string message = null) where T : Exception
  {
    T exception = null;
    try
    {
      action();
    }
    catch (T ex)
    {
      exception = ex;
    }
    Signal(exception != null, nameof(Throws), message);
    return exception;
  }

  [DebuggerHidden]
  public static void DoesNotThrow([InstantHandle] Action action, string message = null)
  {
    Exception exception = null;
    try
    {
      action();
    }
    catch (Exception ex)
    {
      exception = ex;
    }
    Signal(exception == null, nameof(DoesNotThrow), message);
  }

  /// <summary>
  /// Expects <paramref name="method"/> to be patched by Harmony.
  /// </summary>
  /// <param name="method">Patched method, e.g. from <see cref="AccessTools.Method(Type, string, Type[], Type[])"/>.
  /// A null method fails the expectation instead of throwing.</param>
  /// <param name="harmonyId">Only count patches owned by this Harmony id. Null counts patches from any owner.</param>
  /// <param name="patchType">Only count patches of this type: All, Prefix, Postfix, Transpiler or Finalizer.</param>
  public static void IsPatched(MethodBase method, string harmonyId = null,
    HarmonyPatchType patchType = HarmonyPatchType.All, string message = null)
  {
    bool patched = HasPatch(method, harmonyId, patchType, out string[] owners);
    Signal(patched, nameof(IsPatched), message,
      patched ? null : MessageBuilder.PatchFailureMessage(method, harmonyId, patchType, owners, expectPatched: true));
  }

  /// <summary>
  /// Expects <paramref name="method"/> not to be patched by Harmony.
  /// </summary>
  /// <param name="method">Method to check. A null method fails the expectation instead of throwing.</param>
  /// <param name="harmonyId">Only count patches owned by this Harmony id. Null counts patches from any owner.</param>
  /// <param name="patchType">Only count patches of this type: All, Prefix, Postfix, Transpiler or Finalizer.</param>
  public static void IsNotPatched(MethodBase method, string harmonyId = null,
    HarmonyPatchType patchType = HarmonyPatchType.All, string message = null)
  {
    bool patched = HasPatch(method, harmonyId, patchType, out string[] owners);
    bool result = method != null && !patched;
    Signal(result, nameof(IsNotPatched), message,
      result ? null : MessageBuilder.PatchFailureMessage(method, harmonyId, patchType, owners, expectPatched: false));
  }

  internal static bool HasPatch(MethodBase method, string harmonyId, HarmonyPatchType patchType,
    out string[] owners)
  {
    owners = [];
    if (method == null)
      return false;

    Patches info = Harmony.GetPatchInfo(method);
    if (info == null)
      return false;

    IEnumerable<Patch> patches = patchType switch
    {
      HarmonyPatchType.All => info.Prefixes.Concat(info.Postfixes).Concat(info.Transpilers).Concat(info.Finalizers),
      HarmonyPatchType.Prefix => info.Prefixes,
      HarmonyPatchType.Postfix => info.Postfixes,
      HarmonyPatchType.Transpiler => info.Transpilers,
      HarmonyPatchType.Finalizer => info.Finalizers,
      _ => throw new ArgumentOutOfRangeException(nameof(patchType), patchType,
        "Only All, Prefix, Postfix, Transpiler and Finalizer can be checked.")
    };
    List<Patch> matching = patches.ToList();
    owners = matching.Select(patch => patch.owner).Distinct().ToArray();
    return harmonyId == null ? matching.Count > 0 : owners.Contains(harmonyId);
  }

  // TODO - Change to caller name attribute
  private static void Signal(bool result, string context, string label,
    string failureMessage = null)
  {
    SendSignal(result ? Status.Passed : Status.Failed, context, label, failureMessage,
      skipFrames: 3);
  }

  internal static void SendSignal(Status status, string context, string message,
    string failureMessage = null, string stackTrace = null, int skipFrames = 1)
  {
    if (!TestRunner.Active)
    {
      Log.Error(
        "Using Expect outside of test watcher. Use Assert instead, Expect is exclusively for unit testing.");
      return;
    }

    ITestGroup current = Test.Current;
    current.Status = status;
    if (status is Status.Failed or Status.Canceled or Status.Skipped)
    {
      current.TestContext ??= context;
      current.FailLabel ??= message;
      current.FailMessage ??= failureMessage;
      current.StackTrace ??= stackTrace;
      if (current.StackTrace == null)
      {
        StackTrace frameStackTrace = new(skipFrames, true);
        if (status is Status.Failed && Debugger.IsAttached && TestFixtureManager.BreakOnTestFailure)
        {
          Debugger.Break();
        }
        current.StackTrace = frameStackTrace.ToString();
      }
    }
  }
}