using System;
using JetBrains.Annotations;

namespace DevTools.Benchmarking;

/// <summary>
/// Marks a method to run before any benchmarks in the group begin.
/// </summary>
[PublicAPI, MeansImplicitUse(ImplicitUseTargetFlags.Itself)]
[AttributeUsage(AttributeTargets.Method)]
public class OneTimePrepareAttribute : Attribute
{
}
