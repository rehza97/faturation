namespace Facturation.Platform.Backup;

/// <summary>What a backup file says about itself. It can be read without the key, so it holds nothing private beyond the shop's name.</summary>
public sealed class BackupInfo
{
    /// <summary>The version of the file layout. A program refuses a layout it does not know.</summary>
    public int Format { get; set; } = BackupArchive.CurrentFormat;

    /// <summary>The shop's name.</summary>
    public string ShopName { get; set; }

    /// <summary>When it was made, local time (<c>yyyy-MM-ddTHH:mm:ss</c>).</summary>
    public string MadeAt { get; set; }

    /// <summary>How many structure scripts the database had.</summary>
    public int SchemaVersion { get; set; }

    /// <summary>The SHA-256 of the database inside, to notice a damaged file.</summary>
    public string DatabaseHash { get; set; }
}
