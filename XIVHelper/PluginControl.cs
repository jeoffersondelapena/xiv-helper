using System.Reflection;
using Dalamud.Plugin;

namespace XIVHelper;

// Dalamud has no public API to load or reload another plugin; this walks the same internals ECommons relies on.
internal static class PluginControl
{
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

    public static string State(IDalamudPluginInterface pluginInterface, string internalName)
    {
        var found = Find(pluginInterface, internalName);
        if (found is null)
            return "not installed";
        var (plugin, type) = found.Value;
        return type.GetProperty("State", Any)?.GetValue(plugin)?.ToString() ?? "unknown";
    }

    /// <summary>Reload a loaded plugin, or load one that is not; returns what was done. note hears what went wrong on
    /// the way without stopping the load.</summary>
    public static async Task<string> Load(IDalamudPluginInterface pluginInterface, string internalName, Action<string>? note = null)
    {
        var (plugin, type) = Find(pluginInterface, internalName)
                             ?? throw new InvalidOperationException($"{internalName} is not in Dalamud's plugin list");
        var isLoaded = type.GetProperty("IsLoaded", Any)?.GetValue(plugin) as bool? ?? false;
        if (isLoaded)
        {
            var reload = type.GetMethod("ReloadAsync", Any, Type.EmptyTypes)
                         ?? throw new InvalidOperationException("this Dalamud build has no ReloadAsync");
            await (Task)reload.Invoke(plugin, null)!;
            return "reloaded";
        }

        // Dalamud keeps the manifest it read: a build placed since would be judged by the manifest it replaced
        try { DevPlugin.RereadManifest(plugin); }
        catch (Exception ex)
        {
            note?.Invoke($"{internalName}: its manifest could not be read again ({(ex.InnerException ?? ex).Message}); the load goes by the one Dalamud holds");
        }
        var load = type.GetMethods(Any).FirstOrDefault(m => m.Name == "LoadAsync")
                   ?? throw new InvalidOperationException("this Dalamud build has no LoadAsync");
        var args = load.GetParameters().Select(DefaultArgument).ToArray();
        await (Task)load.Invoke(plugin, args)!;
        return "loaded";
    }

    private static object? DefaultArgument(ParameterInfo parameter)
    {
        if (parameter.ParameterType.IsEnum)
        {
            var names = Enum.GetNames(parameter.ParameterType);
            var preferred = names.FirstOrDefault(n => n == "Installer") ?? names.FirstOrDefault(n => n == "Reload") ?? names[0];
            return Enum.Parse(parameter.ParameterType, preferred);
        }
        if (parameter.HasDefaultValue)
            return parameter.DefaultValue;
        return parameter.ParameterType.IsValueType ? Activator.CreateInstance(parameter.ParameterType) : null;
    }

    /// <summary>The game version Dalamud judges plugins by, the one this game window started with. Reached is false when
    /// this Dalamud build keeps it elsewhere; a version of null was reached and means Dalamud refuses no plugin for it.</summary>
    public static (bool Reached, string? Version) GameVersion(IDalamudPluginInterface pluginInterface)
    {
        try
        {
            var dalamud = pluginInterface.GetType().Assembly;
            var type = dalamud.GetType("Dalamud.Dalamud");
            var service = type is null ? null : dalamud.GetType("Dalamud.Service`1")?.MakeGenericType(type);
            var instance = service?.GetMethod("Get", Any, Type.EmptyTypes)?.Invoke(null, null);
            var start = instance is null ? null : type!.GetProperty("StartInfo", Any)?.GetValue(instance);
            var version = start?.GetType().GetProperty("GameVersion", Any);
            return version is null ? (false, null) : (true, version.GetValue(start)?.ToString());
        }
        catch (Exception) { return (false, null); }
    }

    /// <summary>The DLL a dev plugin was loaded from, or null when it is not a dev plugin or not installed.</summary>
    public static string? DllPath(IDalamudPluginInterface pluginInterface, string internalName)
    {
        if (Find(pluginInterface, internalName) is not var (plugin, type)) return null;
        var isDev = type.GetProperty("IsDev", Any)?.GetValue(plugin) as bool? ?? false;
        if (!isDev) return null;
        return (type.GetProperty("DllFile", Any)?.GetValue(plugin) as FileInfo)?.FullName;
    }

    /// <summary>The plugin object of a loaded plugin, or null while it is not loaded.</summary>
    public static object? Instance(IDalamudPluginInterface pluginInterface, string internalName)
    {
        if (Find(pluginInterface, internalName) is not var (plugin, type)) return null;
        if (type.GetProperty("IsLoaded", Any)?.GetValue(plugin) as bool? != true) return null;
        // Dalamud's field name is its own business: the one plugin object in there is it
        return type.GetField("instance", Any)?.GetValue(plugin)
               ?? type.GetFields(Any).Select(f => f.IsStatic ? null : f.GetValue(plugin)).FirstOrDefault(v => v is IDalamudPlugin);
    }

    /// <summary>Dalamud's record of an installed plugin and its type, or null when it is not installed.</summary>
    public static (object plugin, Type type)? Find(IDalamudPluginInterface pluginInterface, string internalName)
    {
        var dalamud = pluginInterface.GetType().Assembly;
        var managerType = dalamud.GetType("Dalamud.Plugin.Internal.PluginManager", throwOnError: true)!;
        var serviceType = dalamud.GetType("Dalamud.Service`1", throwOnError: true)!.MakeGenericType(managerType);
        var manager = serviceType.GetMethod("Get", Any, Type.EmptyTypes)?.Invoke(null, null)
                      ?? throw new InvalidOperationException("Dalamud's plugin manager is not available");
        var plugins = managerType.GetProperty("InstalledPlugins", Any)?.GetValue(manager) as System.Collections.IEnumerable
                      ?? throw new InvalidOperationException("Dalamud's plugin list is not readable");
        foreach (var plugin in plugins)
        {
            var type = plugin.GetType();
            if (type.GetProperty("InternalName", Any)?.GetValue(plugin) as string == internalName)
                return (plugin, type);
        }
        return null;
    }
}
