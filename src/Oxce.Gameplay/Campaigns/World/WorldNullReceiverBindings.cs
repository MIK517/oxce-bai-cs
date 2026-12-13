using Oxce.Gameplay.Battles;
using Oxce.Scripting.Api;
using Oxce.Scripting.Compilation;
using Oxce.Scripting.Runtime;

namespace Oxce.Gameplay.Campaigns.World;

/// <summary>
/// The bindings a strategic script (detection, price, country) can call whose receiver is always null there: those of the battle's
/// <c>BattleGame</c> and <c>Tile</c>, which no strategic input or binding hands out, and every binding with an editable receiver, because a
/// strategic parser's inputs are const and a <c>var ptre</c> local holds null (no strategic binding returns an editable pointer but for a null
/// receiver's). The reference's wrappers answer a null receiver with 0, null or no change (<c>BindPropCustomSet</c>, <c>randomChanceScript</c>,
/// <c>getRandomScript</c>, <c>BindListInit</c>), as the battle's handlers do: they test the receiver before they read their host, so they run
/// here without one. <c>Position</c>'s value arithmetic needs no receiver at all.
/// </summary>
internal static class WorldNullReceiverBindings
{
    private static readonly ScriptApiCatalog Catalog = ReferenceScriptApiCatalog.Instance;

    /// <summary>
    /// Whether a strategic host runs the binding here; the answer is kept per catalog binding, because the hosts ask on every binding call of a script and
    /// the type lookup allocates (the detection scripts' per-UFO cost, <c>StrategicWorldEnduranceTests</c>).
    /// </summary>
    internal static bool Supports(ScriptBindingDeclaration binding)
    {
        ArgumentNullException.ThrowIfNull(binding);
        return Supported.GetOrAdd(binding, static candidate => Decide(candidate));
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<ScriptBindingDeclaration, bool> Supported = new(ReferenceEqualityComparer.Instance);

    private static bool Decide(ScriptBindingDeclaration binding)
    {
        if (binding.Parameters.Count == 0 || ScriptCompiler.ReferenceUncallableBindings.Contains(binding.Name)) return false;
        if (binding.Parameters[0].Type.IsEditableReference) return true;
        return Catalog.TryGetType(binding.Parameters[0].Type.Id, out var owner) && owner!.Name is "BattleGame" or "Tile" or "Position" &&
            BattleScriptBindings.TryGet(binding.Name, out _);
    }

    /// <summary>Runs a binding <see cref="Supports"/> accepts; an editable receiver's binding the battle has no handler for changes nothing and writes its null value to its outputs.</summary>
    internal static ScriptBindingResult Invoke(ScriptBindingDeclaration binding, Span<ScriptRuntimeValue> args)
    {
        if (BattleScriptBindings.TryGet(binding.Name, out var handler))
        {
            handler(null!, binding, args);
            return ScriptBindingResult.Success;
        }
        for (var index = 1; index < binding.Parameters.Count; index++)
            if (binding.Parameters[index].Writable)
                args[index] = binding.Parameters[index].Type.IsReference ? ScriptRuntimeValue.FromReference(null) : ScriptRuntimeValue.FromScalar(0);
        return ScriptBindingResult.Success;
    }
}
