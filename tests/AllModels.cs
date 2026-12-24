using VibeCast.Retro.Room;

namespace VibeCast.Retro.Tests;

/// <summary>The shapes of all rooms, which every test in this process shares. The app puts them together on one thread, but tests run beside each other.</summary>
internal static class AllModels
{
    private static readonly object Door = new();
    public static async Task<Models> Ready(Action<Models>? first = null)
    {
        var models = await Models.Ready(Skin.Of("sea"));
        lock (Door) { first?.Invoke(models); models.Merge(true); }
        return models;
    }
    /// <summary>Also the looks that nobody asked for yet.</summary>
    public static void Merge(Models models) { lock (Door) models.Merge(true); }
}
