using YSHeng.Api.Domain;
using YSHeng.Api.Features;
using Xunit;

namespace YSHeng.Api.Tests;

public sealed class BrokerCommissionRulesTests
{
    [Theory]
    [InlineData(BrokerGrade.Senior, 50_000, 52_000, 1_000, 1_000, 2_000)]
    [InlineData(BrokerGrade.Senior, 40_000, 41_000, 800, 500, 1_300)]
    [InlineData(BrokerGrade.Senior, 30_000, 31_000, 600, 500, 1_100)]
    [InlineData(BrokerGrade.Senior, 29_999, 30_999, 400, 500, 900)]
    [InlineData(BrokerGrade.Senior, 29_999.99, 29_999.99, 400, 0, 400)]
    [InlineData(BrokerGrade.Senior, 39_999.99, 39_999.99, 600, 0, 600)]
    [InlineData(BrokerGrade.Senior, 49_999.99, 49_999.99, 800, 0, 800)]
    [InlineData(BrokerGrade.Junior, 40_000, 41_000, 600, 500, 1_100)]
    [InlineData(BrokerGrade.Junior, 30_000, 31_000, 500, 500, 1_000)]
    [InlineData(BrokerGrade.Junior, 29_999, 30_999, 400, 500, 900)]
    [InlineData(BrokerGrade.Junior, 29_999.99, 29_999.99, 400, 0, 400)]
    [InlineData(BrokerGrade.Junior, 39_999.99, 39_999.99, 500, 0, 500)]
    [InlineData(BrokerGrade.SuperJunior, 50_000, 51_000, 400, 300, 700)]
    [InlineData(BrokerGrade.Senior, 50_001, 50_002.01, 1_000, 0.51, 1_000.51)]
    public void CalculatesPerCarBaseAndPositiveMarkup(BrokerGrade grade, decimal bossPrice, decimal actualPrice, decimal baseCommission, decimal markupCommission, decimal total)
    {
        var estimate = BrokerCommissionRules.Calculate(grade, bossPrice, actualPrice);

        Assert.Equal(grade, estimate.Grade);
        Assert.Equal(actualPrice - bossPrice, estimate.MarkupAmount);
        Assert.Equal(baseCommission, estimate.BaseCommission);
        Assert.Equal(markupCommission, estimate.MarkupCommission);
        Assert.Equal(total, estimate.Total);
    }

    [Fact]
    public void UnknownGradeAndMissingPricesDoNotSuggestZeroPayout()
    {
        var unknown = BrokerCommissionRules.Calculate(null, 50_000m, 52_000m);
        var missingActual = BrokerCommissionRules.Calculate(BrokerGrade.Senior, 50_001m, null);
        var missingBoss = BrokerCommissionRules.Calculate(BrokerGrade.Senior, null, 52_000m);
        var zeroBoss = BrokerCommissionRules.Calculate(BrokerGrade.Senior, 0m, 52_000m);
        var zeroActual = BrokerCommissionRules.Calculate(BrokerGrade.Senior, 50_000m, 0m);
        var noMarkup = BrokerCommissionRules.Calculate(BrokerGrade.Junior, 50_000m, 49_000m);

        Assert.Equal(2_000m, unknown.MarkupAmount);
        Assert.Null(unknown.BaseCommission);
        Assert.Null(unknown.MarkupCommission);
        Assert.Null(unknown.Total);
        Assert.Equal(1_000m, missingActual.BaseCommission);
        Assert.Null(missingActual.MarkupAmount);
        Assert.Null(missingActual.MarkupCommission);
        Assert.Null(missingActual.Total);
        Assert.Null(missingBoss.MarkupAmount);
        Assert.Null(missingBoss.BaseCommission);
        Assert.Null(missingBoss.Total);
        Assert.Null(zeroBoss.MarkupAmount);
        Assert.Null(zeroBoss.BaseCommission);
        Assert.Null(zeroBoss.Total);
        Assert.Null(zeroActual.MarkupAmount);
        Assert.Null(zeroActual.MarkupCommission);
        Assert.Null(zeroActual.Total);
        Assert.Equal(0m, noMarkup.MarkupAmount);
        Assert.Equal(0m, noMarkup.MarkupCommission);
        Assert.Equal(600m, noMarkup.Total);
    }
}
