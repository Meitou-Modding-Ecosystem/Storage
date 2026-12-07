using System.Reflection;
using Meitou.Modding;
using Meitou.Simulation;

namespace Storage.Holds;

/// <summary>
/// Hands the engine the holds' answer (docs/storage.md "Production holds"): <c>ModContext.AddProductionHold(Func&lt;World, string, string, bool&gt;)</c>,
/// asked whether production of an item at a site is paused. Found by reflection, so the mod runs on a Meitou without it, where nothing pauses.
/// </summary>
public static class ProductionHook
{
    /// <summary>
    /// The engine method's name.
    /// </summary>
    public const string Method = "AddProductionHold";

    /// <summary>
    /// Registers <paramref name="holds"/> with the engine; false when the running Meitou has no production hold hook.
    /// </summary>
    public static bool TryRegister(ModContext context, Func<World, string, string, bool> holds)
    {
        var method = Find(context.GetType());
        if (method is null) return false;

        method.Invoke(context, [holds]);
        return true;
    }

    /// <summary>
    /// The engine's hook method on a context type; null when it has none.
    /// </summary>
    public static MethodInfo? Find(Type context) =>
        context.GetMethod(Method, BindingFlags.Public | BindingFlags.Instance, [typeof(Func<World, string, string, bool>)]);
}
