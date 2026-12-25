using System;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Facturation.App.Resources;
using Facturation.App.Views.Replica.Forms;

namespace Facturation.App.Views.Replica.Documents;

/// <summary>Shows a document as it will be printed, on A4, A5 or a till roll, and prints it or saves it as a PDF file.</summary>
internal sealed class DocumentPreview : UserControl
{
    private readonly PrintModel _model;
    private readonly StackPanel _pages = new() { HorizontalAlignment = HorizontalAlignment.Center };
    private readonly TextBlock _count = new() { FontSize = 13, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 10, 0) };
    private readonly ScaleTransform _zoom = new(1, 1);
    private PaperKind _paper;

    private DocumentPreview(PrintModel model)
    {
        _model = model;
        _paper = model.Paper;
        _pages.LayoutTransform = _zoom;
        var bar = new WrapPanel { Background = Brushes.White, Margin = new Thickness(0) };
        bar.Children.Add(FormButtons.Create(Texts.Get("Label.Imprimer"), "Preview.Print", (_, _) => Print()));
        bar.Children.Add(FormButtons.Create(Texts.Get("Label.EnregistrerEnPDF"), "Preview.Pdf", (_, _) => SavePdf()));
        foreach (PaperKind paper in Enum.GetValues(typeof(PaperKind)))
        {
            bar.Children.Add(PaperChoice(paper));
        }

        bar.Children.Add(FormButtons.Create("-", "Preview.ZoomOut", (_, _) => Zoom(0.8), 34));
        bar.Children.Add(FormButtons.Create("+", "Preview.ZoomIn", (_, _) => Zoom(1.25), 34));
        bar.Children.Add(_count);
        bar.Children.Add(FormButtons.Create(Texts.Get("Label.Fermer"), "Preview.Close", (_, _) => Window.GetWindow(this)?.Close()));
        var top = new Border { Background = Brushes.White, Padding = new Thickness(12, 8, 12, 8), Child = bar };
        DockPanel.SetDock(top, Dock.Top);
        AutomationProperties.SetAutomationId(_count, "Preview.Count");
        Content = new DockPanel
        {
            Background = Lists.RecordCell.Brush("#6B7078"),
            Children = { top, new ScrollViewer { Content = _pages, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto } },
        };
        Draw();
    }

    /// <summary>Shows a document and waits until the window is closed.</summary>
    internal static void Show(Window owner, PrintModel model) => ScreenCatalog.Show(new DocumentPreview(model), owner, 1000, 820);

    private RadioButton PaperChoice(PaperKind paper)
    {
        var button = new RadioButton
        {
            GroupName = "paper",
            IsChecked = paper == _paper,
            Content = new TextBlock { Text = paper == PaperKind.Ticket ? Texts.Get("Label.Ticket80Mm") : paper.ToString(), FontSize = 13 },
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(4, 0, 8, 0),
        };
        AutomationProperties.SetAutomationId(button, "Preview." + paper);
        button.Checked += (_, _) =>
        {
            _paper = paper;
            Draw();
        };
        return button;
    }

    private void Draw()
    {
        var pages = DocumentPages.Build(_model, _paper);
        _pages.Children.Clear();
        foreach (var page in pages)
        {
            _pages.Children.Add(new Border { Margin = new Thickness(16), BorderBrush = Brushes.Black, BorderThickness = new Thickness(1), Child = page });
        }

        _count.Text = Texts.Format("Label.P0PageS", pages.Count);
    }

    private void Zoom(double factor)
    {
        var scale = Math.Min(3, Math.Max(0.4, _zoom.ScaleX * factor));
        _zoom.ScaleX = scale;
        _zoom.ScaleY = scale;
    }

    /// <summary>A ticket goes to the printer of the settings at once; anything else, or a ticket without a chosen printer, asks which printer.</summary>
    private void Print()
    {
        if (_paper != PaperKind.Ticket || !DocumentPrinter.TryPrintTicket(_model, out var problem))
        {
            var dialog = new PrintDialog();
            problem = dialog.ShowDialog() == true ? DocumentPrinter.Send(_model, _paper, dialog.PrintQueue, dialog.PrintTicket) : null;
        }

        if (problem != null)
        {
            ScreenCatalog.Notify(Window.GetWindow(this), problem);
        }
    }

    private void SavePdf()
    {
        var name = Regex.Replace(_model.Title + " " + _model.Number, @"[\\/:*?""<>|]", "-").Trim();
        var dialog = new Microsoft.Win32.SaveFileDialog { Filter = "PDF (*.pdf)|*.pdf", FileName = name + ".pdf" };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true)
        {
            return;
        }

        ScreenFiles.Save(Window.GetWindow(this), dialog.FileName, stream => PdfFile.Write(stream, DocumentPages.Build(_model, _paper)));
    }
}
