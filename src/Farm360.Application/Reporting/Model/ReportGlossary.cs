using System;
using System.Collections.Generic;
using System.Linq;

namespace Farm360.Application.Reporting.Model;

/// <summary>
/// Plain explanations of the trade words a report heading may use (ADG, FCR, dry matter,
/// depreciation…), in both languages. A heading that contains one of them gets the explanation as
/// its tooltip on screen and as a footnote in the PDF, so a farmer never has to guess what it means.
/// </summary>
public static class ReportGlossary
{
    private sealed record Term(LocalizedText Explanation, string[] Matches);

    private static readonly Term[] Terms =
    [
        new(new("ADG (average daily gain): how many kg the animal puts on per day, on average.",
                "দৈনিক ওজন বৃদ্ধি (ADG): পশুটি গড়ে প্রতিদিন কত কেজি ওজন বাড়াচ্ছে।"),
            ["adg", "daily gain", "gain/day", "gain per day", "দৈনিক বৃদ্ধি", "দৈনিক ওজন বৃদ্ধি"]),
        new(new("FCR (feed conversion ratio): kg of feed eaten for each kg of weight gained — lower is better.",
                "খাদ্য রূপান্তর হার (FCR): প্রতি কেজি ওজন বাড়াতে কত কেজি খাদ্য লেগেছে — যত কম তত ভালো।"),
            ["fcr", "feed per kg gain", "প্রতি কেজি বৃদ্ধিতে খাদ্য (কেজি)"]),
        new(new("Cost per kg gained: what it cost to put one more kg of live weight on the animal.",
                "প্রতি কেজি বৃদ্ধির খরচ: পশুর এক কেজি জীবন্ত ওজন বাড়াতে কত টাকা খরচ হয়েছে।"),
            ["cost per kg gain", "per kg gained", "প্রতি কেজি বৃদ্ধির খরচ", "প্রতি কেজি বৃদ্ধিতে খাদ্য খরচ"]),
        new(new("DM (dry matter): the feed's weight with the water taken out — what actually nourishes the animal.",
                "শুষ্ক পদার্থ (DM): পানি বাদ দিয়ে খাদ্যের ওজন — যা আসলে পশুর পুষ্টি জোগায়।"),
            ["dry matter", "(dm", "dm ", "শুষ্ক পদার্থ"]),
        new(new("CP (crude protein): the protein in the feed, needed for growth and milk.",
                "অপরিশোধিত প্রোটিন (CP): খাদ্যের প্রোটিন, যা বৃদ্ধি ও দুধের জন্য দরকার।"),
            ["protein", "(cp", "প্রোটিন"]),
        new(new("Depreciation: the part of a shed's or machine's price counted as used up this period (wear and tear).",
                "অবচয়: শেড বা যন্ত্রের দামের যে অংশ এই সময়ে ব্যবহারে ক্ষয় হয়েছে বলে ধরা হয়।"),
            ["depreciation", "wear and tear", "অবচয়"]),
        new(new("Cost of sales (COGS): what the animals sold cost the farm — purchase plus the feed and care that raised them.",
                "বিক্রিত পণ্যের ব্যয় (COGS): বিক্রিত পশুর পেছনে খামারের খরচ — ক্রয়মূল্য এবং লালনপালনের খাদ্য ও যত্ন।"),
            ["cost of sales", "cogs", "বিক্রিত পণ্যের ব্যয়"]),
        new(new("Withdrawal period: days after a medicine during which the milk or meat must not be sold.",
                "প্রত্যাহারকাল: ওষুধ দেওয়ার পর যে কদিন দুধ বা মাংস বিক্রি করা যাবে না।"),
            ["withdrawal", "safe to sell", "প্রত্যাহার", "বিক্রি নিরাপদ"]),
        new(new("Margin: profit as a share of the sale price.",
                "মার্জিন: বিক্রয়মূল্যের কত অংশ লাভ।"),
            ["margin", "মার্জিন"]),
        new(new("Overhead: farm-wide costs (electricity, rent, repairs) shared among the animals by days on the farm.",
                "পরোক্ষ খরচ: পুরো খামারের খরচ (বিদ্যুৎ, ভাড়া, মেরামত), খামারে থাকার দিন অনুযায়ী পশুদের মধ্যে ভাগ করা।"),
            ["overhead", "পরোক্ষ"]),
        new(new("Head-day: one animal on the farm for one day; 10 animals for 3 days is 30 head-days.",
                "পশু-দিন: একটি পশু একদিন খামারে; ১০টি পশু ৩ দিন = ৩০ পশু-দিন।"),
            ["head-day", "per animal per day", "পশুপ্রতি দৈনিক"]),
        new(new("Book value: what an asset is worth in the accounts — its cost less wear and tear, not today's market price.",
                "খাতা মূল্য: হিসাবে সম্পদের মূল্য — ক্রয়মূল্য বাদ ক্ষয়, আজকের বাজারদর নয়।"),
            ["book value", "net book", "খাতা মূল্য"]),
        new(new("Balance: the money left in the account after each line (opening + in − out).",
                "জের: প্রতিটি লেনদেনের পর খাতায় থাকা টাকা (শুরুর জের + জমা − খরচ)।"),
            ["balance (bdt)", "জের (টাকা)"]),
    ];

    /// <summary>The explanation for the first known term in <paramref name="header"/>, or null.</summary>
    public static LocalizedText? HintFor(LocalizedText header)
    {
        ArgumentNullException.ThrowIfNull(header);
        var en = " " + header.En.ToLowerInvariant() + " ";
        var bn = header.Bn ?? string.Empty;
        foreach (var term in Terms)
        {
            foreach (var m in term.Matches)
            {
                if (en.Contains(m, StringComparison.Ordinal) || bn.Contains(m, StringComparison.Ordinal))
                {
                    return term.Explanation;
                }
            }
        }

        return null;
    }

    /// <summary>The distinct explanations for a set of columns, in the report's language (the PDF footnote).</summary>
    public static IReadOnlyList<string> FootnotesFor(IEnumerable<ReportColumn> columns, ReportLanguage language)
    {
        ArgumentNullException.ThrowIfNull(columns);
        return columns
            .Select(c => c.Hint?.For(language))
            .Where(h => !string.IsNullOrWhiteSpace(h))
            .Select(h => h!)
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }
}
