namespace Oire.Ondine.Ui;

/// <summary>
/// One level of a window's menus, as the user moves through it: the menu bar's titles, or a menu's items (its
/// submenus' titles included, separators left out). Tests check each level's mnemonics with it.
/// </summary>
/// <param name="Name">Which level it is, for test messages: "Menu bar", "View", "View, Show".</param>
/// <param name="Labels">The labels, with their mnemonic's ampersand and any shortcut after a tab.</param>
internal sealed record MenuLevel(string Name, IReadOnlyList<string> Labels);
