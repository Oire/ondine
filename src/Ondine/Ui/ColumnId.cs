namespace Oire.Ondine.Ui;

/// <summary>
/// The columns of the torrent list, by the names <c>settings.json</c> keeps them under. The order here is the
/// default order.
/// </summary>
internal enum ColumnId {
    Name,
    Status,
    Progress,
    Size,
    DownloadSpeed,
    UploadSpeed,
    Seeds,
    Peers,
    TimeLeft,
    Ratio,
}
