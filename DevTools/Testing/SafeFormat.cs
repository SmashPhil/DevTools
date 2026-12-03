using System;
using System.Linq;

namespace DevTools.Testing;

/// <summary>
/// Formats objects and exceptions from the code under test. None of these methods throw, even when
/// the overridden member they read does.
/// </summary>
internal static class SafeFormat
{
  public static string Value(object value)
  {
    try
    {
      return $"{value}";
    }
    catch (Exception ex)
    {
      return $"<{value.GetType().FullName}: {Threw(nameof(ToString), ex)}>";
    }
  }

  public static string Values(object[] values, string separator)
  {
    return string.Join(separator, values.Select(Value));
  }

  public static string Exception(Exception exception)
  {
    if (exception == null)
      return null;

    try
    {
      return exception.ToString();
    }
    catch (Exception ex)
    {
      return $"{exception.GetType().FullName}: {Message(exception)} <{Threw(nameof(ToString), ex)}>";
    }
  }

  public static string Message(Exception exception)
  {
    try
    {
      return exception.Message;
    }
    catch (Exception ex)
    {
      return $"<{Threw(nameof(exception.Message), ex)}>";
    }
  }

  /// <returns>The stack trace, or null if there is none or it can't be read.</returns>
  public static string StackTrace(Exception exception)
  {
    try
    {
      return exception?.StackTrace;
    }
    catch (Exception)
    {
      return null;
    }
  }

  private static string Threw(string member, Exception ex)
  {
    return $"{member} threw {ex.GetType().FullName}";
  }
}
