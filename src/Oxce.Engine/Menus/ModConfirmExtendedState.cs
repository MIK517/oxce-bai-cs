using Oxce.Engine.Widgets;

namespace Oxce.Engine.Menus;

/// <summary>
/// <c>ModConfirmExtendedState</c>: asks before a master or an add-on that this engine or the master does not fit is chosen. Without the engine
/// for it there is only Cancel.
/// </summary>
public sealed class ModConfirmExtendedState : ScreenState
{
    private const string Category = OptionsBaseState.Category;

    /// <param name="context">The screen context.</param>
    /// <param name="list">The mod list below.</param>
    /// <param name="mod">The mod that does not fit.</param>
    /// <param name="master">The current master for an add-on; null for a master.</param>
    /// <param name="engine"><c>OPENXCOM_VERSION_ENGINE</c>.</param>
    public ModConfirmExtendedState(ScreenContext context, ModListState list, ModEntry mod, ModEntry? master, string engine)
        : base(context)
    {
        ArgumentNullException.ThrowIfNull(list);
        ArgumentNullException.ThrowIfNull(mod);
        ToggleScreen();

        Window = new Window(this, 256, 100, 32, 50, WindowPopup.Both);
        Yes = new TextButton(60, 18, 60, 122);
        No = new TextButton(60, 18, 200, 122);
        Title = new Text(246, 50, 37, 64);

        SetInterface(Category);

        Add(Window, "confirmDefaults", Category);
        Add(Yes, "confirmDefaults", Category);
        Add(No, "confirmDefaults", Category);
        Add(Title, "confirmDefaults", Category);

        CenterAllSurfaces();

        SetWindowBackground(Window, Category);

        Yes.SetText(Tr("STR_YES").Text);
        Yes.OnMouseClick(_ =>
        {
            PopState();
            if (mod.IsMaster) list.ChangeMaster();
            else list.ToggleMod();
        });
        Yes.SetVisible(mod.EngineOk);

        No.SetText(Tr("STR_CANCEL").Text);
        No.OnMouseClick(_ =>
        {
            PopState();
            if (mod.IsMaster) list.RevertMaster();
        });

        Title.SetAlign(TextHorizontalAlign.Center);
        Title.SetBig();
        Title.SetWordWrap(true);
        Title.SetText(master is not null && !mod.IsParentMasterOk(master.Id)
            ? Tr("STR_MASTER_MOD_VERSION_REQUIRED_QUESTION").Arg(mod.RequiredMasterVersion).Arg(master.Version).Text
            : mod.RequiredExtendedEngine != engine
                ? Tr("STR_OXCE_REQUIRED_QUESTION").Arg(mod.RequiredExtendedEngine).Text
                : Tr("STR_VERSION_REQUIRED_QUESTION").Arg(mod.RequiredExtendedVersion).Text);
    }

    public Window Window { get; }

    public TextButton Yes { get; }

    public TextButton No { get; }

    public Text Title { get; }
}
