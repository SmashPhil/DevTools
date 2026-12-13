using System;
using System.Linq;

namespace DevTools.Testing;

internal class MessageBuilder
{
  private const string Expected = "Expected:";
  private const string AssertionFailed = "Assertion failure.";

  public static string GetMessage(string failureMessage)
  {
    return $"{AssertionFailed} {failureMessage}";
  }

  public static string GetMessage(string failureMessage, string expected)
  {
    return GetMessage($"{failureMessage}{Environment.NewLine}{Expected} {expected}");
  }

  public static string GetEqualityMessage(object expected, object actual, bool expectEqual)
  {
    string failureMessage = $"Values are {(expectEqual ? "not " : "")}equal.";
    return GetMessage(failureMessage, $"Expected {SafeFormat.Value(expected)} {(expectEqual ? "==" : "!=")} {SafeFormat.Value(actual)}");
  }

  public static string NullFailureMessage(object value, bool expectNull)
  {
    string failureMessage = $"Value was {(expectNull ? "not " : "")}Null";
    return GetMessage(failureMessage, $"Value was {(expectNull ? "" : "not ")}Null");
  }

  public static string PatchFailureMessage(System.Reflection.MethodBase method, string harmonyId,
    HarmonyLib.HarmonyPatchType patchType, string[] owners, bool expectPatched)
  {
    if (method == null)
      return GetMessage("Method was Null", "a method to check for Harmony patches");

    string methodName = $"{method.DeclaringType?.FullName}.{method.Name}";
    string kind = patchType == HarmonyLib.HarmonyPatchType.All ? "patch" : patchType.ToString().ToLowerInvariant();
    string from = harmonyId == null ? string.Empty : $" from '{harmonyId}'";
    string found = owners.Length == 0 ? "none" : string.Join(", ", owners.Select(SafeFormat.Value));
    return GetMessage($"{methodName} {(expectPatched ? "has no" : "has a")} {kind}{from}. Owners of matching patches: {found}",
      $"{methodName} {(expectPatched ? "is" : "is not")} patched");
  }

  public static string BooleanFailureMessage(bool expected)
  {
    return GetMessage($"Value was {!expected}", expected.ToString());
  }

  public static string GetComparisonMessage(object value, object operand, NumericalComparison comparison)
  {
    string operandText = SafeFormat.Value(operand);
    return GetMessage($"Value was not {GetCompString(comparison)} {operandText}",
      $"{SafeFormat.Value(value)} {GetCompString(comparison)} {operandText}");

    static string GetCompString(NumericalComparison comparison)
    {
      return comparison switch
      {
        NumericalComparison.LessThan => "<",
        NumericalComparison.GreaterThan => ">",
        NumericalComparison.LessThanOrEqual => "<=",
        NumericalComparison.GreaterThanOrEqual => ">=",
        _ => throw new NotImplementedException(),
      };
    }
  }

  public enum NumericalComparison
  {
    LessThan,
    GreaterThan,
    LessThanOrEqual,
    GreaterThanOrEqual
  }
}