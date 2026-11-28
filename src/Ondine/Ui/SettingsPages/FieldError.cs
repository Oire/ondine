using WxKit;

namespace Oire.Ondine.Ui.SettingsPages;

/// <summary>Why a Settings page can't be saved as it is: the field to fix, and what's wrong, in plain words.</summary>
/// <param name="Field">The field the focus goes to.</param>
/// <param name="Message">What's wrong, naming the field and the values it takes.</param>
internal sealed record FieldError(Window Field, string Message);
