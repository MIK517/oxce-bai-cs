namespace Oxce.Core.Options;

/// <summary>The value type of a user option (<c>OptionType</c>, <c>OptionInfo.h:28</c>).</summary>
public enum UserOptionType
{
    /// <summary>A flag, held as <c>true</c> or <c>false</c>.</summary>
    Boolean,

    /// <summary>An integer, held in decimal.</summary>
    Number,

    /// <summary>A string, held as it is.</summary>
    Text,

    /// <summary>A key binding: the SDL 1.2 key code as an integer, held in decimal.</summary>
    KeyBinding,
}

/// <summary>The part of the program that owns a user option (<c>OptionOwner</c>); the reference's forks add their own.</summary>
public enum UserOptionOwner
{
    /// <summary>OpenXcom.</summary>
    OpenXcom,

    /// <summary>OpenXcom Extended.</summary>
    Extended,

    /// <summary>The reference checkout's own additions (<c>OPTION_OTHER</c>).</summary>
    Other,

    /// <summary>This port's own, which the reference does not have.</summary>
    Port,
}

/// <summary>
/// One user option of the catalog: the key it is saved under, its type, its default as text, and the language ids of its category and
/// description (<c>OptionInfo</c>). A <c>HIDDEN</c> category is a category: the reference's passes test only that it is not empty.
/// </summary>
public sealed record UserOptionInfo(
    string Id,
    UserOptionType Type,
    string Default,
    string Category,
    string Description,
    UserOptionOwner Owner)
{
    /// <summary>Whether the option is the player's alone, so that no mod recommends or fixes it (<see cref="ModUserOptions"/>).</summary>
    public bool PlayerOnly { get; init; }
}
