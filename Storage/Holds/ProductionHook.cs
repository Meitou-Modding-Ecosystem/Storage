using System.Reflection;
using System.Reflection.Emit;
using Meitou.Simulation;

namespace Storage.Holds;

/// <summary>
/// Hands the engine the holds' answer (docs/storage.md "Production holds"): a system implementing the engine's
/// <c>Meitou.Simulation.Production.IProductionHold</c>, asked whether production of an item at a site is paused. The interface is found by name
/// and implemented at run time, so the mod runs on a Meitou without it, where nothing pauses.
/// </summary>
public static class ProductionHook
{
    /// <summary>
    /// The engine interface's full name.
    /// </summary>
    public const string Interface = "Meitou.Simulation.Production.IProductionHold";

    /// <summary>
    /// The running engine's hold interface; null when it has none.
    /// </summary>
    public static Type? Find() => Find(typeof(World).Assembly);

    /// <summary>
    /// The hold interface in <paramref name="engine"/>; null when it has none or its shape is not the one this mod answers.
    /// </summary>
    public static Type? Find(Assembly engine) => Fits(engine.GetType(Interface));

    /// <summary>
    /// A system for <paramref name="hold"/> (an interface shaped like the engine's) that answers with <paramref name="holds"/>(site, item). The
    /// type is emitted with only <c>Holds</c>, so the engine sees no tick step of its own and schedules none.
    /// </summary>
    public static ITickSystem Create(Type hold, Func<string, string, bool> holds)
    {
        var system = (HoldAnswer)Activator.CreateInstance(Emitted(hold))!;
        system.Answer = holds;
        return (ITickSystem)system;
    }

    /// <summary>
    /// <paramref name="hold"/> when it is an <see cref="ITickSystem"/> interface whose <c>Holds(World, in ask)</c> returns a bool and whose ask
    /// carries string <c>Site</c> and <c>Item</c>; otherwise null.
    /// </summary>
    public static Type? Fits(Type? hold)
    {
        if (hold is null || !hold.IsInterface || !typeof(ITickSystem).IsAssignableFrom(hold)) return null;

        var method = hold.GetMethod(HoldAnswer.Method);
        if (method is null || method.ReturnType != typeof(bool)) return null;

        var parameters = method.GetParameters();
        if (parameters.Length != 2 || parameters[0].ParameterType != typeof(World) || !parameters[1].ParameterType.IsByRef) return null;

        var ask = parameters[1].ParameterType.GetElementType()!;
        return Getter(ask, HoldAnswer.Site) is not null && Getter(ask, HoldAnswer.Item) is not null ? hold : null;
    }

    #region Emitting

    /// <summary>
    /// The emitted type per hold interface.
    /// </summary>
    static readonly Dictionary<Type, Type> EmittedTypes = [];

    /// <summary>
    /// The type implementing <paramref name="hold"/> on <see cref="HoldAnswer"/>, emitted once.
    /// </summary>
    static Type Emitted(Type hold)
    {
        lock (EmittedTypes)
        {
            if (!EmittedTypes.TryGetValue(hold, out var type)) EmittedTypes[hold] = type = Emit(hold);
            return type;
        }
    }

    /// <summary>
    /// Emits <c>Holds(World, in ask) => Ask(ask.Site, ask.Item)</c>, with the interface's own parameter modifiers so it matches.
    /// </summary>
    static Type Emit(Type hold)
    {
        var assembly = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("Storage.HoldHook"), AssemblyBuilderAccess.Run);
        var type = assembly.DefineDynamicModule("Storage.HoldHook").DefineType("ProductionHold", TypeAttributes.Public | TypeAttributes.Sealed,
            typeof(HoldAnswer), [hold]);

        var target = hold.GetMethod(HoldAnswer.Method)!;
        var parameters = target.GetParameters();
        var method = type.DefineMethod(HoldAnswer.Method, MethodAttributes.Public | MethodAttributes.Virtual | MethodAttributes.Final |
            MethodAttributes.HideBySig | MethodAttributes.NewSlot, CallingConventions.HasThis, typeof(bool), null, null,
            parameters.Select(p => p.ParameterType).ToArray(),
            parameters.Select(p => p.GetRequiredCustomModifiers()).ToArray(),
            parameters.Select(p => p.GetOptionalCustomModifiers()).ToArray());
        Body(method.GetILGenerator(), parameters[1].ParameterType.GetElementType()!);
        type.DefineMethodOverride(method, target);

        return type.CreateType();
    }

    /// <summary>
    /// The body: <c>this.Ask(ask.Site, ask.Item)</c>, the ask passed by reference.
    /// </summary>
    static void Body(ILGenerator il, Type ask)
    {
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldarg_2);
        il.Emit(ask.IsValueType ? OpCodes.Call : OpCodes.Callvirt, Getter(ask, HoldAnswer.Site)!);
        il.Emit(OpCodes.Ldarg_2);
        il.Emit(ask.IsValueType ? OpCodes.Call : OpCodes.Callvirt, Getter(ask, HoldAnswer.Item)!);
        il.Emit(OpCodes.Call, typeof(HoldAnswer).GetMethod(nameof(HoldAnswer.Ask))!);
        il.Emit(OpCodes.Ret);
    }

    /// <summary>
    /// The public string getter <paramref name="name"/> of a value-type ask; null when it has none.
    /// </summary>
    static MethodInfo? Getter(Type ask, string name) =>
        ask.IsValueType && ask.GetProperty(name)?.GetMethod is { IsPublic: true, IsStatic: false } get && get.ReturnType == typeof(string) ? get : null;

    #endregion
}

/// <summary>
/// The base of the emitted hold: holds the mod's answer. Public because the emitted type derives from it.
/// </summary>
public abstract class HoldAnswer
{
    /// <summary>
    /// The hold method's name.
    /// </summary>
    internal const string Method = "Holds";

    /// <summary>
    /// The ask's site property.
    /// </summary>
    internal const string Site = "Site";

    /// <summary>
    /// The ask's item property.
    /// </summary>
    internal const string Item = "Item";

    /// <summary>
    /// The mod's answer for a site and an item.
    /// </summary>
    internal Func<string, string, bool> Answer = (_, _) => false;

    /// <summary>
    /// Whether production of <paramref name="item"/> at <paramref name="site"/> is paused; called by the emitted <c>Holds</c>.
    /// </summary>
    public bool Ask(string site, string item) => Answer(site, item);
}
