using System;
using System.IO;
using Facturation.Platform.Logging;

namespace Facturation.App.Services;

/// <summary>
/// Remembers who signed in last under this Windows account, so the name is already there the next time. Only the name: never the password.
/// </summary>
public sealed class LastUser
{
    private readonly string _file;
    private readonly ILog _log;

    /// <summary>Uses a file, which is made when it is needed.</summary>
    /// <param name="file">Its full path.</param>
    /// <param name="log">Where a problem with the disk is noted.</param>
    public LastUser(string file, ILog log)
    {
        _file = file;
        _log = log;
    }

    /// <summary>The file of this Windows account.</summary>
    /// <param name="log">Where a problem with the disk is noted.</param>
    public static LastUser OfThisAccount(ILog log) =>
        new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Facturation", "last-user.txt"), log);

    /// <summary>The name, or an empty text when nobody signed in yet or the file cannot be read.</summary>
    public string Read()
    {
        try
        {
            return File.Exists(_file) ? File.ReadAllText(_file).Trim() : string.Empty;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.Warn("The last user name could not be read. " + ex.Message);
            return string.Empty;
        }
    }

    /// <summary>Keeps a name. A problem with the disk is logged and never stops a sign-in.</summary>
    /// <param name="username">The name.</param>
    public void Keep(string username)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file));
            File.WriteAllText(_file, username);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.Warn("The last user name could not be kept. " + ex.Message);
        }
    }
}
