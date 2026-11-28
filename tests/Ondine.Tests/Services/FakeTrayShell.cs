using Oire.Ondine.Services;

namespace Oire.Ondine.Tests.Services;

/// <summary>
/// An <see cref="ITrayShell"/> that puts nothing in the real system tray and shows no menu: it keeps every call, and
/// answers as told.
/// </summary>
internal sealed class FakeTrayShell: ITrayShell {
    private readonly Lock _lock = new();
    private readonly List<string> _calls = [];

    /// <summary>Every call, in order: "add Ondine: 2 downloading", "version 4", "modify …", "delete", "menu".</summary>
    public IReadOnlyList<string> Calls {
        get {
            lock (_lock) {
                return [.. _calls];
            }
        }
    }

    /// <summary>Whether the shell takes the icon.</summary>
    public bool AcceptsAdd { get; set; } = true;

    /// <summary>Whether the shell still has the icon when it's changed.</summary>
    public bool AcceptsModify { get; set; } = true;

    /// <summary>Whether the shell takes version 4, which brings the keyboard's messages.</summary>
    public bool AcceptsVersion { get; set; } = true;

    /// <summary>The window and callback message of the last add.</summary>
    public (nint Window, uint Id, uint CallbackMessage, nint Icon)? LastAdd { get; private set; }

    /// <summary>The menus shown: their items, where, and whether right to left.</summary>
    public List<(IReadOnlyList<string?> Items, int X, int Y, bool RightToLeft)> Menus { get; } = [];

    /// <summary>What the user chooses in a menu: an item's index, or -1 for Escape.</summary>
    public Func<IReadOnlyList<string?>, int> Choose { get; set; } = static _ => -1;

    public bool Add(nint window, uint id, uint callbackMessage, nint icon, string tooltip) {
        Record($"add {tooltip}");
        LastAdd = (window, id, callbackMessage, icon);
        return AcceptsAdd;
    }

    public bool SetVersion(nint window, uint id) {
        Record("version 4");
        return AcceptsVersion;
    }

    public bool Modify(nint window, uint id, nint icon, string tooltip) {
        Record($"modify {tooltip}");
        return AcceptsModify;
    }

    public bool Delete(nint window, uint id) {
        Record("delete");
        return true;
    }

    public int ShowMenu(nint window, IReadOnlyList<string?> items, int x, int y, bool rightToLeft) {
        Record("menu");
        Menus.Add((items, x, y, rightToLeft));
        return Choose(items);
    }

    private void Record(string call) {
        lock (_lock) {
            _calls.Add(call);
        }
    }
}
