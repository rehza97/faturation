using System.Collections.Generic;
using System.Windows;

namespace Facturation.App.Views.Replica.Documents;

/// <summary>Asks where to save a table and writes it as an Excel file.</summary>
internal static class SpreadsheetExport
{
    /// <summary>Saves the table.</summary>
    /// <param name="owner">The window to open over.</param>
    /// <param name="title">The file name proposed.</param>
    /// <param name="headers">The titles of the columns.</param>
    /// <param name="rows">The lines.</param>
    internal static void Save(Window owner, string title, IReadOnlyList<string> headers, IReadOnlyList<IReadOnlyList<string>> rows)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog { Filter = "Excel (*.xlsx)|*.xlsx", FileName = title + ".xlsx" };
        if (dialog.ShowDialog(owner) == true)
        {
            ScreenFiles.Save(owner, dialog.FileName, stream => SpreadsheetFile.Write(stream, headers, rows));
        }
    }
}
