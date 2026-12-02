using System;
using JetBrains.Annotations;

namespace DevTools.Benchmarking;

/// <summary>
/// Marks a method to run after all benchmarks in the group have finished.
/// </summary>
[PublicAPI, MeansImplicitUse(ImplicitUseTargetFlags.Itself)]
[AttributeUsage(AttributeTargets.Method)]
public class OneTimeOnFinishAttribute : Attribute
{
}
