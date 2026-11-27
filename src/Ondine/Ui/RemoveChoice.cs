namespace Oire.Ondine.Ui;

/// <summary>The answer to the question before removing torrents.</summary>
internal enum RemoveChoice {
    /// <summary>Remove them from the list and keep the downloaded files.</summary>
    Keep,

    /// <summary>Remove them and delete the downloaded files too.</summary>
    Delete,

    /// <summary>Remove nothing: Cancel, Escape or the close button.</summary>
    Cancel,
}
