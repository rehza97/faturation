using System;
using System.IO;
using System.Windows;
using Facturation.App.Resources;

namespace Facturation.App.Views.Replica.Documents;

/// <summary>Writes a file chosen by the person and says in plain words when it could not be written.</summary>
internal static class ScreenFiles
{
    /// <summary>Writes the content in memory first, so a failure never leaves half a file over the old one.</summary>
    internal static void Save(Window owner, string path, Action<Stream> write)
    {
        try
        {
            using var memory = new MemoryStream();
            write(memory);
            File.WriteAllBytes(path, memory.ToArray());
            ScreenCatalog.Notify(owner, Texts.Format("Label.FichierEnregistreP0", path));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ScreenCatalog.Notify(owner, Texts.Get("Label.LeFichierNAPasPuEtreEnregistreFermezLeSIlEstOuve"));
        }
    }
}
