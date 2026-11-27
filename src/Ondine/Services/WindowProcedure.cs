namespace Oire.Ondine.Services;

/// <summary>A window procedure, as Windows calls it: what <see cref="HotkeyService"/> gives its hidden window.</summary>
internal delegate nint WindowProcedure(nint window, uint message, nint wParam, nint lParam);
