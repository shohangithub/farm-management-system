using System;
using System.Collections.Generic;
using Farm360.Application.Reporting.Model;

namespace Farm360.Application.Reporting.Abstractions;

/// <summary>
/// One headline card above a report's table ("Net profit 47,600 BDT"), declared next to the
/// columns and worked out from the same rows, so the card and the table can never disagree.
/// </summary>
public sealed class ReportKpi<TRow>
{
    private readonly Func<IReadOnlyList<TRow>, ReportContext, string?> _value;
    private readonly Func<IReadOnlyList<TRow>, string>? _tone;

    private ReportKpi(LocalizedText label, Func<IReadOnlyList<TRow>, ReportContext, string?> value, Func<IReadOnlyList<TRow>, string>? tone)
    {
        Label = label;
        _value = value;
        _tone = tone;
    }

    public LocalizedText Label { get; }

    /// <summary>The card, or null when the figure does not apply to these rows.</summary>
    public ReportSummaryFigure? Evaluate(IReadOnlyList<TRow> rows, ReportContext context)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(context);
        var value = _value(rows, context);
        return value is null ? null : new ReportSummaryFigure(Label.For(context.Language), value, _tone?.Invoke(rows) ?? ReportTone.Neutral);
    }

    /// <summary>A taka amount ("12,500 BDT"); <paramref name="toned"/> colours it green when positive and red when negative.</summary>
    public static ReportKpi<TRow> Money(string en, string bn, Func<IReadOnlyList<TRow>, decimal?> value, bool toned = false) =>
        new(new LocalizedText(en, bn),
            (rows, c) => value(rows) is { } v ? FormatMoney(v, c) : null,
            toned ? rows => Tone(value(rows)) : null);

    /// <summary>A whole count ("12").</summary>
    public static ReportKpi<TRow> Count(string en, string bn, Func<IReadOnlyList<TRow>, int>? value = null) =>
        new(new LocalizedText(en, bn),
            (rows, c) => ReportValueFormatter.Format(value?.Invoke(rows) ?? rows.Count, ReportColumnType.WholeNumber, 0, c.BengaliNumerals, c.Language),
            null);

    /// <summary>A quantity with its unit ("1,250.5 kg").</summary>
    public static ReportKpi<TRow> Number(string en, string bn, Func<IReadOnlyList<TRow>, decimal?> value, int decimals, string unitEn, string unitBn) =>
        new(new LocalizedText(en, bn),
            (rows, c) => value(rows) is { } v
                ? ReportValueFormatter.Format(Clean(v), ReportColumnType.Number, decimals, c.BengaliNumerals, c.Language)
                  + (c.Language == ReportLanguage.Bn ? unitBn : unitEn)
                : null,
            null);

    /// <summary>A ratio shown as a percentage ("12.5%").</summary>
    public static ReportKpi<TRow> Percent(string en, string bn, Func<IReadOnlyList<TRow>, decimal?> ratio, bool toned = false) =>
        new(new LocalizedText(en, bn),
            (rows, c) => ratio(rows) is { } v
                ? ReportValueFormatter.Format(Clean(v), ReportColumnType.Percent, 1, c.BengaliNumerals, c.Language) + "%"
                : null,
            toned ? rows => Tone(ratio(rows)) : null);

    /// <summary>A short piece of text ("B-04", "Sell now").</summary>
    public static ReportKpi<TRow> Text(string en, string bn, Func<IReadOnlyList<TRow>, ReportLanguage, string?> value, Func<IReadOnlyList<TRow>, string>? tone = null) =>
        new(new LocalizedText(en, bn), (rows, c) => value(rows, c.Language), tone);

    internal static string FormatMoney(decimal v, ReportContext c) =>
        ReportValueFormatter.Format(Clean(decimal.Round(v, 0, MidpointRounding.AwayFromZero)), ReportColumnType.Money, 0, c.BengaliNumerals, c.Language)
        + (c.Language == ReportLanguage.Bn ? " টাকা" : " BDT");

    private static string Tone(decimal? v) => v > 0m ? ReportTone.Good : v < 0m ? ReportTone.Bad : ReportTone.Neutral;

    /// <summary>Never print "-0".</summary>
    private static decimal Clean(decimal v) => v == 0m ? 0m : v;
}
