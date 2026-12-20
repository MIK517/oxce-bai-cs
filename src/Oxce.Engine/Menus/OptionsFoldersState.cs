using Oxce.Engine.Widgets;

namespace Oxce.Engine.Menus;

/// <summary><c>OptionsFoldersState</c>: the folders the game uses, each opened in the system's file manager by a click.</summary>
public sealed class OptionsFoldersState : OptionsBaseState
{
    private const string PageCategory = "foldersMenu";

    /// <param name="context">The screen context.</param>
    /// <param name="application">The application, whose options are being edited (<see cref="GameOptions.Begin"/>).</param>
    /// <param name="origin">The section of the game the options were opened from.</param>
    /// <param name="battleDepth">The running battle's depth, whose palette the screen takes; null without a battle.</param>
    public OptionsFoldersState(ScreenContext context, IGameApplication application, OptionsOrigin origin, int? battleDepth = null)
        : base(context, application, origin, battleDepth)
    {
        SetCategory(Folders);

        var dataTitle = new Text(218, 9, 94, 8);
        var userTitle = new Text(218, 9, 94, 59);
        var saveTitle = new Text(218, 9, 94, 86);
        var configTitle = new Text(218, 9, 94, 121);

        GameData = new Text(218, 17, 94, 18);
        EngineData = new Text(218, 17, 94, 38);
        UserFolder = new Text(218, 17, 94, 69);
        SaveFolder = new Text(218, 25, 94, 96);
        ConfigFolder = new Text(218, 17, 94, 131);

        Add(dataTitle, "text1", PageCategory);
        Add(userTitle, "text1", PageCategory);
        Add(saveTitle, "text1", PageCategory);
        Add(configTitle, "text1", PageCategory);
        Add(GameData, "text2", PageCategory);
        Add(EngineData, "text2", PageCategory);
        Add(UserFolder, "text2", PageCategory);
        Add(SaveFolder, "text2", PageCategory);
        Add(ConfigFolder, "text2", PageCategory);

        CenterAllSurfaces();

        dataTitle.SetText(Tr("STR_DATA_FOLDER").Text);
        userTitle.SetText(Tr("STR_USER_FOLDER").Text);
        saveTitle.SetText(Tr("STR_SAVE_FOLDER").Text);
        configTitle.SetText(Tr("STR_CONFIG_FOLDER").Text);

        var folders = Application.GetFolders();
        SetFolder(GameData, folders.GameData, "STR_DATA_FOLDER_DESC_1");
        SetFolder(EngineData, folders.EngineData, "STR_DATA_FOLDER_DESC_2");
        SetFolder(UserFolder, folders.User, "STR_USER_FOLDER_DESC");
        SetFolder(SaveFolder, folders.Saves, "STR_SAVE_FOLDER_DESC");
        SetFolder(ConfigFolder, folders.Config, "STR_CONFIG_FOLDER_DESC");

        void SetFolder(Text text, string path, string tooltip)
        {
            text.SetText(path);
            text.SetWordWrap(true);
            AddTooltip(text, tooltip);
            text.OnMouseClick(_ => Application.OpenFolder(path));
        }
    }

    public Text GameData { get; }

    public Text EngineData { get; }

    public Text UserFolder { get; }

    public Text SaveFolder { get; }

    public Text ConfigFolder { get; }
}
