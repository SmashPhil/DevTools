using System;

namespace DevTools.Testing;

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
internal class HideInUiAttribute : MetaDataAttribute<bool>
{
  public HideInUiAttribute() : base(MetaDataName.HideInUi, true)
  {
  }
}
