using System;
using System.Collections.Generic;
using System.Linq;
using Farm360.Application.Reporting.Abstractions;
using Farm360.Application.Reporting.Model;
using Farm360.Application.Reporting.Registry;
using Farm360.Application.Reporting.Services;
using FluentAssertions;
using Xunit;

namespace Farm360.Application.UnitTests.Reporting;

/// <summary>Retired report codes (saved runs, bookmarks, links on older pages) still open the right report.</summary>
public class ReportAliasTests
{
    public static TheoryData<string, string> OldCodes() => new()
    {
        { "livestock.animal-summary", "livestock.animal-report" },
        { "finance.animal-cost-ledger", "livestock.animal-report" },
        { "finance.animal-daily-cost", "livestock.animal-report" },
        { "livestock.animal-health", "livestock.animal-report" },
        { "finance.animal-life-history", "livestock.animal-report" },
        { "livestock.herd-summary", "livestock.sell-or-keep" },
        { "livestock.herd-performance", "livestock.sell-or-keep" },
        { "finance.animal-daily-cost-all", "livestock.sell-or-keep" },
        { "feeding.animal-consumption", "livestock.sell-or-keep" },
        { "feeding.animal-feeding", "feeding.feeding-record" },
        { "feeding.daily-workflow", "feeding.feeding-record" },
        { "finance.income-statement", "finance.profit-loss" },
        { "finance.monthly-pnl", "finance.profit-loss" },
        { "finance.income-expense", "finance.cash-book" },
        { "finance.money-account-cash-book", "finance.cash-book" },
        { "inventory.daily-consumption", "inventory.stock-usage" },
        { "inventory.item-consumption", "inventory.stock-usage" },
        { "finance.sales-register", "finance.sales-profit" },
        { "finance.sold-animals-profit", "finance.sales-profit" },
        { "finance.batch-pnl", "livestock.batch-report" },
        { "livestock.batch-performance", "livestock.batch-report" },
    };

    [Theory]
    [MemberData(nameof(OldCodes))]
    public void Every_retired_code_opens_its_replacement(string oldKey, string newKey)
    {
        ReportAliases.Find(oldKey)!.NewKey.Should().Be(newKey);
        ReportAliases.Rewrite(new ReportRequest(oldKey, new Dictionary<string, string?>())).Key.Should().Be(newKey);
    }

    [Fact]
    public void A_current_code_passes_through_untouched()
    {
        var request = new ReportRequest("finance.profit-loss", new Dictionary<string, string?> { ["monthly"] = "true" });

        ReportAliases.Rewrite(request).Should().BeSameAs(request);
    }

    [Fact]
    public void The_monthly_statement_becomes_profit_and_loss_month_by_month_for_that_month()
    {
        var rewritten = ReportAliases.Rewrite(new ReportRequest("finance.monthly-pnl",
            new Dictionary<string, string?> { ["farmId"] = "f", ["year"] = "2026", ["month"] = "2" }));

        rewritten.Key.Should().Be("finance.profit-loss");
        rewritten.Parameters["monthly"].Should().Be("true");
        rewritten.Parameters["period"].Should().Be("2026-02-01..2026-02-28");
        rewritten.Parameters["farmId"].Should().Be("f", "the caller's own parameters are kept");
    }

    [Fact]
    public void The_old_statement_dates_become_one_period()
    {
        var rewritten = ReportAliases.Rewrite(new ReportRequest("finance.income-statement",
            new Dictionary<string, string?> { ["fromDate"] = "2025-07-01", ["toDate"] = "2026-06-30" }));

        rewritten.Parameters["period"].Should().Be("2025-07-01..2026-06-30");
        rewritten.Parameters["monthly"].Should().Be("false");
    }

    [Fact]
    public void The_cost_ranking_opens_sell_or_keep_sorted_by_cost_per_kg_unless_the_caller_chose_a_sort()
    {
        ReportAliases.Rewrite(new ReportRequest("livestock.herd-performance", new Dictionary<string, string?>()))
            .Parameters["sortBy"].Should().Be("cost-per-kg");
        ReportAliases.Rewrite(new ReportRequest("livestock.herd-performance", new Dictionary<string, string?> { ["sortBy"] = "adg" }))
            .Parameters["sortBy"].Should().Be("adg");
    }

    [Fact]
    public void The_registry_resolves_an_old_code_and_lists_it_on_the_new_report()
    {
        var registry = new ReportRegistry([new StockTestReport([]), new AliasTargetTestReport()]);

        registry.Canonical("finance.batch-pnl").Should().Be("livestock.batch-report");
        registry.TryGet("finance.batch-pnl", out var definition).Should().BeTrue();
        definition.Key.Should().Be("livestock.batch-report");
        registry.Describe("livestock.batch-report").Aliases.Select(a => a.Key)
            .Should().BeEquivalentTo(["finance.batch-pnl", "livestock.batch-performance"]);
    }

    [Fact]
    public void Catalogue_groups_follow_the_shelves()
    {
        var registry = new ReportRegistry([new StockTestReport([]), new AliasTargetTestReport()]);

        registry.All.Select(d => d.Shelf).Should().BeInAscendingOrder();
        registry.Describe("livestock.batch-report").Question.En.Should().Be("Is it a batch?");
    }

    private sealed class AliasTargetTestReport : ReportDefinition<StockRow>
    {
        public override string Key => "livestock.batch-report";

        public override LocalizedText Title => new("Batch", "ব্যাচ");

        public override LocalizedText Question => new("Is it a batch?", "ব্যাচ কি?");

        public override ReportCategory Category => ReportCategory.Livestock;

        public override ReportShelf Shelf => ReportShelf.Money;

        public override IReadOnlyList<ReportColumn<StockRow>> Columns =>
            [ReportColumn<StockRow>.Text("tag", "Tag", r => r.Tag)];

        protected override System.Threading.Tasks.Task<IReadOnlyList<StockRow>> FetchAsync(ReportContext context, System.Threading.CancellationToken cancellationToken) =>
            System.Threading.Tasks.Task.FromResult<IReadOnlyList<StockRow>>([]);
    }
}

public class ReportPresentationTests
{
    [Theory]
    [InlineData("Daily gain, ADG (kg)", "ADG")]
    [InlineData("Feed per kg gain, FCR (kg)", "FCR")]
    [InlineData("Dry matter, DM (kg)", "DM")]
    [InlineData("Wear and tear of sheds & equipment (depreciation)", "Depreciation")]
    public void Jargon_in_a_heading_gets_a_plain_explanation(string header, string term)
    {
        var hint = ReportGlossary.HintFor(new LocalizedText(header, header));

        hint.Should().NotBeNull();
        hint!.En.Should().Contain(term);
        hint.Bn.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public void A_plain_heading_needs_no_explanation()
    {
        ReportGlossary.HintFor(new LocalizedText("Date", "তারিখ")).Should().BeNull();
    }

    [Theory]
    [InlineData(1234567.5, "12,34,567.50")]
    [InlineData(123456, "1,23,456.00")]
    [InlineData(999, "999.00")]
    [InlineData(-4500000, "-45,00,000.00")]
    public void Bangla_reports_group_figures_in_lakhs(decimal value, string expected)
    {
        ReportValueFormatter.Format(value, ReportColumnType.Money, 2, false, ReportLanguage.Bn).Should().Be(expected);
    }

    [Fact]
    public void English_reports_keep_thousands_grouping()
    {
        ReportValueFormatter.Format(1234567.5m, ReportColumnType.Money, 2, false, ReportLanguage.En).Should().Be("1,234,567.50");
    }

    [Fact]
    public async System.Threading.Tasks.Task Every_run_carries_its_question_and_headline_cards()
    {
        var data = await ReportingTestKit.RunAsync(new KpiTestReport(), ReportingTestKit.Context(language: ReportLanguage.Bn));

        data.Question.Should().Be("কত মজুদ?");
        data.Heading.Should().Be("কত মজুদ?");
        data.SubHeading.Should().Be("মজুদ");
        data.Summary!.Figures.Select(f => f.Label).Should().Equal("মোট মূল্য", "সারি");
        data.Summary.Figures[0].Value.Should().Be("500 টাকা");
        data.Columns.Single(c => c.Field == "rate").Secondary.Should().BeTrue();
    }

    private sealed class KpiTestReport : ReportDefinition<StockRow>
    {
        public override string Key => "test.kpi";

        public override LocalizedText Title => new("Stock", "মজুদ");

        public override LocalizedText Question => new("How much stock?", "কত মজুদ?");

        public override ReportCategory Category => ReportCategory.Inventory;

        public override IReadOnlyList<ReportColumn<StockRow>> Columns =>
        [
            ReportColumn<StockRow>.Text("tag", "Tag", r => r.Tag),
            ReportColumn<StockRow>.Money("rate", "Rate", r => r.Rate).More(),
            ReportColumn<StockRow>.Money("value", "Value", r => r.Value, aggregate: ReportAggregate.Sum),
        ];

        protected override IReadOnlyList<ReportKpi<StockRow>> Kpis =>
        [
            ReportKpi<StockRow>.Money("Total value", "মোট মূল্য", rows => rows.Sum(r => r.Value)),
            ReportKpi<StockRow>.Count("Rows", "সারি"),
        ];

        protected override System.Threading.Tasks.Task<IReadOnlyList<StockRow>> FetchAsync(ReportContext context, System.Threading.CancellationToken cancellationToken) =>
            System.Threading.Tasks.Task.FromResult<IReadOnlyList<StockRow>>([new("A", "B-1", "kg", 10m, 50m, 500m, 0.1m)]);
    }
}
