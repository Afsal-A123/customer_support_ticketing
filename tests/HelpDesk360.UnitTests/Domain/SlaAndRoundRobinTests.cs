using FluentAssertions;
using HelpDesk360.Domain.Services;

namespace HelpDesk360.UnitTests.Domain;

public sealed class SlaDeadlineCalculatorTests
{
    [Theory]
    [InlineData(15, 120, 5)]
    [InlineData(30, 240, 10)]
    [InlineData(120, 720, 30)]
    [InlineData(240, 1440, 60)]
    public void CalculateDeadlines_AndWarning_ShouldMatchPolicyMinutes(
        int firstResponseMinutes,
        int resolutionMinutes,
        int warningMinutes)
    {
        var createdAt = new DateTimeOffset(2026, 12, 5, 10, 0, 0, TimeSpan.Zero);

        var (responseDue, resolutionDue) = SlaDeadlineCalculator.CalculateDeadlines(
            createdAt,
            firstResponseMinutes,
            resolutionMinutes);
        var warningAt = SlaDeadlineCalculator.CalculateWarningAtUtc(resolutionDue, warningMinutes);

        responseDue.Should().Be(createdAt.AddMinutes(firstResponseMinutes));
        resolutionDue.Should().Be(createdAt.AddMinutes(resolutionMinutes));
        warningAt.Should().Be(resolutionDue.AddMinutes(-warningMinutes));
    }

    [Fact]
    public void RoundRobinSelector_ShouldRotateAcrossEligibleAgents_AndSkipAtCapacity()
    {
        var agent1 = Guid.NewGuid();
        var agent2 = Guid.NewGuid();
        var agent3 = Guid.NewGuid();

        var candidates = new List<RoundRobinSelector.Candidate>
        {
            new(agent1, 1, 5),
            new(agent2, 5, 5), // at capacity -> skipped
            new(agent3, 0, 5)
        };

        RoundRobinSelector.SelectNextAgent(candidates, null).Should().Be(agent1);
        RoundRobinSelector.SelectNextAgent(candidates, agent1).Should().Be(agent3);
        RoundRobinSelector.SelectNextAgent(candidates, agent3).Should().Be(agent1);
    }

    [Fact]
    public void RoundRobinSelector_ShouldReturnNull_WhenAllAgentsAtCapacity()
    {
        var candidates = new List<RoundRobinSelector.Candidate>
        {
            new(Guid.NewGuid(), 5, 5),
            new(Guid.NewGuid(), 10, 10)
        };

        RoundRobinSelector.SelectNextAgent(candidates, null).Should().BeNull();
    }
}
