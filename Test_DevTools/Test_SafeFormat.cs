using System;
using DevTools.Testing;
using UnityEngine.Assertions;

namespace DevTools.Tests;

[TestFixture(TestType.MainMenu)]
internal class Test_SafeFormat
{
  [Test]
  private void FormatsOrdinaryValues()
  {
    InvalidOperationException ex = new("message");
    Assert.AreEqual("5", SafeFormat.Value(5));
    Assert.AreEqual("", SafeFormat.Value(null));
    Assert.AreEqual(ex.ToString(), SafeFormat.Exception(ex));
    Assert.AreEqual("message", SafeFormat.Message(ex));
    Assert.IsNull(SafeFormat.Exception(null));
    Assert.IsNull(SafeFormat.StackTrace(null));
  }

  [Test]
  private void ThrowingValueNamesItsType()
  {
    string text = SafeFormat.Value(new ThrowingValue());
    Assert.IsTrue(text.Contains(nameof(ThrowingValue)));
    Assert.IsTrue(text.Contains(nameof(NotSupportedException)));
  }

  [Test]
  private void ThrowingValueInListKeepsTheOthers()
  {
    Assert.AreEqual("1,,a", SafeFormat.Values([1, null, "a"], ","));

    ThrowingValue value = new();
    Assert.AreEqual($"1, {SafeFormat.Value(value)}, a", SafeFormat.Values([1, value, "a"], ", "));
  }

  [Test]
  private void ThrowingExceptionNamesItsType()
  {
    ThrowingException ex = new();
    Assert.IsTrue(SafeFormat.Exception(ex).Contains(nameof(ThrowingException)));
    Assert.IsTrue(SafeFormat.Message(ex).Contains(nameof(NotSupportedException)));
    Assert.IsNull(SafeFormat.StackTrace(ex));
  }

  [Test]
  private void PassingExpectationsDoNotFormatValues()
  {
    CountingValue value = new();
    Expect.ReferencesAreEqual(value, value);
    Expect.ReferencesAreNotEqual(value, new CountingValue());
    Expect.AreEqual(value, value);
    Expect.AreNotEqual(value, new CountingValue());
    Assert.AreEqual(0, value.formatted);
  }

  private sealed class ThrowingValue
  {
    public override string ToString() => throw new NotSupportedException();
  }

  private sealed class CountingValue
  {
    public int formatted;

    public override string ToString()
    {
      formatted++;
      return nameof(CountingValue);
    }
  }

  private sealed class ThrowingException : Exception
  {
    public override string Message => throw new NotSupportedException();

    public override string StackTrace => throw new NotSupportedException();

    public override string ToString() => throw new NotSupportedException();
  }
}
