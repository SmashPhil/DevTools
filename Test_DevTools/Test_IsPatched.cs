using System.Reflection;
using System.Runtime.CompilerServices;
using DevTools.Testing;
using HarmonyLib;
using UnityEngine.Assertions;

namespace DevTools.Tests;

[TestFixture(TestType.MainMenu)]
[TestDescription("Checks whether a method is patched by Harmony, optionally by owner and patch type.")]
internal class Test_IsPatched
{
  // Owner of the patches ScopedMethodHook applies.
  private const string HookOwner = "DevTools.TemporaryPatch";

  private static readonly MethodInfo Target = AccessTools.Method(typeof(Test_IsPatched), nameof(PatchTarget));
  private static readonly HarmonyMethod Prefix = new(AccessTools.Method(typeof(Test_IsPatched), nameof(NoOpPrefix)));

  [MethodImpl(MethodImplOptions.NoInlining)]
  private static int PatchTarget(int value) => value + 1;

  private static void NoOpPrefix()
  {
  }

  [Test]
  private void Patched()
  {
    using (new ScopedMethodHook(Target, prefix: Prefix))
    {
      Expect.IsPatched(Target);
      Expect.IsPatched(Target, HookOwner);
      Expect.IsPatched(Target, HookOwner, HarmonyPatchType.Prefix);
    }
  }

  [Test]
  private void NotPatchedByOtherOwnerOrType()
  {
    using (new ScopedMethodHook(Target, prefix: Prefix))
    {
      Assert.IsFalse(Expect.HasPatch(Target, "other.mod", HarmonyPatchType.All, out string[] owners));
      Assert.AreEqual(1, owners.Length);
      Assert.AreEqual(HookOwner, owners[0]);
      Assert.IsFalse(Expect.HasPatch(Target, HookOwner, HarmonyPatchType.Postfix, out owners));
      Assert.AreEqual(0, owners.Length);
      Expect.IsNotPatched(Target, "other.mod");
      Expect.IsNotPatched(Target, HookOwner, HarmonyPatchType.Transpiler);
    }
  }

  [Test]
  private void NotPatchedAfterUnpatch()
  {
    using (new ScopedMethodHook(Target, prefix: Prefix))
    {
    }
    Expect.IsNotPatched(Target);
    Expect.IsNotPatched(Target, HookOwner);
  }

  [Test]
  private void NullMethod()
  {
    Assert.IsFalse(Expect.HasPatch(null, null, HarmonyPatchType.All, out string[] owners));
    Assert.AreEqual(0, owners.Length);
  }
}
