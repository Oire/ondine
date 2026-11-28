namespace Oire.Ondine.Engine;

/// <summary>One tracker of a torrent and how its last request went.</summary>
/// <param name="Url">The tracker's address.</param>
/// <param name="Status">How its last announce went.</param>
/// <param name="Message">The tracker's own failure or warning message, or null when it sent none.</param>
internal sealed record TrackerDetails(string Url, TrackerStatus Status, string? Message = null);
