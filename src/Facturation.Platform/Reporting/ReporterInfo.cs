using System;

namespace Facturation.Platform.Reporting;

/// <summary>Facts about this running program that are attached to every error report.</summary>
public sealed class ReporterInfo
{
    /// <summary>Describes the running program. <paramref name="program"/> is "desktop-app" or "service".</summary>
    public ReporterInfo(string program, string appVersion, string installationId, string shopName)
    {
        Program = program;
        AppVersion = appVersion;
        InstallationId = installationId;
        ShopName = shopName;
    }

    /// <summary>"desktop-app" or "service".</summary>
    public string Program { get; }

    /// <summary>Software version, e.g. "1.0.3".</summary>
    public string AppVersion { get; }

    /// <summary>Identity of this installation.</summary>
    public string InstallationId { get; }

    /// <summary>Shop name.</summary>
    public string ShopName { get; }

    /// <summary>Returns the database structure version when known (the Service sets this once the database is open).</summary>
    public Func<int?> DatabaseSchemaVersion { get; set; } = () => null;
}
