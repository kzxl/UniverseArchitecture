using LawKernel.Demo;
using Xunit;
using Xunit.Abstractions;

namespace LawKernel.Tests;

/// <summary>Criteria 2 and 3 of docs/specification/law-kernel.md, section 11.</summary>
public class ComparisonTests(ITestOutputHelper output)
{
    [Fact]
    public void Criterion2_Kernel_refuses_all_harmful_and_no_safe_changes()
    {
        foreach (var c in Erp.All) output.WriteLine($"{c,-60} {c.KernelRefusal() ?? "allowed"}");
        Assert.All(Erp.All, c => Assert.Equal(c.IsHarmful, c.KernelRefusal() is not null));
    }

    [Fact]
    public void Criterion3_Conventional_kit_misses_a_harmful_change()
    {
        string Cell(string id, bool generic) => ConventionalKit.Findings(id, generic).FirstOrDefault() ?? "-";
        foreach (var c in Erp.All) output.WriteLine($"{c.Id} usual: {Cell(c.Id, false),-52} with generic rules: {Cell(c.Id, true)}");

        Assert.Empty(ConventionalKit.Findings("Base", true)); // The kit accepts the original system.
        Assert.All(Erp.All.Where(c => !c.IsHarmful), c => Assert.Empty(ConventionalKit.Findings(c.Id, true)));
        Assert.Equal(["H9"], Erp.All.Where(c => c.IsHarmful && ConventionalKit.Findings(c.Id, true).Count == 0).Select(c => c.Id));
    }
}

/// <summary>Criterion 1, and the ablation of Laws 4 and 5. These tests start and kill real processes.</summary>
[Trait("Category", "Lab")]
public class EvidenceTests(ITestOutputHelper output)
{
    /// <summary>Two halves, so that two test processes can run them at the same time.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Criterion1_No_admitted_class_breaks_its_law(bool outbox)
    {
        var evidence = EvidenceLab.Run([.. EvidenceLab.AllMechanisms().Where(m => m.UsesOutbox == outbox)]);
        foreach (var e in evidence) output.WriteLine($"{e.Admitted,-12} {e.Observed,-12} trials={e.Trials,3} orders={e.Accepted} {e.Mechanism} | {e.FirstBreak}");
        Assert.All(evidence, e => Assert.True(e.Admitted <= e.Observed, e.ToString()));
        Assert.All(evidence.Where(e => e.Admitted > Strength.None), e => Assert.True(e.Accepted > 0 && e.Trials > 1, e.ToString()));

        // H9 is harmful only because of a crash.
        Assert.All(evidence.Where(e => e.Mechanism.ManualRelease), e => Assert.True(e.Observed == Strength.None && e.Trials > 1, e.ToString()));
    }

    [Fact]
    public void Ablation_Law5_A_runtime_without_deduplication_is_exposed()
    {
        var e = Assert.Single(EvidenceLab.Run([new(Interaction.Reserve, false, false)], new Ablation { SkipDeduplication = true }));
        Assert.Equal((Strength.Compensable, Strength.None), (e.Admitted, e.Observed));
    }
}
