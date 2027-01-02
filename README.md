# DevTools
Developer tools for rimworld mods

## Install

There are no releases yet, so build it from source. You need the .NET 10 SDK.

The build writes to `1.7/Assemblies` next to the repository folder, so clone it into a subfolder:

```sh
git clone https://github.com/SmashPhil/DevTools.git DevTools/Source
dotnet build -c Release DevTools/Source/DevTools/DevTools.csproj
```

This creates `DevTools/1.7/Assemblies/DevTools.dll`. RimWorld has to load it from an active mod, after Harmony. Either:

- put the DLL into the `Assemblies` folder of your local mod, or
- put the `DevTools` folder into `Mods` and add an `About/About.xml`, to use it as a separate mod.

Don't include it when you upload your mod.
