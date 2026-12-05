using System.Reflection;
using System.Reflection.Emit;
using SpireQoL.Cards;
using SpireQoL.Combat;
using Sts2Mods.Core.Game;
using Sts2Mods.Core.Ui;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// Decision #177: the code that runs on every frame makes no garbage while nothing changes, read from the compiled mod. Two kinds of
/// garbage can't be seen in the source. A lambda capturing a method's own local makes its closure where that local's scope begins: for
/// one at the method's top level, on every call, even when the lambda never runs (a reused frame that returns early). A foreach through
/// an interface (IReadOnlyList, IEnumerable) boxes the list's enumerator. And anywhere in the mod, a string passed where Godot takes a
/// StringName, NodePath or Variant is converted on every call into a finalizable Godot object (GodotNames makes each name once).
/// </summary>
public class FrameCodeScanTests
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
    private static readonly HashSet<FlowControl> Branches = new() { FlowControl.Branch, FlowControl.Cond_Branch, FlowControl.Return, FlowControl.Throw };
    private static Assembly Mod => typeof(SpireQoL.ModEntry).Assembly;

    private static MethodBase Method(Type type, string name) =>
        type.GetMethod(name, All) ?? type.GetProperty(name, All)?.GetMethod ?? throw new InvalidOperationException($"{type.Name}.{name} is gone: update the frame's code list");

    /// <summary>
    /// The frame's own code: every feature's OnFrame, the late-frame jobs, and what they all share every frame (the forecast's and the
    /// cards' reuse paths, the board probe, the game readers, the widgets' layout, the card tabs' render and the Ethereal fade).
    /// </summary>
    internal static List<MethodBase> FrameCode()
    {
        var methods = Mod.GetTypes()
            .Where(type => !type.IsAbstract && typeof(Sts2Mods.Core.Features.IFrameFeature).IsAssignableFrom(type))
            .Select(type => type.GetMethod(nameof(Sts2Mods.Core.Features.IFrameFeature.OnFrame), All))
            .OfType<MethodBase>()
            .ToList();
        // Run every frame, with a change path of their own past the reused frame's return.
        methods.Add(Method(typeof(CardOverlayRenderer), nameof(CardOverlayRenderer.Render)));
        methods.Add(Method(typeof(CardPredictions), nameof(CardPredictions.Update)));
        methods.Add(Method(typeof(MovableWidget), nameof(MovableWidget.UpdateLayout)));
        methods.Add(Method(typeof(SpireQoL.Features.RunReminders), nameof(SpireQoL.Features.RunReminders.OfferedCardTabs)));
        methods.Add(Method(typeof(SpireQoL.Features.RunReminders), "OfferedCards"));
        methods.AddRange(SharedFrameCode());
        return methods;
    }

    /// <summary>
    /// What every feature shares on every frame: held to no LINQ either (a feature's own OnFrame may use it on its change path, and the
    /// dev dashboard's steady watch catches what runs while nothing changes).
    /// </summary>
    internal static List<MethodBase> SharedFrameCode()
    {
        return new List<MethodBase>
        {
            Method(typeof(FlatFade), nameof(FlatFade.Update)),
            Method(typeof(GlowMask), nameof(GlowMask.Update)),
            Method(typeof(TurnEndModel), nameof(TurnEndModel.Begin)),
            Method(typeof(TurnEndModel), "BeginNow"),
            Method(typeof(TurnEndModel), nameof(TurnEndModel.Compute)),
            Method(typeof(TurnEndModel), "Finish"),
            Method(typeof(TurnEndModel), nameof(TurnEndModel.Shown)),
            Method(typeof(TurnEndModel), nameof(TurnEndModel.ShownMark)),
            Method(typeof(TurnEndModel), nameof(TurnEndModel.ProgressMark)),
            Method(typeof(TurnEndModel), nameof(TurnEndModel.BlockableTotal)),
            Method(typeof(TurnEndModel), nameof(TurnEndModel.UnblockableTotal)),
            Method(typeof(TurnEndModel), nameof(TurnEndModel.BlockGain)),
            Method(typeof(TurnEndModel), nameof(TurnEndModel.Unknown)),
            Method(typeof(ChangeGate), nameof(ChangeGate.Decide)),
            Method(typeof(ReuseCheck), nameof(ReuseCheck.Decide)),
            Method(typeof(SpireQoL.Sim.SimOutcome), nameof(SpireQoL.Sim.SimOutcome.AnyUnmodelled)),
            Method(typeof(CardPredictions), "Reuse"),
            Method(typeof(BoardProbe), nameof(BoardProbe.Hash)),
            Method(typeof(Sts2State), nameof(Sts2State.Me)),
            Method(typeof(Sts2State), nameof(Sts2State.MeInRun)),
            Method(typeof(Sts2State), nameof(Sts2State.Hand)),
            Method(typeof(Sts2State), nameof(Sts2State.HandNodes)),
            Method(typeof(MovableWidget), "Placement"),
            // Every frame of a fight: whether a hand choice will auto-play its pick (the play check, each card's prediction), and the held card's or the
            // selected potion's preview (Incoming Damage, the Death Skull and Play Preview each ask it).
            Method(typeof(SpireQoL.Procs.CardPlays), nameof(SpireQoL.Procs.CardPlays.ChoiceAutoPlays)),
            Method(typeof(PlayPreview), nameof(PlayPreview.Current)),
            Method(typeof(PotionPreview), nameof(PotionPreview.Current)),
            Method(typeof(PotionPreview), nameof(PotionPreview.Selected)),
            Method(typeof(SpireQoL.Sim.SimAdapter), nameof(SpireQoL.Sim.SimAdapter.AimOf)),
            Method(typeof(SpireQoL.Sim.SimAdapter), nameof(SpireQoL.Sim.SimAdapter.TeammateIndex)),
        };
    }

    private static List<HarmonyLib.CodeInstruction>? Code(MethodBase method)
    {
        if (method.IsAbstract || method.GetMethodBody() == null || method.IsGenericMethodDefinition) return null;
        try { return SpireQoL.Diagnostics.GameCode.Instructions(method); }
        catch { return null; }
    }

    private static string NameOf(MethodBase method) => $"{method.DeclaringType?.Name}.{method.Name}";

    [Fact]
    public void TheFramesCodeMakesNoClosureOnEveryCall()
    {
        var found = new List<string>();
        foreach (var method in FrameCode())
        {
            foreach (var instruction in Code(method) ?? new())
            {
                if (Branches.Contains(instruction.opcode.FlowControl)) break;
                if (instruction.opcode == OpCodes.Newobj && instruction.operand is ConstructorInfo { DeclaringType.Name: var name } && name.Contains("DisplayClass", StringComparison.Ordinal))
                {
                    found.Add(NameOf(method));
                    break;
                }
            }
        }
        Assert.True(found.Count == 0, "Closures made on every call (move the lambda into a method of its own, or loop instead): " + string.Join(", ", found));
    }

    [Fact]
    public void TheFramesCodeLoopsThroughNoInterfaceAndNoLinq()
    {
        var found = new List<string>();
        var shared = SharedFrameCode().ToHashSet();
        foreach (var method in FrameCode())
            foreach (var instruction in Code(method) ?? new())
                if (instruction.operand is MethodInfo { Name: "GetEnumerator", DeclaringType: { IsInterface: true } owner })
                {
                    found.Add($"{NameOf(method)} (foreach through {owner.Name})");
                    break;
                }
                else if (shared.Contains(method) && instruction.operand is MethodInfo { DeclaringType: { } linq } query && linq == typeof(Enumerable))
                {
                    found.Add($"{NameOf(method)} (LINQ's {query.Name})");
                    break;
                }
        Assert.True(found.Count == 0, "A foreach through an interface, or LINQ, makes an enumerator every frame (loop by index, or over the concrete list): " + string.Join(", ", found));
    }

    [Fact]
    public void TheWidgetsPlacementBoxesNothing()
    {
        // Every widget is placed every frame (MovableWidget.UpdateLayout), beside what its attach targets read off the screen: each method of
        // the mod giving a screen rect. A value boxed there is garbage on every frame (a dev review: the HP bar's combat id, compared as an
        // object, made 24 bytes on every frame of every fight).
        var methods = new List<MethodBase> { Method(typeof(MovableWidget), nameof(MovableWidget.UpdateLayout)), Method(typeof(MovableWidget), "Placement") };
        methods.AddRange(Mod.GetTypes().SelectMany(type => type.GetMethods(All))
            .Where(method => method.ReturnType == typeof(Godot.Rect2) || method.ReturnType == typeof(Godot.Rect2?)));
        var found = new List<string>();
        foreach (var method in methods)
            foreach (var instruction in Code(method) ?? new())
                if (instruction.opcode == OpCodes.Box)
                {
                    found.Add($"{NameOf(method)} (boxes {(instruction.operand as Type)?.Name})");
                    break;
                }
        Assert.True(found.Count == 0, "A value boxed while widgets are placed, every frame (compare it as its own type): " + string.Join(", ", found));
    }

    /// <summary>A game getter that makes garbage on every call: a closure, an iterator or a lambda in its own code, or LINQ (CardModel.Pile).</summary>
    private static bool MakesGarbage(MethodInfo getter) =>
        (Code(getter) ?? new()).Any(instruction =>
            instruction.opcode == OpCodes.Newobj && instruction.operand is ConstructorInfo { DeclaringType: { } made } && (made.Name.Contains("DisplayClass", StringComparison.Ordinal) || made.Name.StartsWith('<') || typeof(Delegate).IsAssignableFrom(made))
            || instruction.operand is MethodInfo { DeclaringType: { } linq } && linq == typeof(Enumerable));

    [Fact]
    public void WhatRunsOnEveryFrameAsksNoGameGetterThatMakesGarbage()
    {
        // What runs on every frame whatever changed: the code every feature shares, the widgets' placement, and the offered cards' frame (a dev
        // review: CardModel.Pile, asked of each card on a card reward every frame, looks through your piles with a closure: 0.5 KB a frame).
        var methods = SharedFrameCode();
        methods.Add(Method(typeof(MovableWidget), nameof(MovableWidget.UpdateLayout)));
        methods.Add(Method(typeof(SpireQoL.Features.RunReminders), nameof(SpireQoL.Features.RunReminders.OfferedCardTabs)));
        methods.Add(Method(typeof(SpireQoL.Features.RunReminders), "OfferedCards"));
        var found = new List<string>();
        foreach (var method in methods)
            foreach (var instruction in Code(method) ?? new())
                if (instruction.operand is MethodInfo { IsSpecialName: true, DeclaringType.Namespace: { } space } getter && getter.Name.StartsWith("get_", StringComparison.Ordinal)
                    && space.StartsWith("MegaCrit", StringComparison.Ordinal) && MakesGarbage(getter))
                    found.Add($"{NameOf(method)} ({getter.DeclaringType!.Name}.{getter.Name[4..]})");
        Assert.True(found.Count == 0, "A game getter that makes garbage, asked on every frame (ask it when what it reads changes, in a method of its own): " + string.Join(", ", found.Distinct()));
    }

    /// <summary>A method's identity across the ways reflection hands it out (a call's operand and GetMethods can be different objects).</summary>
    private static (Module, int) Identity(MethodBase method) => (method.Module, method.MetadataToken);

    /// <summary>
    /// SimModels' members that ask the models (wait for their read while it's on its worker): read from its code, those that load its models (the
    /// Models field) or call one that does.
    /// </summary>
    private static HashSet<(Module, int)> ModelAsks()
    {
        var simModels = typeof(SpireQoL.Sim.SimModels);
        var models = simModels.GetField("Models", All) ?? throw new InvalidOperationException("SimModels.Models is gone: update the scan");
        var methods = simModels.GetMethods(All).Cast<MethodBase>().ToList();
        var asks = new HashSet<(Module, int)>();
        for (var grew = true; grew;)
        {
            grew = false;
            foreach (var method in methods)
                if (!asks.Contains(Identity(method)) && (Code(method) ?? new()).Any(instruction =>
                        instruction.operand is FieldInfo field && field.MetadataToken == models.MetadataToken && field.Module == models.Module
                        || instruction.operand is MethodBase called && asks.Contains(Identity(called))))
                    grew = asks.Add(Identity(method)) || grew;
        }
        return asks;
    }

    [Fact]
    public void NoStaticInitializerWaitsForTheModels()
    {
        // A dev review: the play check's static initializer asked the models, so its first frame (the main menu, as the game starts) waited 1.4 s for
        // their read on its worker. A class's static initializer runs where the class is first touched, often a frame: it asks the models lazily
        // instead (a Lazy, a method), once a prediction has them. Followed through the mod's own code it calls and the static initializers of the
        // classes whose statics it touches; a lambda it only makes isn't run (a Lazy's, a delegate kept for later), one passed to a method is.
        var asks = ModelAsks();
        Assert.NotEmpty(asks);
        var reaches = new Dictionary<(Module, int), string?>();
        string? Reach(MethodBase method, int depth)
        {
            var identity = Identity(method);
            if (asks.Contains(identity)) return $"SimModels.{method.Name}";
            if (method.Module != Mod.ManifestModule || depth > 12) return null;
            if (reaches.TryGetValue(identity, out var known)) return known;
            reaches[identity] = null; // a cycle reads as reaching nothing
            var code = Code(method) ?? new();
            string? found = null;
            for (var position = 0; position < code.Count && found == null; position++)
            {
                var instruction = code[position];
                var next = instruction.operand switch
                {
                    // A lambda made here and handed to a Lazy (or kept in a field) runs later; one handed to a method may run now.
                    MethodBase lambda when instruction.opcode == OpCodes.Ldftn && !RunsLater(code, position) => lambda,
                    MethodBase called when instruction.opcode != OpCodes.Ldftn && instruction.opcode != OpCodes.Ldvirtftn => called,
                    FieldInfo { IsStatic: true, DeclaringType: { } owner } when owner != method.DeclaringType && owner.TypeInitializer is { } initializer => initializer,
                    _ => null,
                };
                if (next != null && Reach(next, depth + 1) is { } path) found = $"{next.DeclaringType?.Name}.{next.Name} → {path}";
            }
            return reaches[identity] = found;
        }
        var found = new List<string>();
        foreach (var type in Mod.GetTypes())
            if (type.TypeInitializer is { } initializer && Reach(initializer, depth: 0) is { } path)
                found.Add($"{type.FullName}: {path}");
        Assert.True(found.Count == 0, "Static initializers that ask the models, so the frame that first touches their class waits for the models' read (ask them in a Lazy or a method instead): " + string.Join("; ", found));
    }

    /// <summary>
    /// The delegate the lambda at <paramref name="at"/> makes is kept for later: handed to a Lazy's constructor, or stored in a field, before any call
    /// takes it (the delegate's own constructor aside).
    /// </summary>
    private static bool RunsLater(List<HarmonyLib.CodeInstruction> code, int at)
    {
        for (var i = at + 1; i < code.Count && i <= at + 6; i++)
        {
            switch (code[i].operand)
            {
                case ConstructorInfo { DeclaringType: { } made } when typeof(Delegate).IsAssignableFrom(made):
                    continue;
                case ConstructorInfo { DeclaringType: { IsGenericType: true } made } when made.GetGenericTypeDefinition() == typeof(Lazy<>):
                    return true;
                // The compiler's cache of a lambda that captures nothing (<>9__...): the delegate goes on to what follows.
                case FieldInfo { Name: var cache } when cache.StartsWith("<>", StringComparison.Ordinal):
                    continue;
                case FieldInfo when code[i].opcode == OpCodes.Stsfld || code[i].opcode == OpCodes.Stfld:
                    return true;
                case MethodBase:
                    return false;
            }
        }
        return false;
    }

    [Fact]
    public void NoGodotNameIsMadeFromAStringOnEveryCall()
    {
        var found = new List<string>();
        foreach (var type in Mod.GetTypes())
        {
            if (type == typeof(GodotNames)) continue; // where each one is made, once
            foreach (var method in type.GetMethods(All).Cast<MethodBase>().Concat(type.GetConstructors(All)))
            {
                if (method is ConstructorInfo { IsStatic: true }) continue; // a static initializer runs once
                foreach (var instruction in Code(method) ?? new())
                {
                    var made = instruction.operand switch
                    {
                        MethodInfo { Name: "op_Implicit", DeclaringType.Namespace: "Godot" } conversion when conversion.GetParameters() is [{ ParameterType: var from }] && from == typeof(string) => conversion.ReturnType.Name,
                        ConstructorInfo { DeclaringType: { Namespace: "Godot" } godotType } constructor when instruction.opcode == OpCodes.Newobj
                            && godotType.Name is "StringName" or "NodePath" && constructor.GetParameters() is [{ ParameterType: var from }] && from == typeof(string) => godotType.Name,
                        _ => null,
                    };
                    if (made == null) continue;
                    found.Add($"{type.Name}.{method.Name} ({made})");
                    break;
                }
            }
        }
        Assert.True(found.Count == 0, "Godot names made from a string on every call (GodotNames.Name / GodotNames.Path, or a static field): " + string.Join(", ", found));
    }
}
