using System;

namespace Facturation.Service.Backup;

/// <summary>A backup or restore that was refused for a known reason. Nothing was changed.</summary>
public sealed class BackupException : Exception
{
    /// <summary>Creates it with a code of <c>BackupErrors</c>.</summary>
    public BackupException(string code)
        : base("Backup refused: " + code)
    {
        Code = code;
    }

    /// <summary>The code the screens translate.</summary>
    public string Code { get; }
}
