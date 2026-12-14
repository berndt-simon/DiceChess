using DiceChess.Core;
using Xunit;

namespace DiceChess.Core.Tests;

public sealed class RulePresetTests
{
    [Theory]
    [InlineData(StuckChipRule.Destroy, "Classic")]
    [InlineData(StuckChipRule.ForfeitTurn, "Forfeit")]
    [InlineData(StuckChipRule.Reroll, "Reroll")]
    public void Every_stuck_rule_has_a_preset_found_again_by_its_name(StuckChipRule rule, string name)
    {
        var preset = RuleSet.For(rule);

        Assert.Equal(name, preset.Name);
        Assert.Equal(rule, preset.StuckRule);
        Assert.Same(preset, RuleSet.Named(name.ToLowerInvariant()));
    }

    [Fact]
    public void An_unknown_name_has_no_preset() => Assert.Null(RuleSet.Named("Atomic"));
}
