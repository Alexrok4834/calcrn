using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using CalcRN.Core;

namespace CalcRN.App;

internal sealed class PrintReport : DocumentPaginator
{
    private const double Margin = 28;
    private static readonly double[] Widths = [3.2, 1.3, 0.9, 1.2, 1.4];
    private readonly DocumentPaginator body;
    private readonly Grid header = new();
    private readonly Size pageSize;

    public PrintReport(CalculationReport report, Size size)
    {
        pageSize = size;
        double width = size.Width - 2 * Margin;
        if (width < 250 || size.Height < 250) throw new ArgumentException("Printable area is too small.");
        for (int i = 0; i < Widths.Length; i++)
        {
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Widths[i], GridUnitType.Star) });
            var label = new TextBlock { Text = ReportLayout.Headers[i], TextWrapping = TextWrapping.Wrap,
                Padding = new Thickness(4), FontSize = 11, FontWeight = FontWeights.Bold };
            Grid.SetColumn(label, i);
            header.Children.Add(label);
        }
        header.Measure(new Size(width, double.PositiveInfinity));
        header.Arrange(new Rect(0, 0, width, header.DesiredSize.Height));
        header.UpdateLayout();

        var doc = new FlowDocument { FontFamily = new FontFamily("Segoe UI"), FontSize = 11,
            PagePadding = new Thickness(0), ColumnWidth = double.PositiveInfinity,
            PageWidth = width, PageHeight = size.Height - 2 * Margin - header.ActualHeight };
        var table = new Table { CellSpacing = 0 };
        foreach (double weight in Widths)
            table.Columns.Add(new TableColumn { Width = new GridLength(weight, GridUnitType.Star) });
        var group = new TableRowGroup();
        table.RowGroups.Add(group);
        foreach (var row in report.Rows)
        {
            var line = new TableRow();
            foreach (var text in new[] { row.Item.DisplayName, row.Item.Unit!,
                row.Quantity.ToString(CultureInfo.InvariantCulture), row.Rate.FormatHours(), row.Workload.FormatHours() })
                line.Cells.Add(new TableCell(new Paragraph(new Run(text)) { Margin = new Thickness(0) })
                    { Padding = new Thickness(4), BorderBrush = Brushes.LightGray, BorderThickness = new Thickness(0, 0, 0, 1) });
            group.Rows.Add(line);
        }
        if (report.Rows.Length > 0) doc.Blocks.Add(table);
        doc.Blocks.Add(new Paragraph(new Bold(new Run($"{ReportLayout.TotalLabel}: {report.Total.FormatHours()}"))));
        doc.Blocks.Add(new Paragraph(new Run(ReportLayout.SourceLine(report))));
        foreach (var note in ReportLayout.Notes(report))
            doc.Blocks.Add(new Paragraph(new Run(note)) { Margin = new Thickness(0, 3, 0, 0) });
        body = ((IDocumentPaginatorSource)doc).DocumentPaginator;
        body.PageSize = new Size(doc.PageWidth, doc.PageHeight);
        body.ComputePageCount();
    }

    public override DocumentPage GetPage(int pageNumber)
    {
        if (pageNumber < 0 || pageNumber >= PageCount) return DocumentPage.Missing;
        var page = body.GetPage(pageNumber);
        var composite = new ContainerVisual();
        var heading = new DrawingVisual();
        using (var draw = heading.RenderOpen())
            draw.DrawRectangle(new VisualBrush(header) { Stretch = Stretch.Fill, ViewboxUnits = BrushMappingMode.Absolute,
                    Viewbox = new Rect(header.RenderSize) }, null, new Rect(Margin, Margin, header.ActualWidth, header.ActualHeight));
        composite.Children.Add(heading);
        var content = new ContainerVisual { Offset = new Vector(Margin, Margin + header.ActualHeight) };
        // Draw the formatted page at its original scale, preserving its whitespace.
        var drawing = new DrawingVisual();
        using (var draw = drawing.RenderOpen())
            draw.DrawRectangle(new VisualBrush(page.Visual) { ViewboxUnits = BrushMappingMode.Absolute,
                Viewbox = new Rect(page.Size), Stretch = Stretch.Fill }, null, new Rect(page.Size));
        content.Children.Add(drawing);
        composite.Children.Add(content);
        return new DocumentPage(composite, pageSize, new Rect(pageSize), new Rect(pageSize));
    }

    public override bool IsPageCountValid => body.IsPageCountValid;
    public override int PageCount => body.PageCount;
    public override Size PageSize { get => pageSize; set { } }
    public override IDocumentPaginatorSource Source => body.Source;
}
