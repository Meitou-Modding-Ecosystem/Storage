using System.Reflection;

namespace Storage.Ui;

/// <summary>
/// Where the mod's building panel buttons stand among all mods' buttons (docs/storage.md "Panel order"): the engine's
/// <c>UiBuildingAction.Priority</c> (higher shows higher up, default 0), set by reflection so the mod still runs on a Meitou without it, where
/// the buttons keep load order.
/// </summary>
public static class PanelOrder
{
    /// <summary>
    /// A building's own main button (Manage storehouse): above other mods' buttons.
    /// </summary>
    public const int Own = 10;

    /// <summary>
    /// A button every player building gets (Rename): below the buttons of the building's own mod.
    /// </summary>
    public const int Every = -10;

    /// <summary>
    /// The name of the engine's priority property.
    /// </summary>
    const string Property = "Priority";

    /// <summary>
    /// Sets <paramref name="action"/>'s priority to <paramref name="priority"/> where its type has a writable <c>int Priority</c>; returns it either
    /// way. Call it on a button just made, before the panel sees it.
    /// </summary>
    public static T At<T>(this T action, int priority) where T : class
    {
        if (action.GetType().GetProperty(Property, BindingFlags.Public | BindingFlags.Instance) is { CanWrite: true } property
            && property.PropertyType == typeof(int))
            property.SetValue(action, priority);

        return action;
    }
}
