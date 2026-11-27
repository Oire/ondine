using WxKit;

namespace Oire.Ondine.Tests.Ui;

/// <summary>What a message box said, read while it was open: wxWidgets destroys it once it's closed.</summary>
internal sealed record ShownMessage(string Message, MessageDialogStyle Style);
