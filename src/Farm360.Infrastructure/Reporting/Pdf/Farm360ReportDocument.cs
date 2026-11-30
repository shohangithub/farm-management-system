using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using Farm360.Application.Reporting.Model;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Farm360.Infrastructure.Reporting.Pdf;

/// <summary>
/// The Farm360 house report, rendered as a banded document: letterhead, parameter echo,
/// repeating column header, detail rows, group sub-totals, grand total, page footer.
/// </summary>
/// <remarks>
/// Every report in the pack is this one document filled from a different <see cref="ReportDataSet"/>.
/// Keeping the skeleton in a single class is what makes thirty reports look like one product
/// instead of thirty screens, and it means a change to the house style is one edit, not thirty.
/// Layout constants follow docs/32 §5.
/// </remarks>
internal sealed class Farm360ReportDocument : IDocument
{
    private const float BodyFontSize = 8f;
    private const float HeaderFontSize = 8f;
    private const float TitleFontSize = 12f;
    private const float FooterFontSize = 7f;
    private const float CellPadding = 2.5f;
    private const float RuleWidth = 0.5f;

    private static readonly Color HeaderFill = Colors.Grey.Lighten2;
    private static readonly Color GroupFill = Colors.Grey.Lighten3;
    private static readonly Color TotalFill = Colors.Grey.Lighten3;
    private static readonly Color Muted = Colors.Grey.Darken1;

    private static readonly LocalizedText[] SignatureRoles = [ReportStrings.PreparedBy, ReportStrings.CheckedBy, ReportStrings.ApprovedBy];

    private readonly ReportDataSet _data;

    public Farm360ReportDocument(ReportDataSet data)
    {
        _data = FitToPage(data);
    }

    /// <summary>
    /// The columns that fit across the page: every essential column, then the detail ("more")
    /// columns in order while there is room. Whatever is left out is in the Excel download, and the
    /// page says so — a printed sheet with columns squeezed to slivers helps nobody.
    /// </summary>
    internal static ReportDataSet FitToPage(ReportDataSet data)
    {
        const float minRelativeMm = 16f;
        const float serialMm = 10f;
        var pageWidth = data.Page.Orientation == ReportOrientation.Landscape ? 297f : 210f;
        var available = pageWidth - (2 * data.Page.MarginMm) - serialMm;
        static float Width(ReportColumn c, float min) => c.IsRelativeWidth ? min : c.Width;

        var keep = new List<int>();
        var used = 0f;
        for (var i = 0; i < data.Columns.Count; i++)
        {
            if (!data.Columns[i].Secondary)
            {
                keep.Add(i);
                used += Width(data.Columns[i], minRelativeMm);
            }
        }

        for (var i = 0; i < data.Columns.Count; i++)
        {
            var column = data.Columns[i];
            if (column.Secondary && used + Width(column, minRelativeMm) <= available)
            {
                keep.Add(i);
                used += Width(column, minRelativeMm);
            }
        }

        if (keep.Count == data.Columns.Count)
        {
            return data;
        }

        keep.Sort();
        IReadOnlyList<ReportCell> Pick(IReadOnlyList<ReportCell> cells) =>
            keep.Where(i => i < cells.Count).Select(i => cells[i]).ToList();

        var dropped = data.Columns.Count - keep.Count;
        var note = data.Language == ReportLanguage.Bn
            ? $"এই পাতায় জায়গা না থাকায় আরও {ReportValueFormatter.Format(dropped, ReportColumnType.WholeNumber, 0, data.BengaliNumerals, data.Language)}টি কলাম Excel ডাউনলোডে আছে।"
            : $"{dropped} more column(s) did not fit on this page; they are in the Excel download.";

        return data with
        {
            Columns = keep.Select(i => data.Columns[i]).ToList(),
            Rows = data.Rows.Select(r => r with { Cells = Pick(r.Cells) }).ToList(),
            Groups = data.Groups.Select(g => g with { Totals = Pick(g.Totals) }).ToList(),
            GrandTotals = data.GrandTotals.Count == 0 ? data.GrandTotals : Pick(data.GrandTotals),
            Notes = data.NotesOrEmpty.Append(note).ToList(),
            Glossary = ReportGlossary.FootnotesFor(keep.Select(i => data.Columns[i]), data.Language),
        };
    }

    public DocumentMetadata GetMetadata() => new()
    {
        Title = _data.Heading,
        Subject = _data.Meta.Subject ?? _data.Title,
        Author = _data.Meta.OrganizationName,
        Creator = "Farm360 AI",
    };

    public void Compose(IDocumentContainer container) =>
        container.Page(page =>
        {
            page.Size(_data.Page.Orientation == ReportOrientation.Landscape
                ? PageSizes.A4.Landscape()
                : PageSizes.A4);

            page.Margin(_data.Page.MarginMm, Unit.Millimetre);

            // Noto Sans Bengali covers Bengali and Latin. Anything it lacks is picked up by
            // QuestPDF's automatic font fallback, so no explicit fallback chain is needed.
            page.DefaultTextStyle(x => x
                .FontFamily(ReportFonts.Primary)
                .FontSize(BodyFontSize)
                .FontColor(Colors.Black));

            page.Header().Element(ComposeLetterhead);
            page.Content().PaddingVertical(4).Element(ComposeBody);
            page.Footer().Element(ComposeFooter);
        });

    // ── Letterhead ──────────────────────────────────────────────────────────
    // Repeats on every page: a page that escapes the stapler must still identify itself.

    private void ComposeLetterhead(IContainer container) =>
        LetterheadComposer.Compose(
            container,
            new LetterheadContent(_data.Meta.OrganizationName, _data.Meta.FarmName, _data.Meta.ContactLine, _data.Meta.Logo),
            col =>
            {
                // The plain question leads; the formal name sits under it.
                col.Item().PaddingTop(3).AlignCenter().Text(_data.Heading)
                    .FontSize(TitleFontSize).Bold();

                if (_data.SubHeading is { } formal)
                {
                    col.Item().AlignCenter().Text(formal).FontSize(HeaderFontSize).SemiBold();
                }

                if (!string.IsNullOrWhiteSpace(_data.Meta.Subject))
                {
                    col.Item().AlignCenter().Text(_data.Meta.Subject!).FontSize(HeaderFontSize).FontColor(Muted);
                }
            });

    private void ComposeBody(IContainer container) =>
        container.Column(col =>
        {
            // The headline cards come first: the answer before the evidence.
            if (_data.Summary is { } summary)
            {
                col.Item().ShowOnce().PaddingBottom(6).Element(c => ComposeSummary(c, summary));
            }

            // First page only — the reader has the parameters by the time page 2 arrives.
            if (_data.Meta.Parameters.Count > 0)
            {
                col.Item().ShowOnce().PaddingBottom(4).Element(ComposeParameterBox);
            }

            col.Item().Element(ComposeTable);

            if (_data.NotesOrEmpty.Count > 0)
            {
                col.Item().PaddingTop(8).Element(ComposeNotes);
            }

            if (_data.Glossary.Count > 0)
            {
                col.Item().PaddingTop(6).Element(ComposeGlossary);
            }

            if (_data.Page.ShowSignatureBlock)
            {
                col.Item().PaddingTop(14).Element(ComposeSignatures);
            }
        });

    // ── Parameter echo box ──────────────────────────────────────────────────
    // A printed page without its filters is unreadable evidence; this is what makes it evidence.

    private void ComposeParameterBox(IContainer container) =>
        container.Border(1).BorderColor(Colors.Black).Table(table =>
        {
            table.ColumnsDefinition(c =>
            {
                c.ConstantColumn(30, Unit.Millimetre);
                c.RelativeColumn();
                c.ConstantColumn(30, Unit.Millimetre);
                c.RelativeColumn();
            });

            var fields = new List<ReportMetaField>(_data.Meta.Parameters)
            {
                new(_data.Text(ReportStrings.GeneratedBy), _data.Meta.GeneratedByName),

                // Farm-local time with its zone, e.g. "16-Nov-2026 14:05 BST (UTC+6)".
                new(_data.Text(ReportStrings.GeneratedAt), _data.Meta.GeneratedAtDisplay),
            };

            foreach (var field in fields)
            {
                table.Cell().Background(HeaderFill).Border(RuleWidth).Padding(CellPadding)
                    .Text(field.Label).FontSize(HeaderFontSize).Bold();

                table.Cell().Border(RuleWidth).Padding(CellPadding)
                    .Text(field.Value).FontSize(HeaderFontSize);
            }

            // Keep the grid rectangular when the field count is odd.
            if (fields.Count % 2 != 0)
            {
                table.Cell().Border(RuleWidth).Padding(CellPadding).Text(string.Empty);
                table.Cell().Border(RuleWidth).Padding(CellPadding).Text(string.Empty);
            }
        });

    // ── Detail band ─────────────────────────────────────────────────────────

    private void ComposeTable(IContainer container)
    {
        if (_data.Rows.Count == 0)
        {
            container.PaddingVertical(20).AlignCenter()
                .Text(_data.EmptyText)
                .FontSize(10).FontColor(Muted);
            return;
        }

        container.Table(table =>
        {
            table.ColumnsDefinition(columns =>
            {
                // Serial column — readers of a printed register count lines.
                columns.ConstantColumn(10, Unit.Millimetre);

                foreach (var column in _data.Columns)
                {
                    if (column.IsRelativeWidth)
                    {
                        columns.RelativeColumn(column.Width);
                    }
                    else
                    {
                        columns.ConstantColumn(column.Width, Unit.Millimetre);
                    }
                }
            });

            table.Header(header =>
            {
                HeaderCell(header.Cell(), "#", ReportAlign.Center);

                foreach (var column in _data.Columns)
                {
                    HeaderCell(header.Cell(), column.Header.For(_data.Language), column.Align);
                }
            });

            ComposeRows(table);
        });
    }

    private void ComposeRows(TableDescriptor table)
    {
        var printedGroupTotals = new HashSet<string>(StringComparer.Ordinal);
        string? currentGroup = null;
        var serial = 0;

        var rowCount = _data.Rows.Count;
        var colCount = _data.Columns.Count;
        var spans = new int[rowCount][];
        for (var r = 0; r < rowCount; r++)
        {
            spans[r] = new int[colCount];
        }

        for (var c = 0; c < colCount; c++)
        {
            if (!_data.Columns[c].MergeRepeating)
            {
                for (var r = 0; r < rowCount; r++) spans[r][c] = 1;
                continue;
            }

            var start = 0;
            while (start < rowCount)
            {
                var currentVal = _data.Rows[start].Cells[c].F;
                var groupKey = _data.Rows[start].GroupKey;
                var end = start + 1;
                while (end < rowCount
                       && string.Equals(_data.Rows[end].GroupKey, groupKey, StringComparison.Ordinal)
                       && string.Equals(_data.Rows[end].Cells[c].F, currentVal, StringComparison.Ordinal))
                {
                    end++;
                }

                var span = end - start;
                spans[start][c] = span;
                for (var k = start + 1; k < end; k++) spans[k][c] = 0;
                start = end;
            }
        }

        for (var i = 0; i < _data.Rows.Count; i++)
        {
            var row = _data.Rows[i];

            if (row.GroupKey is not null && !string.Equals(row.GroupKey, currentGroup, StringComparison.Ordinal))
            {
                if (currentGroup is not null)
                {
                    EmitGroupTotals(table, currentGroup, printedGroupTotals);
                }

                currentGroup = row.GroupKey;
                EmitGroupHeader(table, row.GroupKey);
            }

            serial++;
            BodyCell(table.Cell(), _data.Count(serial), ReportAlign.Center);

            for (var c = 0; c < row.Cells.Count && c < _data.Columns.Count; c++)
            {
                if (spans[i][c] == 0)
                {
                    continue;
                }

                var cell = spans[i][c] > 1 ? table.Cell().RowSpan((uint)spans[i][c]) : table.Cell();
                BodyCell(cell, row.Cells[c].F, _data.Columns[c].Align);
            }
        }

        if (currentGroup is not null)
        {
            EmitGroupTotals(table, currentGroup, printedGroupTotals);
        }

        if (_data.HasGrandTotals)
        {
            EmitGrandTotals(table);
        }
    }

    private void EmitGroupHeader(TableDescriptor table, string groupKey)
    {
        var label = FindGroupLabel(groupKey);

        table.Cell().ColumnSpan((uint)(_data.Columns.Count + 1))
            .Background(GroupFill).Border(RuleWidth).Padding(CellPadding)
            .Text(label).FontSize(HeaderFontSize).Bold();
    }

    private void EmitGroupTotals(TableDescriptor table, string groupKey, HashSet<string> printed)
    {
        if (!printed.Add(groupKey))
        {
            // Defensive: a definition that does not order by its group key would otherwise
            // print the same sub-total several times, which reads as a data error.
            return;
        }

        foreach (var group in _data.Groups)
        {
            if (!string.Equals(group.GroupKey, groupKey, StringComparison.Ordinal))
            {
                continue;
            }

            // A group with nothing to total (a statement section, a status list) gets no empty band.
            if (group.Totals.All(t => t.V is null))
            {
                return;
            }

            TotalCell(table.Cell(), string.Empty, ReportAlign.Center, GroupFill);
            var label = $"{_data.Text(ReportStrings.SubTotal)} — {group.GroupLabel} ({_data.Count(group.RowCount)})";
            var labelPlaced = false;

            for (var c = 0; c < _data.Columns.Count; c++)
            {
                var value = c < group.Totals.Count ? group.Totals[c].F : string.Empty;

                if (!labelPlaced && string.IsNullOrEmpty(value))
                {
                    TotalCell(table.Cell(), label, ReportAlign.Left, GroupFill);
                    labelPlaced = true;
                    continue;
                }

                TotalCell(table.Cell(), value, _data.Columns[c].Align, GroupFill);
            }

            return;
        }
    }

    private void EmitGrandTotals(TableDescriptor table)
    {
        TotalCell(table.Cell(), string.Empty, ReportAlign.Center, TotalFill, topRule: true);
        var labelPlaced = false;

        for (var c = 0; c < _data.Columns.Count; c++)
        {
            var value = c < _data.GrandTotals.Count ? _data.GrandTotals[c].F : string.Empty;

            if (!labelPlaced && string.IsNullOrEmpty(value))
            {
                TotalCell(table.Cell(), $"{_data.GrandTotalCaption} ({_data.Count(_data.TotalRowCount)} {_data.Text(ReportStrings.Rows)})", ReportAlign.Left, TotalFill, topRule: true);
                labelPlaced = true;
                continue;
            }

            TotalCell(table.Cell(), value, _data.Columns[c].Align, TotalFill, topRule: true);
        }
    }

    private string FindGroupLabel(string groupKey)
    {
        foreach (var group in _data.Groups)
        {
            if (string.Equals(group.GroupKey, groupKey, StringComparison.Ordinal))
            {
                return group.GroupLabel;
            }
        }

        return groupKey;
    }

    // ── Cell primitives ─────────────────────────────────────────────────────

    private static void HeaderCell(IContainer cell, string text, ReportAlign align) =>
        Align(cell.Background(HeaderFill).Border(RuleWidth).Padding(CellPadding), align)
            .Text(text).FontSize(HeaderFontSize).Bold();

    // ShowEntire keeps a wrapping cell from being sliced by a page break, which would otherwise
    // strand the tail of one detail row at the top of the next page with every other column blank.
    private static void BodyCell(IContainer cell, string text, ReportAlign align) =>
        Align(cell.ShowEntire().Border(RuleWidth).Padding(CellPadding), align)
            .Text(text).FontSize(BodyFontSize);

    private static void TotalCell(IContainer cell, string text, ReportAlign align, Color fill, bool topRule = false)
    {
        var container = cell.Background(fill).Border(RuleWidth);

        if (topRule)
        {
            container = container.BorderTop(1.5f).BorderColor(Colors.Black);
        }

        Align(container.Padding(CellPadding), align).Text(text).FontSize(HeaderFontSize).Bold();
    }

    private static IContainer Align(IContainer container, ReportAlign align) => align switch
    {
        ReportAlign.Right => container.AlignRight(),
        ReportAlign.Center => container.AlignCenter(),
        _ => container.AlignLeft(),
    };

    // ── Summary box (headline figures + findings) ──────────────────────────

    private static Color ToneColor(string tone) => tone switch
    {
        ReportTone.Good => Colors.Green.Darken3,
        ReportTone.Bad => Colors.Red.Darken3,
        _ => Colors.Black,
    };

    private static void ComposeSummary(IContainer container, ReportSummary summary) =>
        container.Border(RuleWidth).BorderColor(Colors.Black).Column(col =>
        {
            col.Item().Background(HeaderFill).Padding(CellPadding).Text(summary.Title).Bold().FontSize(HeaderFontSize + 1);

            if (summary.Figures.Count > 0)
            {
                // The first few figures are the headline cards; any others follow in a smaller band.
                const int perRow = 5;
                var headline = summary.Figures.Take(perRow).ToArray();
                col.Item().Row(row =>
                {
                    foreach (var figure in headline)
                    {
                        row.RelativeItem().Border(RuleWidth).BorderColor(Colors.Grey.Lighten1).Padding(5).Column(cell =>
                        {
                            cell.Item().Text(figure.Label).FontSize(FooterFontSize).FontColor(Muted);
                            cell.Item().Text(figure.Value).Bold().FontSize(BodyFontSize + 4).FontColor(ToneColor(figure.Tone));
                        });
                    }
                });

                foreach (var chunk in summary.Figures.Skip(perRow).Chunk(perRow))
                {
                    col.Item().Row(row =>
                    {
                        foreach (var figure in chunk)
                        {
                            row.RelativeItem().Border(RuleWidth).BorderColor(Colors.Grey.Lighten2).Padding(3).Column(cell =>
                            {
                                cell.Item().Text(figure.Label).FontSize(FooterFontSize).FontColor(Muted);
                                cell.Item().Text(figure.Value).SemiBold().FontSize(BodyFontSize + 1).FontColor(ToneColor(figure.Tone));
                            });
                        }

                        for (var i = chunk.Length; i < perRow; i++)
                        {
                            row.RelativeItem();
                        }
                    });
                }
            }

            if (summary.Insights.Count > 0)
            {
                col.Item().PaddingHorizontal(5).PaddingTop(4).PaddingBottom(4).Column(list =>
                {
                    if (!string.IsNullOrWhiteSpace(summary.InsightsTitle))
                    {
                        list.Item().Text(summary.InsightsTitle!).Bold().FontSize(BodyFontSize);
                    }

                    foreach (var insight in summary.Insights)
                    {
                        list.Item().PaddingTop(1).Row(row =>
                        {
                            row.ConstantItem(8).Text("•");
                            row.RelativeItem().Text(insight).FontSize(BodyFontSize);
                        });
                    }
                });
            }
        });

    // ── How to read this report ─────────────────────────────────────────────

    private void ComposeNotes(IContainer container) =>
        container.Border(RuleWidth).BorderColor(Muted).Padding(5).Column(col =>
        {
            col.Item().Text(ReportStrings.HowToRead.For(_data.Language)).Bold().FontSize(FooterFontSize + 1);
            foreach (var note in _data.NotesOrEmpty)
            {
                col.Item().PaddingTop(1).Row(row =>
                {
                    row.ConstantItem(8).Text("•").FontSize(FooterFontSize + 0.5f);
                    row.RelativeItem().Text(note).FontSize(FooterFontSize + 0.5f);
                });
            }
        });

    // ── Words used (jargon explained) ───────────────────────────────────────

    private void ComposeGlossary(IContainer container) =>
        container.Column(col =>
        {
            col.Item().Text(ReportStrings.WordsUsed.For(_data.Language)).Bold().FontSize(FooterFontSize + 0.5f);
            foreach (var line in _data.Glossary)
            {
                col.Item().PaddingTop(1).Row(row =>
                {
                    row.ConstantItem(8).Text("*").FontSize(FooterFontSize);
                    row.RelativeItem().Text(line).FontSize(FooterFontSize).FontColor(Muted);
                });
            }
        });

    // ── Signatures ──────────────────────────────────────────────────────────
    // Financial and valuation documents only — a management report nobody signs
    // should not pretend to carry authority.

    private void ComposeSignatures(IContainer container) =>
        container.Row(row =>
        {
            foreach (var role in SignatureRoles)
            {
                row.RelativeItem().PaddingHorizontal(6).Column(col =>
                {
                    col.Item().PaddingTop(16).BorderTop(RuleWidth).BorderColor(Colors.Black);
                    col.Item().AlignCenter().Text(role.For(_data.Language)).FontSize(FooterFontSize);
                });
            }
        });

    // ── Page footer ─────────────────────────────────────────────────────────

    private void ComposeFooter(IContainer container) =>
        container.BorderTop(RuleWidth).BorderColor(Colors.Black).PaddingTop(2).Row(row =>
        {
            // The run id makes any loose printed page traceable back to its ReportRun audit row.
            row.RelativeItem().Text($"{_data.Meta.ReportKey} · run {ShortRunId(_data.Meta.RunId)}")
                .FontSize(FooterFontSize).FontColor(Muted);

            if (!_data.Page.ShowPageNumbers)
            {
                return;
            }

            row.RelativeItem().AlignRight().Text(text =>
            {
                text.DefaultTextStyle(s => s.FontSize(FooterFontSize).FontColor(Muted));
                text.Span(_data.Text(ReportStrings.Page) + " ");
                text.CurrentPageNumber();
                text.Span(" " + _data.Text(ReportStrings.Of) + " ");
                text.TotalPages();
            });
        });

    private static string ShortRunId(Guid runId) =>
        runId == Guid.Empty ? "preview" : runId.ToString("N", CultureInfo.InvariantCulture)[..8];
}
