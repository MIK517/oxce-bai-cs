using System.Runtime.CompilerServices;
using Oxce.Engine.Battlescape;
using Oxce.Engine.Geoscape;
using Oxce.Engine.Input;
using Oxce.Engine.Widgets;
using Oxce.Rendering;

namespace Oxce.TestSupport;

/// <summary>
/// Drives a battle's screens through the application whose stack they are on, as the window's loop does. The application of
/// <see cref="ScreenHarness.BattleLayer"/> has a window of 640x400, so a position of a 640x400 screen is the window's own.
/// </summary>
internal static class BattleScreensInput
{
    private static readonly ConditionalWeakTable<ScreenContext, ScreenApp> Apps = [];

    internal static void Register(ScreenApp app) => Apps.Add(app.Context, app);

    internal static ScreenApp App(ScreenContext layer) =>
        Apps.TryGetValue(layer, out var app) ? app : throw new InvalidOperationException("The context is not one of ScreenHarness.BattleLayer.");

    extension(BattleScreens screens)
    {
        /// <summary>The battle's screens and windows on the stack; the geoscape below is none.</summary>
        internal int Count => screens.Layer.Screens!.States.Count(static state => state is not LegacyLoopState { Client: GeoscapeClient });

        internal IndexedSurface Frame => screens.Layer.Screens!.Draw();

        /// <summary>The application's next cycle, which initialises a new top or tells a revealed one.</summary>
        internal void Cycle() => App(screens.Layer).BeginCycle();

        /// <summary>One event of the window's, and the next cycle, which initialises a new top.</summary>
        /// <param name="input">The event.</param>
        /// <param name="thinks">Whether the top thinks between the two, as in the game: a state that the event opens does so before its first init.</param>
        internal void HandleInput(in GameInputEvent input, bool thinks = false)
        {
            var app = App(screens.Layer);
            app.BeginCycle();
            app.HandleInput(input);
            app.FlushInput();
            if (thinks) app.Compositor.Think();
            app.BeginCycle();
        }

        /// <summary>One fixed step, the top's think, and the next cycle.</summary>
        internal void Tick(TimeSpan interval) => Step(App(screens.Layer), interval);
    }

    extension(GeoscapeClient client)
    {
        /// <summary>The battle's screens above the geoscape.</summary>
        internal BattleScreens Battle => client.BattleContext?.Screens ?? new BattleScreens(client.Setup.Layer!);

        /// <summary>One fixed step of the application the geoscape is shown on.</summary>
        internal void Pass(TimeSpan interval) => Step(App(client.Setup.Layer!), interval);
    }

    private static void Step(ScreenApp app, TimeSpan interval)
    {
        app.BeginCycle();
        (app.Compositor.Top as LegacyLoopState)?.Tick(interval);
        app.Compositor.Think();
        app.BeginCycle();
    }
}
