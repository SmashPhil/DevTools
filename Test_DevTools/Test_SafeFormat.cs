using System;
using DevTools.Testing;
using UnityEngine.Assertions;

namespace DevTools.Tests;

[TestFixture(TestType.MainMenu)]
[TestDescription("Formats test values and exceptions, including when their formatting members throw.")]
internal class Test_SafeFormat
{
  [Test]
  [TestDescription("Formats an ordinary value as text.")]
  private void ValueFormatsOrdinaryValue()
  {
    Assert.AreEqual("5", SafeFormat.Value(5));
  }

  [Test]
  [TestDescription("Formats a null value as an empty string.")]
  private void ValueFormatsNullAsEmpty()
  {
    Assert.AreEqual(string.Empty, SafeFormat.Value(null));
  }

  [Test]
  [TestDescription("Reports the value type and formatting failure when ToString throws.")]
  private void ValueReportsThrowingToString()
  {
    string expected = $"<{typeof(ThrowingValue).FullName}: ToString threw System.NotSupportedException>";
    Assert.AreEqual(expected, SafeFormat.Value(new ThrowingValue()));
  }

  [Test]
  [TestDescription("Joins values in order using the supplied separator.")]
  private void ValuesUsesSuppliedSeparator()
  {
    Assert.AreEqual("1 | a", SafeFormat.Values([1, "a"], " | "));
  }

  [Test]
  [TestDescription("Joins values without a delimiter when the separator is null.")]
  private void ValuesAcceptsNullSeparator()
  {
    Assert.AreEqual("1a", SafeFormat.Values([1, "a"], null));
  }

  [Test]
  [TestDescription("Formats an empty array as an empty string.")]
  private void ValuesFormatsEmptyArray()
  {
    Assert.AreEqual(string.Empty, SafeFormat.Values([], ","));
  }

  [Test]
  [TestDescription("Preserves the position of a null element as an empty field.")]
  private void ValuesPreservesNullElement()
  {
    Assert.AreEqual("1,,a", SafeFormat.Values([1, null, "a"], ","));
  }

  [Test]
  [TestDescription("Keeps surrounding elements when one element fails to format.")]
  private void ValuesPreservesElementsAroundThrowingValue()
  {
    string expected = $"1, <{typeof(ThrowingValue).FullName}: ToString threw System.NotSupportedException>, a";
    Assert.AreEqual(expected, SafeFormat.Values([1, new ThrowingValue(), "a"], ", "));
  }

  [Test]
  [TestDescription("Returns the exception's ToString output when it succeeds.")]
  private void ExceptionReturnsToStringOutput()
  {
    InvalidOperationException ex = new("message");
    Assert.AreEqual(ex.ToString(), SafeFormat.Exception(ex));
  }

  [Test]
  [TestDescription("Returns null when there is no exception to format.")]
  private void ExceptionReturnsNullForNullInput()
  {
    Assert.IsNull(SafeFormat.Exception(null));
  }

  [Test]
  [TestDescription("Uses the exception type and readable message when ToString throws.")]
  private void ExceptionUsesMessageWhenToStringThrows()
  {
    ThrowingToStringException ex = new();
    string expected = $"{typeof(ThrowingToStringException).FullName}: message " +
      "<ToString threw System.NotSupportedException>";
    Assert.AreEqual(expected, SafeFormat.Exception(ex));
  }

  [Test]
  [TestDescription("Includes a message fallback when both ToString and Message throw.")]
  private void ExceptionUsesFallbackWhenMessageAlsoThrows()
  {
    ThrowingMessageException ex = new();
    string expected = $"{typeof(ThrowingMessageException).FullName}: " +
      "<Message threw System.InvalidOperationException> <ToString threw System.NotSupportedException>";
    Assert.AreEqual(expected, SafeFormat.Exception(ex));
  }

  [Test]
  [TestDescription("Returns the exception message when it can be read.")]
  private void MessageReturnsReadableMessage()
  {
    Assert.AreEqual("message", SafeFormat.Message(new InvalidOperationException("message")));
  }

  [Test]
  [TestDescription("Reports a null reference when asked for the message of a null exception.")]
  private void MessageReportsNullInput()
  {
    Assert.AreEqual("<Message threw System.NullReferenceException>", SafeFormat.Message(null));
  }

  [Test]
  [TestDescription("Reports the formatting failure when the Message getter throws.")]
  private void MessageReportsThrowingGetter()
  {
    Assert.AreEqual("<Message threw System.InvalidOperationException>",
      SafeFormat.Message(new ThrowingMessageException()));
  }

  [Test]
  [TestDescription("Returns the stack trace of a thrown exception.")]
  private void StackTraceReturnsCapturedTrace()
  {
    try
    {
      throw new InvalidOperationException();
    }
    catch (InvalidOperationException ex)
    {
      Assert.AreEqual(ex.StackTrace, SafeFormat.StackTrace(ex));
    }
  }

  [Test]
  [TestDescription("Returns null for an exception that has no stack trace.")]
  private void StackTraceReturnsNullForUnthrownException()
  {
    Assert.IsNull(SafeFormat.StackTrace(new InvalidOperationException()));
  }

  [Test]
  [TestDescription("Returns null when there is no exception to read.")]
  private void StackTraceReturnsNullForNullInput()
  {
    Assert.IsNull(SafeFormat.StackTrace(null));
  }

  [Test]
  [TestDescription("Returns null when the StackTrace getter throws.")]
  private void StackTraceReturnsNullForThrowingGetter()
  {
    Assert.IsNull(SafeFormat.StackTrace(new ThrowingStackTraceException()));
  }

  private sealed class ThrowingValue
  {
    public override string ToString() => throw new NotSupportedException();
  }

  private class ThrowingToStringException : Exception
  {
    public ThrowingToStringException() : base("message")
    {
    }

    public override string ToString() => throw new NotSupportedException();
  }

  private sealed class ThrowingMessageException : ThrowingToStringException
  {
    public override string Message => throw new InvalidOperationException();
  }

  private sealed class ThrowingStackTraceException : Exception
  {
    public override string StackTrace => throw new NotSupportedException();
  }
}
