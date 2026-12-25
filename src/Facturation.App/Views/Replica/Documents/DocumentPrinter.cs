using System;
using System.Collections.Generic;
using System.Linq;
using System.Printing;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using Facturation.App.Resources;

namespace Facturation.App.Views.Replica.Documents;

/// <summary>Sends documents to a Windows printer. A printer that is missing or refuses gives a sentence to show, never an error that could hide a saved sale.</summary>
internal static class DocumentPrinter
{
    /// <summary>Prints a till ticket on the printer of the settings, without any window.</summary>
    /// <param name="model">The ticket.</param>
    /// <param name="problem">What to tell the person, or null when it was sent.</param>
    /// <returns>False when no ticket printer is chosen in the settings; nothing was done then.</returns>
    internal static bool TryPrintTicket(PrintModel model, out string problem)
    {
        problem = null;
        var name = ShopSettings.Text("TicketPrinter");
        if (name.Length == 0)
        {
            return false;
        }

        try
        {
            using var queue = Find(name);
            problem = queue == null
                ? Texts.Format("Print.NoPrinter", name)
                : Send(model, PaperKind.Ticket, queue, queue.UserPrintTicket ?? queue.DefaultPrintTicket, TicketCopies);
        }
        catch (PrintSystemException)
        {
            problem = Texts.Format("Print.Failed", name);
        }

        return true;
    }

    /// <summary>How many tickets each sale gives.</summary>
    internal static int TicketCopies => ShopSettings.IsOn("TicketCopies") ? 2 : 1;

    /// <summary>The printer with this name, or null when it was removed, renamed or cannot be reached.</summary>
    internal static PrintQueue Find(string name)
    {
        try
        {
            // Asked with its server, because a shared printer does not belong to this PC.
            var isShared = name.StartsWith(@"\\", StringComparison.Ordinal);
            var cut = isShared ? name.LastIndexOf('\\') : -1;
            var server = isShared ? new PrintServer(name.Substring(0, cut)) : new LocalPrintServer();
            return server.GetPrintQueue(name.Substring(cut + 1));
        }
        catch (PrintSystemException)
        {
            return null;
        }
    }

    /// <summary>Prints a document.</summary>
    /// <param name="model">The document.</param>
    /// <param name="paper">The paper.</param>
    /// <param name="queue">The printer.</param>
    /// <param name="ticket">The choices of the print window, for example the tray.</param>
    /// <param name="copies">Sent one after the other, because many ticket printers ignore the number of copies; 1 leaves the number of the print window.</param>
    /// <returns>Null when it was sent, otherwise the sentence to show.</returns>
    internal static string Send(PrintModel model, PaperKind paper, PrintQueue queue, PrintTicket ticket, int copies = 1)
    {
        try
        {
            queue.Refresh();
            for (var i = 0; i < copies; i++)
            {
                var pages = DocumentPages.Build(model, paper);
                var size = SizeOf(pages);
                var wanted = ticket.Clone();
                wanted.PageMediaSize = paper switch
                {
                    PaperKind.A4 => new PageMediaSize(PageMediaSizeName.ISOA4),
                    PaperKind.A5 => new PageMediaSize(PageMediaSizeName.ISOA5),
                    _ => new PageMediaSize(size.Width, size.Height),
                };
                var accepted = queue.MergeAndValidatePrintTicket(queue.DefaultPrintTicket, wanted).ValidatedPrintTicket;
                var fit = Transform.Identity;
                if (paper == PaperKind.Ticket && queue.GetPrintCapabilities(accepted).PageImageableArea is { } area)
                {
                    fit = FitWidth(size.Width, DocumentPages.TicketMargin, area.OriginWidth, area.ExtentWidth);
                    if (area.ExtentHeight > 0 && size.Height * fit.Value.M22 > area.ExtentHeight)
                    {
                        pages = DocumentPages.Build(model, paper, area.ExtentHeight / fit.Value.M22);
                        size = SizeOf(pages);
                    }
                }

                queue.CurrentJobSettings.Description = (model.Title + " " + model.Number).Trim();
                PrintQueue.CreateXpsDocumentWriter(queue).Write(Document(pages, size, fit), accepted);
            }

            return queue.IsOffline ? Texts.Format("Print.Offline", queue.Name) : queue.IsOutOfPaper ? Texts.Format("Print.NoPaper", queue.Name) : null;
        }
        catch (Exception e) when (e is PrintSystemException or System.Runtime.InteropServices.COMException or System.IO.IOException or InvalidOperationException)
        {
            return Texts.Format("Print.Failed", queue.Name);
        }
    }

    /// <summary>
    /// Moves and, if needed, shrinks a ticket so that its text stands inside the part of the roll the printer can reach.
    /// An 80 mm roll is often printed on 72 mm only.
    /// </summary>
    /// <param name="pageWidth">The width of the drawn ticket.</param>
    /// <param name="margin">Its empty border on each side.</param>
    /// <param name="origin">Where the printable part begins.</param>
    /// <param name="extent">How wide the printable part is.</param>
    internal static Transform FitWidth(double pageWidth, double margin, double origin, double extent)
    {
        var text = pageWidth - 2 * margin;
        var scale = extent <= 0 ? 1 : Math.Min(1, extent / text);
        return new MatrixTransform(scale, 0, 0, scale, extent <= 0 ? 0 : origin - margin * scale, 0);
    }

    private static Size SizeOf(IReadOnlyList<FrameworkElement> pages) => new(pages[0].ActualWidth, pages.Max(p => p.ActualHeight));

    private static DocumentPaginator Document(IReadOnlyList<FrameworkElement> pages, Size size, Transform fit)
    {
        var document = new FixedDocument();
        foreach (var page in pages)
        {
            page.RenderTransform = fit;
            document.Pages.Add(new PageContent { Child = new FixedPage { Width = size.Width, Height = size.Height, Children = { page } } });
        }

        document.DocumentPaginator.PageSize = size;
        return document.DocumentPaginator;
    }
}
