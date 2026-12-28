using Oxce.Engine.Menus;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Contracts;
using Oxce.Rendering;

namespace Oxce.Engine.Battlescape;

/// <summary>
/// What the debriefing and the windows after it have in common: OK takes the state off the stack and leads to whatever follows it, once the host answers for that.
/// </summary>
/// <param name="context">The screen context.</param>
/// <param name="closed">Runs after OK has taken the state off the stack.</param>
/// <param name="isBusy">Whether the host runs a command, so that what follows OK cannot be asked of it: OK says so then and is pressed again. Null for a host that never does.</param>
public abstract class DebriefingWindowState(ScreenContext context, Action closed, Func<bool>? isBusy) : ScreenState(context)
{
    private readonly Action _closed = closed ?? throw new ArgumentNullException(nameof(closed));

    /// <summary>OK by the button and by its two keys.</summary>
    private protected void ClosesBy(TextButton ok)
    {
        ok.SetText(Tr("STR_OK").Text);
        ok.OnMouseClick(_ => Close());
        ok.OnKeyboardPress(_ => Close(), Context.Keys["keyOk"]);
        ok.OnKeyboardPress(_ => Close(), Context.Keys["keyCancel"]);
    }

    private void Close()
    {
        if (isBusy?.Invoke() == true)
        {
            Refuse(SessionReasons.CommandRunning);
            return;
        }
        PopState();
        _closed();
    }

    /// <summary>Shows a refusal's code in a window over this one.</summary>
    private protected abstract void Refuse(string code);

    private protected void Refuse(string code, int color, int backgroundColor) =>
        Context.Screens!.Push(new ErrorMessageState(Context, code, Palette, color, "BACK01.SCR", backgroundColor));

    /// <summary>The refusal's window in the colours of a window that has none of its own for one, as the reference shows none there.</summary>
    private protected void Refuse(string code, string category, TextButton ok) =>
        Refuse(code, ok.Color, Context.Content.GetInterface(category).TryGetElement("palette")?.Color ?? 0);
}
