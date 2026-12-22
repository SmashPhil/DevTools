using System;
using System.Collections.Generic;
using System.Linq;
using JetBrains.Annotations;
using RimWorld;
using Verse;

namespace DevTools.Testing.Utils;

public enum TestPawnName : int
{
  WorkType = 0
}

public class TestPawnBuilder
{
    private PawnKindDef _pawnKind;
    private PawnGenerationRequest? _request;
    private List<Func<Pawn, bool>> _pawnValidators = [];
    private List<Action<Pawn>> _pawnModifiers = [];
    private List<Action<Pawn, int>> _postSpawnModifiers = [];
    private List<Action<Pawn>> _preCleanup = [];
    private Faction _faction = Faction.OfPlayer;
    private IntVec3? _location;
    private List<Pawn> _generatedPawns = [];

    [ItemCanBeNull] private string[] _nameGen = new string[typeof(TestPawnName).GetEnumValues().Length];

    [CanBeNull] private Map _map;


    public TestPawnBuilder(PawnKindDef pawnKind)
    {
        _pawnKind = pawnKind;
    }

    public TestPawnBuilder(PawnGenerationRequest request)
    {
        _request = request;
    }

    public TestPawnBuilder WithName(string name)
    {
        _pawnModifiers.Add(pawn =>
        {
            var triple = pawn.Name as NameTriple;
            var first = triple?.First ?? string.Empty;
            var last = triple?.Last ?? string.Empty;
            var newName = name;
            if (_generatedPawns.Count > 0)
                newName += "-" + _generatedPawns.Count;
            pawn.Name = new NameTriple(first, newName, last);

        });
        return this;
    }

    public TestPawnBuilder WithFaction(Faction faction)
    {
        this._faction = faction;
        return this;
    }

    public TestPawnBuilder WithWorkMaxed(params WorkTypeDef[] workTypes)
    {
        foreach (WorkTypeDef workType in workTypes)
        {
            _pawnValidators.Add(pawn => !pawn.WorkTypeIsDisabled(workType));
            _postSpawnModifiers.Add((pawn, _) =>
            {
                foreach (var skill in workType.relevantSkills)
                    pawn.skills.Learn(skill, 100000000);

                pawn.workSettings.EnableAndInitializeIfNotAlreadyInitialized();
                pawn.workSettings.SetPriority(workType, 1);
            });
            _nameGen[(int)TestPawnName.WorkType] ??= workType.LabelCap;
        }
        return this;
    }

    public TestPawnBuilder WithKind(PawnKindDef kind)
    {
        if (_request != null)
            _request = _request.Value with { KindDef = kind };
        else
            _pawnKind = kind;

        return this;
    }

    public TestPawnBuilder WithGear(params ThingDef[] gear)
    {
        _pawnModifiers.Add(pawn =>
        {
            if (gear.Any(x => x.equipmentType == EquipmentType.Primary))
                pawn.equipment.DestroyAllEquipment();
            if (gear.Any(x => x.IsApparel))
                pawn.apparel.DestroyAll();

            foreach (var def in gear)
            {
                var thing = ThingMaker.MakeThing(def, GenStuff.DefaultStuffFor(def));
                thing.TryGetComp<CompQuality>()
                    ?.SetQuality(QualityCategory.Normal, ArtGenerationContext.Colony);
                if (def.equipmentType == EquipmentType.Primary)
                {
                    if (pawn.equipment.Primary != null)
                        pawn.equipment.DestroyAllEquipment();
                    pawn.equipment.AddEquipment(thing as ThingWithComps);
                }
                else if (def.IsApparel)
                    pawn.apparel.Wear(thing as Apparel);
                else if (def.EverHaulable)
                    pawn.inventory.TryAddAndUnforbid(thing);
                else
                    throw new NotImplementedException(
                        $"Equipping {def.defName} is not implemented");
            }
        });

        return this;
    }

    public TestPawnBuilder WithLocation(IntVec3 location)
    {
        _location = location;
        return this;
    }

    public TestPawnBuilder WithMap(Map map)
    {
        _map = map;
        return this;
    }

    public TestPawnBuilder WithMech(params PawnKindDef[] mechs)
    {
        _postSpawnModifiers.Add((pawn, _) =>
        {
            if (!pawn.health.hediffSet.HasHediff(HediffDefOf.MechlinkImplant))
                pawn.health.AddHediff(HediffDefOf.MechlinkImplant);

            foreach (var mechKind in mechs)
            {
                var mech = PawnGenerator.GeneratePawn(mechKind, Faction.OfPlayer);

                if (!MechanitorUtility.EverControllable(mech))
                {
                    Log.Warning("Tried to spawn a non-controllable Mech");
                    continue;
                }

                GenSpawn.Spawn(mech, pawn.Position, pawn.Map);
                pawn.relations.AddDirectRelation(PawnRelationDefOf.Overseer, mech);
            }
        });

        return this;
    }

    public TestPawnBuilder WithValidator(Func<Pawn, bool> validator)
    {
        _pawnValidators.Add(validator);
        return this;
    }

    public TestPawnBuilder WithModifier(Action<Pawn> modifer)
    {
        _pawnModifiers.Add(modifer);
        return this;
    }

    public TestPawnBuilder WithPostSpawn(Action<Pawn, int> postSpawn)
    {
        _postSpawnModifiers.Add(postSpawn);
        return this;
    }

    public TestPawnBuilder WithCleanup(Action<Pawn> cleanup)
    {
        _preCleanup.Add(cleanup);
        return this;
    }

    public TestPawnBuilder MakeHostile()
    {
        _pawnModifiers.Add(pawn =>
        {
            if (_faction == Faction.OfPlayer)
                _faction = Faction.OfAncientsHostile;
            else if (!_faction.HostileTo(Faction.OfPlayer))
                _faction.ChangeGoodwill_Debug(Faction.OfPlayer, -100);
        });

        return this;
    }

    public TestPawnBuilder WithStatMultiplier(float multiplier, params StatDef [] defs)
    {
        _pawnModifiers.Add(pawn =>
        {
            var hediff = new HediffDef
            {
                stages = [
                new HediffStage()
                {
                    becomeVisible = false,
                    statFactors = [.. defs.Select(def => new StatModifier() { stat = def, value = multiplier })]
                }
                ],
                generated = true,
            };
            pawn.health.AddHediff(hediff);
        });
        return this;
    }

    public Pawn Spawn()
    {
        var map = _map ?? Find.CurrentMap;
        var location = _location ?? map.Center;

        var pawn = GenPawn();
        pawn.health.Reset();

        var attempts = 1;
        while (attempts < 1000 && _pawnValidators.Any(x => !x(pawn)))
        {
            attempts++;
            pawn = GenPawn();
            pawn.health.Reset();
        }

        if (attempts >= 1000)
            Test.Fail("Could not generate a valid pawn after 1000 attempts");

        if (_nameGen.Any(x => x != null))
        {
            var name = string.Join(" ", _nameGen.Where(x => x != null));
            if (_generatedPawns.Count > 0)
                name += "-" + _generatedPawns.Count;
            var triple = pawn.Name as NameTriple;
            pawn.Name = new NameTriple(triple?.First ?? string.Empty, name,
                triple?.Last ?? string.Empty);
        }

        foreach (var modifer in _pawnModifiers)
            modifer(pawn);

        GenSpawn.Spawn(pawn, location, map);

        foreach (var postSpawnModifier in _postSpawnModifiers)
            postSpawnModifier(pawn, _generatedPawns.Count);

        _generatedPawns.Add(pawn);
        return pawn;
    }

    public List<Pawn> SpawnMany(int amount) =>
        Enumerable.Range(1, amount).Select(_ => Spawn()).ToList();

    public void Destroy()
    {
        foreach (Pawn pawn in _generatedPawns)
        {
            foreach (Action<Pawn> action in _preCleanup)
                action(pawn);
            pawn.Destroy();
        }
    }

    private Pawn GenPawn()
    {
        if (_pawnKind != null)
            return PawnGenerator.GeneratePawn(_pawnKind, _faction ?? (_pawnKind.RaceProps.Humanlike ? Faction.OfPlayer : null));
        if (_request != null)
            return PawnGenerator.GeneratePawn(_request.Value);

        throw new InvalidOperationException();
    }

}