using FluentAssertions;
using HelpDesk360.Application.Abstractions;
using HelpDesk360.Application.Exceptions;
using HelpDesk360.Application.Features.Tickets;
using HelpDesk360.Application.Validators;
using HelpDesk360.Contracts.Common;
using HelpDesk360.Contracts.Tickets;
using NSubstitute;

namespace HelpDesk360.UnitTests.Tickets;

public sealed class TicketServiceTests
{
    private readonly ITicketWorkflowStore _store = Substitute.For<ITicketWorkflowStore>();
    private readonly TicketService _sut;

    public TicketServiceTests()
    {
        _sut = new TicketService(
            new CreateTicketRequestValidator(),
            new AssignTicketRequestValidator(),
            _store);
    }

    [Fact]
    public async Task CreateTicketAsync_ShouldThrowValidationException_WhenPayloadInvalid()
    {
        var request = new CreateTicketRequest("Hi", "short", "A", Guid.Empty, "SMS");

        var act = () => _sut.CreateTicketAsync(Guid.NewGuid(), request, CancellationToken.None);

        await act.Should().ThrowAsync<ValidationAppException>();
        await _store.DidNotReceiveWithAnyArgs().CreateTicketAsync(default, default!, default);
    }

    [Fact]
    public async Task GetTicketByIdAsync_ShouldForbidOtherCustomer()
    {
        var ownerUserId = Guid.NewGuid();
        var otherCustomerUserId = Guid.NewGuid();
        var ticketId = Guid.NewGuid();

        var detail = CreateDetail(ticketId);
        var authContext = new TicketAuthorizationContext(detail, ownerUserId, null, null, null);
        _store.GetTicketWithAuthContextAsync(ticketId, otherCustomerUserId, Arg.Any<CancellationToken>())
            .Returns((authContext, (Guid?)null, false));

        var act = () => _sut.GetTicketByIdAsync(
            otherCustomerUserId,
            [RoleNames.Customer],
            ticketId,
            CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenAppException>();
    }

    [Fact]
    public async Task GetTicketByIdAsync_ShouldAllowOwningCustomer()
    {
        var ownerUserId = Guid.NewGuid();
        var ticketId = Guid.NewGuid();
        var detail = CreateDetail(ticketId);
        var authContext = new TicketAuthorizationContext(detail, ownerUserId, null, null, null);

        _store.GetTicketWithAuthContextAsync(ticketId, ownerUserId, Arg.Any<CancellationToken>())
            .Returns((authContext, (Guid?)null, false));

        var result = await _sut.GetTicketByIdAsync(
            ownerUserId,
            [RoleNames.Customer],
            ticketId,
            CancellationToken.None);

        result.Should().BeSameAs(detail);
    }

    private static TicketDetailDto CreateDetail(Guid ticketId) =>
        new(
            ticketId,
            "HD-2026-00001",
            "Payment failed",
            "Payment deducted from card but order failed.",
            "Billing & Payments",
            "Open",
            "Web",
            Guid.NewGuid(),
            "Critical",
            Guid.NewGuid(),
            "Alex",
            null,
            null,
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow,
            null,
            null,
            [],
            []);
}
