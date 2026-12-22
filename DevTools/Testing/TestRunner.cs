using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using JetBrains.Annotations;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using UnityEngine.Assertions;
using Verse;
using Verse.Profile;

namespace DevTools.Testing;

public delegate bool StopOnTest(ITestCase testCase);

public delegate bool TestAction(ITestFixture group);

[PublicAPI]
public sealed class TestRunner
{
  public readonly ITestManager testManager;

  private readonly List<StopOnTest> stopConditions = [];

  private readonly List<TestAction> preTestActions = [];

  private readonly List<TestAction> postTestActions = [];

  private TestFilter testFilter = new();

  private int tcpPort;
  private string tcpSessionId;
  private Map currentMap;
  private TransitionState state = TransitionState.Idle;

  /// <summary>
  /// Event for runner state changes.
  /// <para/>
  /// This event will fire when testing begins and again when it ends.
  /// </summary>
  public static event Action<bool> OnTestRunnerStateChange;

  public TestRunner(ITestManager testManager)
  {
    this.testManager = testManager;
  }

  public static bool Active => Current != null;

  public static TestRunner Current { get; private set; }

  internal static bool AutosaveHeld => Active && !AllowsAutosave(Test.Current);

  private bool StopRequested { get; set; }

  public void AddFilter(TestFilter filter)
  {
    testFilter += filter;
  }

  public void AddFilter(TestFilter.FilterFunc function)
  {
    testFilter += function;
  }

  public void AddTcpConnection(int port, string sessionId)
  {
    tcpPort = port;
    tcpSessionId = sessionId;
  }

  public void AddTestActions(ITestActions testActions)
  {
    AddPreTestAction(testActions.PreTest);
    AddPostTestAction(testActions.PostTest);
    AddStopCondition(testActions.ShouldStop);
  }

  public void AddStopCondition(StopOnTest stopCondition)
  {
    stopConditions.Add(stopCondition);
  }

  public void AddPreTestAction([NotNull] TestAction testAction)
  {
    preTestActions.Add(testAction);
  }

  public void AddPostTestAction([NotNull] TestAction testAction)
  {
    postTestActions.Add(testAction);
  }

  public void Run()
  {
    LongEventHandler.ExecuteWhenFinished(delegate
    {
      // Only 1 test routine can be active at a time. Tests must run on the main thread due to 
      // Unity's lack of thread safety. If multiple tests are ran at the same time, it would need
      // to be in a separate process.
      if (Active)
      {
        Log.Error("Trying to start test runner when one is already in progress.");
        return;
      }

      StopRequested = false;
      CoroutineObject.Instance.StartCoroutine(TestRoutine(testFilter));
    });
  }

  public static void StopIfActive()
  {
    Current?.SignalToStop();
  }

  public void SignalToStop()
  {
    StopRequested = true;
  }

  private IEnumerator TestRoutine(TestFilter filter)
  {
    Stopwatch stopwatch = new();
    using var tcp = tcpPort != 0 ? new TcpBridge(tcpPort, tcpSessionId, stopwatch) : null;
    stopwatch.Start();

    ITestConfig config = testManager.Config;
    using ApplicationState appState = new();

    // Enable test logger first, TestFixtureEnabler will invoke state change events which may want
    // to write to the test log.
    using DevLog.Enabler logEnabler = new(config.LogConfig);
    using Test.SessionScope session = new(testManager);
    using TestEnabler enabler = new(this);

    // Running unit tests from command line will jump into this coroutine before Root.Start has a 
    // chance to run. Skip 1 frame so all Root fields have a chance to initialize.
    yield return null;

    uint seed = config.Seed ?? (uint)Rand.Int;
    using RandBlockPersistent randBlock = new(seed);

    testManager.OnTestRunnerStart();

    DevLog.Write($"Starting tests with seed: {seed}");
    DevLog.WriteLine();
    TestType currentTestType = TestType.MainMenu;
    TestReport report = new();

    bool restoreEnvironment = false;
    // NOTE: Multi-pass enumeration is intentional for now. Setting all to pending before running
    // tests makes it easier for deciding when a test status can be overwritten by a new result,
    // such as premature skips / failures.
    // ReSharper disable PossibleMultipleEnumeration
    var tests = filter.MatchesFrom(testManager.TestFixtures);
    if (DevHarmony.Args is { exitOnFinish: true } args && !tests.Any())
    {
      CommandRunner.NothingToRun(args, "No tests matched the selection.");
      yield break;
    }
    ResetAll(tests);
    foreach ((ITestFixture fixture, List<ITestFunction> functions) in tests)
    {
      if (StopRequested || ShouldStop(fixture))
        break;

      Assert.IsFalse(fixture.MissingRequiredMods());
      if (functions.NullOrEmpty())
      {
        Log.Warning($"No functions in fixture {fixture.Name}");
        continue;
      }

      using (new Test.Scope(fixture))
      {
        using LogWatcher fxWatcher = new(testManager.Config, fixture);

        object instance = fixture.CreateInstance();
        FixtureGameSettings fxtSettings = new(instance);
        // Scene change for test type
        bool hasSaveFile = !fixture.SaveFile.NullOrEmpty();
        bool needsRegen = fxtSettings.NeedsReload || restoreEnvironment;
        bool sceneChangeFailed = false;
        Action<Exception> onSceneChangeException = ex =>
        {
          Test.Fail(ex);
          sceneChangeFailed = true;
        };
        if (currentTestType != fixture.TestType || hasSaveFile || needsRegen)
        {
          currentTestType = fixture.TestType;
          if (hasSaveFile)
          {
            if (fxtSettings.NeedsReload)
            {
              Log.Warning($"Fixture {fixture.Name} has custom settings for game generation, " +
                          $"but is configured to load a save file.");
            }
            yield return GuardedRoutine.Run(LoadSaveRoutine(fixture.SaveFile), onSceneChangeException);
          }
          else
          {
            yield return GuardedRoutine.Run(ChangeSceneRoutine(currentTestType, fixture, fxtSettings),
              onSceneChangeException);
          }
        }

        // Restore default test environment if this fixture loaded a save or has custom game settings.
        restoreEnvironment = sceneChangeFailed || hasSaveFile || fxtSettings.NeedsReload;

        if (sceneChangeFailed)
        {
          Test.Fail($"Unable to transition scene to {fixture.TestType}");
          InheritFixtureResult(functions);
          Test.LogResults(fixture, functions);
          DevLog.Flush();
          if (ShouldStop(fixture))
            break;
          continue;
        }

        try
        {
          if (currentTestType == TestType.Playing)
          {
            Assert.IsNotNull(currentMap);
            if (Find.CurrentMap != currentMap)
            {
              Log.Message("CurrentMap does not match map TestRunner is tracking. " +
                          "Tests may fail if camera is focused elsewhere.");
            }
            CameraJumper.TryJump(currentMap.Center, currentMap, mode: CameraJumper.MovementMode.Cut);
          }
          bool ranSetUp = false;
          if (!RunPreTestActions(fixture))
          {
            Test.Fail($"Failed pre-test actions for {fixture.Name}!");
          }
          else
          {
            ranSetUp = true;
            fixture.OneTimeSetUp(instance);
            fxWatcher.VerifyAndClear();
          }

          bool skipTests = Test.Current.Status is Status.Failed or Status.Canceled or Status.Skipped;
          if (skipTests)
          {
            InheritFixtureResult(functions);
          }

          foreach (ITestFunction function in functions)
          {
            if (skipTests || ShouldStop(function))
              break;

            Assert.IsFalse(function.MissingRequiredMods());
            int testRetries = function.MetaData.Get<ushort>(MetaDataName.RetryTest);
            int maxRetries = Mathf.Max(testRetries, config.RetryAttempts);
            int attempts = 0;
            do
            {
              using Test.Scope fns = new(function);
              using LogWatcher fnWatcher = new(testManager.Config, function, fixture);
              if (++attempts > 1)
              {
                DevLog.WriteVerbose("Retrying...");
              }
              try
              {
                if (!fixture.SetUp(instance))
                {
                  continue;
                }

                if (function.IsSubRoutine())
                {
                  yield return function.ExecuteRoutine(instance);
                }
                else
                {
                  function.Execute(instance);
                }
              }
              finally
              {
                fixture.TearDown(instance);
              }
            } while (attempts <= maxRetries && function.Status is Status.Failed);

            report.Add(function);
            tcp?.SendResult(function);

            if (ShouldStop(function))
              break;
          }
          if (ranSetUp)
          {
            fixture.OneTimeTearDown(instance);
          }
        }
        finally
        {
          try
          {
            if (!RunPostTestActions(fixture))
            {
              Test.Fail($"Failed post-test actions for {fixture.Name}!");
            }
          }
          catch (Exception ex)
          {
            Test.Fail(ex);
          }
        }
      }
      Test.LogResults(fixture, functions);
      DevLog.Flush();

      if (ShouldStop(fixture))
        break;
    }

    // Open test results at main menu
    if (Verse.Current.ProgramState != ProgramState.Entry)
    {
      yield return LoadMainMenu();
    }
    stopwatch.Stop();
    DevLog.Write($"Tests finished in {stopwatch.ElapsedMilliseconds} ms with {report}");
    testManager.OnTestRunnerEnd();
    yield break;

    void InheritFixtureResult(List<ITestFunction> functions)
    {
      ITestGroup fixture = Test.Current;
      Status status = fixture.Status;
      string context = fixture.TestContext;
      string label = fixture.FailLabel;
      string message = fixture.FailMessage;
      string stackTrace = fixture.StackTrace;
      Exception exception = fixture.Exception;
      foreach (ITestFunction function in functions)
      {
        using (new Test.Scope(function))
        {
          Expect.SendSignal(status, context, $"OneTimeSetUp: {label}", message, stackTrace);
          if (exception != null)
          {
            Test.Current.Exception = exception;
          }
        }
        report.Add(function);
        tcp?.SendResult(function);
      }
      fixture.FailLabel = label;
    }

    static void ResetAll(IEnumerable<(ITestFixture, List<ITestFunction>)> tests)
    {
      foreach ((_, List<ITestFunction> functions) in tests)
      {
        foreach (ITestFunction function in functions)
        {
          ITestGroup group = Test.GetEntry(function);
          group.Reset();
          ITestGroup parent = group.Parent;
          while (parent != null)
          {
            parent.Reset();
            Assert.AreNotEqual(parent, parent.Parent);
            parent = parent.Parent;
          }
        }
      }
    }
  }

  private bool ShouldStop(ITestCase testCase)
  {
    foreach (StopOnTest condition in stopConditions)
    {
      if (condition(testCase))
        return true;
    }
    return false;
  }

  private static bool AllowsAutosave(ITestGroup group)
  {
    for (; group != null; group = group.Parent)
    {
      if (group.TestCase?.MetaData.Get<bool>(MetaDataName.AutosaveAllowed) is true)
        return true;
    }
    return false;
  }

  private bool RunPreTestActions(ITestFixture testGroup)
  {
    bool result = true;
    foreach (TestAction testAction in preTestActions)
    {
      result &= testAction(testGroup);
    }
    return result;
  }

  private bool RunPostTestActions(ITestFixture testGroup)
  {
    bool result = true;
    foreach (TestAction testAction in postTestActions)
    {
      result &= testAction(testGroup);
    }
    return result;
  }

  private IEnumerator LoadSaveRoutine(string saveFile)
  {
    using GenStepWarningDisabler gswd = new();
    Assert.IsTrue(!saveFile.NullOrEmpty());
    GameDataSaveLoader.LoadGame(saveFile);
    yield return WaitTillLoaded(ProgramState.Playing);
  }

  private IEnumerator ChangeSceneRoutine(TestType testType, ITestFixture fixture, FixtureGameSettings settings)
  {
    ITestConfig config = testManager.Config;
    switch (testType)
    {
      case TestType.MainMenu:
      {
        if (Verse.Current.ProgramState != ProgramState.Entry)
        {
          yield return LoadMainMenu();
        }
        if (settings.NeedsReload)
        {
          // For post-game tests that require specific game generation settings and test at the main menu after exiting.
          yield return GenerateWorldRoutine(settings.worldGen ?? config.WorldSettings,
            settings.mapGen ?? config.MapSettings, scenario: null, storyteller: null);
          yield return LoadMainMenu();
        }
        break;
      }
      case TestType.Playing:
      {
        bool mapGenOnly = settings.worldGen is null && settings.scenario is null && settings.storyteller is null &&
                          settings.mapGen is not null;
        if (mapGenOnly && Verse.Current.ProgramState == ProgramState.Playing)
        {
          // Map only regen
          yield return GenerateMapRoutine(settings.mapGen);
        }
        else
        {
          // Full world regen
          yield return GenerateWorldRoutine(settings.worldGen ?? config.WorldSettings, settings.mapGen ?? config.MapSettings,
            settings.scenario, settings.storyteller);
        }
        break;
      }
      case TestType.PostGameExit:
      {
        if (settings.NeedsReload || Verse.Current.ProgramState != ProgramState.Playing)
        {
          yield return GenerateWorldRoutine(settings.worldGen ?? config.WorldSettings, settings.mapGen ?? config.MapSettings,
            scenario: null, storyteller: null);
        }
        yield return LoadMainMenu();
        break;
      }
      default:
        throw new ArgumentException("Trying to execute disabled test type.");
    }
  }

  private IEnumerator LoadMainMenu()
  {
    if (Verse.Current.ProgramState != ProgramState.Entry)
    {
      try
      {
        GenScene.GoToMainMenu();
      }
      catch (Exception ex)
      {
        if (Test.Current != null)
        {
          Test.Fail(ex);
        }
        Log.Error($"Exception thrown loading main menu.\n{SafeFormat.Exception(ex)}");
        yield break;
      }
      yield return WaitTillLoaded(ProgramState.Entry);
    }
  }

  private IEnumerator GenerateWorldRoutine(WorldGenerationSettings worldGenSettings,
    MapGenerationSettings mapGenSettings, [CanBeNull] Scenario scenario, [CanBeNull] Storyteller storyteller)
  {
    using GenStepWarningDisabler disabler = new();
    GenerateWorld(worldGenSettings, mapGenSettings, scenario, storyteller);
    yield return WaitTillLoaded(ProgramState.Playing);

    // Skip 1 extra frame to allow for game to execute its single tick on load
    yield return null;

    currentMap = Find.CurrentMap ?? Find.Maps.FirstOrFallback();
    if (currentMap == null)
    {
      Log.Warning("Failed to generate map after creating world.");
      yield return GenerateMapRoutine(mapGenSettings);
    }
    else
    {
      if (!mapGenSettings.postGenerationActions.NullOrEmpty())
      {
        foreach (Action action in mapGenSettings.postGenerationActions)
        {
          action();
        }
      }
      Verse.Current.Game.CurrentMap = currentMap;
    }
  }

  private IEnumerator GenerateMapRoutine(MapGenerationSettings mapGenSettings)
  {
    if (currentMap != null)
    {
      Verse.Current.Game.DeinitAndRemoveMap(currentMap, notifyPlayer: false);
    }
    using GenStepWarningDisabler disabler = new();
    currentMap = GenerateMap(mapGenSettings);
    yield return WaitTillLoaded(ProgramState.Playing);

    // Skip 1 extra frame to allow for game to render single frame, otherwise gpu buffer keeps stacking frames.
    yield return null;

    Verse.Current.Game.CurrentMap = currentMap;

    if (!mapGenSettings.postGenerationActions.NullOrEmpty())
    {
      foreach (Action action in mapGenSettings.postGenerationActions)
      {
        action();
      }
    }
  }

  private IEnumerator WaitTillLoaded(ProgramState programState)
  {
    state = TransitionState.Transitioning;
    try
    {
      while (Verse.Current.ProgramState != programState || LongEventHandler.AnyEventNowOrWaiting)
      {
        if (state == TransitionState.Failed)
          yield break;

        yield return null;
      }
    }
    finally
    {
      state = TransitionState.Idle;
    }
  }

  private void GenerateWorld(WorldGenerationSettings worldGenSettings,
    MapGenerationSettings mapGenSettings, Scenario scenario = null, Storyteller storyteller = null)
  {
    LongEventHandler.QueueLongEvent(delegate
    {
      // GameplayTips caches and shuffles on first long event, so for deterministic results we
      // need to reset iterations.
      RandBlockPersistent.CurrentIterations = 0;
      Verse.Current.Game?.Dispose();
      InitGame(worldGenSettings, mapGenSettings, scenario, storyteller);
      LongEventHandler.QueueLongEvent(delegate
      {
        Find.GameInitData.PrepForMapGen();
        Find.Scenario.PreMapGenerate();
      }, "Play", "GeneratingMap", doAsynchronously: true, exceptionHandler: FailTestWhileTransitioning);
    }, "GeneratingMap", doAsynchronously: true, exceptionHandler: FailTestWhileTransitioning);
  }

  private Map GenerateMap(MapGenerationSettings mapGenSettings)
  {
    Map map = null;
    try
    {
      World world = Find.World;
      Assert.IsNotNull(world);
      PlanetTile tile = GetFreeTile();
      Assert.IsTrue(tile.Valid);
      world.grid[tile].PrimaryBiome = mapGenSettings.biome ?? BiomeDefOf.TemperateForest;
      IntVec3 size = new(mapGenSettings.size, 1, mapGenSettings.size);
      Settlement settlement = (Settlement)WorldObjectMaker.MakeWorldObject(WorldObjectDefOf.Settlement);
      settlement.Tile = tile;
      settlement.SetFaction(mapGenSettings.Faction);
      Find.WorldObjects.Add(settlement);
      map = MapGenerator.GenerateMap(size, settlement,
        mapGenSettings.mapGeneratorDef ?? MapGenerationSettings.Default.mapGeneratorDef,
        mapGenSettings.extraGenStepDefs);
      CameraJumper.TryJump(map.Center, map, mode: CameraJumper.MovementMode.Cut);
    }
    catch (Exception ex)
    {
      FailTestWhileTransitioning(ex);
    }
    return map;

    static int GetFreeTile()
    {
      World world = Find.World;
      WorldGrid grid = world.grid;
      int nextBest = 0;
      for (int i = 0; i < grid.TilesCount; i++)
      {
        if (!world.worldObjects.AnyMapParentAt(i))
        {
          return i;
        }
        if (!world.worldObjects.AnySettlementAt(i))
        {
          nextBest = i;
        }
      }
      MapParent parent = world.worldObjects.MapParentAt(nextBest);
      if (parent != null)
      {
        Verse.Current.Game.DeinitAndRemoveMap(parent.Map, notifyPlayer: false);
        parent.Destroy();
      }
      return nextBest;
    }
  }

  private static void InitGame(WorldGenerationSettings worldGenSettings,
    MapGenerationSettings mapGenSettings, Scenario scenario = null, Storyteller storyteller = null)
  {
    MemoryUtility.ClearAllMapsAndWorld();
    Game game = new();
    GameInitData gameInitData = new()
    {
      startingSeason = worldGenSettings.startingSeason,
      startingPawnsRequired = worldGenSettings.startingPawnsRequired,
      startingXenotypesRequired = worldGenSettings.startingXenotypesRequired,
      startingMutantsRequired = worldGenSettings.startingMutantsRequired,
      allowedDevelopmentalStages = worldGenSettings.allowedDevelopmentalStages,
      startingSkillsRequired = worldGenSettings.startingSkillsRequired
    };

    if (mapGenSettings != null)
    {
      gameInitData.mapSize = mapGenSettings.size;
      gameInitData.mapGeneratorDef = mapGenSettings.mapGeneratorDef;
    }

    Verse.Current.ProgramState = ProgramState.Entry;
    Game.ClearCaches();
    Verse.Current.Game = game;
    Verse.Current.Game.InitData = gameInitData;
    Verse.Current.Game.Scenario = scenario ?? ScenarioDefOf.Crashlanded.scenario;
    Find.Scenario.PreConfigure();
    Verse.Current.Game.storyteller = storyteller ?? new Storyteller(StorytellerDefOf.Cassandra, DifficultyDefOf.Rough);
    string worldGenSeed = GenText.RandomSeedString();
    DevLog.Write($"Generating world with string: {worldGenSeed}");
    Verse.Current.Game.World = WorldGenerator.GenerateWorld(worldGenSettings.percent,
      seedString: worldGenSeed,
      worldGenSettings.rainfall, worldGenSettings.temperature, worldGenSettings.population,
      worldGenSettings.landmarkDensity);
    Find.GameInitData.ChooseRandomStartingTile();
    if (mapGenSettings?.biome != null)
    {
      Find.WorldGrid[Find.GameInitData.startingTile].PrimaryBiome = mapGenSettings.biome;
    }

    Find.Scenario.PostIdeoChosen();
  }

  private void FailTestWhileTransitioning(Exception ex)
  {
    Log.Error("ErrorWhileGeneratingMap".Translate());
    Test.Fail(ex);
    Scribe.ForceStop();
    state = TransitionState.Failed;
  }

  private enum TransitionState
  {
    Idle,
    Transitioning,
    Failed
  }

  private readonly struct TestEnabler : IDisposable
  {
    // Disables Harmony's stack trace caching for full verbosity while conducting tests
    private readonly StackTraceCacheDisabler stcDisabler;

    public TestEnabler(TestRunner runner)
    {
      stcDisabler = new StackTraceCacheDisabler();
      Current = runner;
      OnTestRunnerStateChange?.Invoke(true);
    }

    void IDisposable.Dispose()
    {
      stcDisabler.Dispose();
      Current = null;
      OnTestRunnerStateChange?.Invoke(false);
    }
  }

  private readonly struct ApplicationState : IDisposable
  {
    private readonly bool runInBackground;

    public ApplicationState()
    {
      runInBackground = Application.runInBackground;
      Application.runInBackground = true;
    }

    void IDisposable.Dispose()
    {
      Application.runInBackground = runInBackground;
    }
  }

  private readonly struct FixtureGameSettings
  {
    public readonly WorldGenerationSettings worldGen;
    public readonly Scenario scenario;
    public readonly Storyteller storyteller;
    public readonly MapGenerationSettings mapGen;
    
    public FixtureGameSettings(object instance)
    {
      worldGen = (instance as IWorldGeneration)?.WorldGenerationSettings;
      scenario = (instance as IScenario)?.Scenario;
      storyteller = (instance as IStoryteller)?.Storyteller;
      mapGen = (instance as IMapGeneration)?.MapGenerationSettings;
    }

    public bool NeedsReload => worldGen != null || scenario != null || storyteller != null || mapGen != null;
  }
}