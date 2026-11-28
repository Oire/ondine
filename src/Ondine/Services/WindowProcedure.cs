namespace Oire.Ondine.Services;

/// <summary>
/// A window procedure, as Windows calls it: what <see cref="SubclassedWindow"/> puts on the hidden windows of
/// <see cref="HotkeyService"/> and <see cref="NotifyIconService"/>.
/// </summary>
internal delegate nint WindowProcedure(nint window, uint message, nint wParam, nint lParam);
