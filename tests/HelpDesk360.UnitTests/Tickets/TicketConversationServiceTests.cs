using System.Text;
using FluentAssertions;
using HelpDesk360.Application.Abstractions;
using HelpDesk360.Application.Exceptions;
using HelpDesk360.Application.Features.Tickets;
using HelpDesk360.Application.Validators;
using HelpDesk360.Contracts.Common;
using HelpDesk360.Contracts.Tickets;
using NSubstitute;

namespace HelpDesk360.UnitTests.Tickets;

public sealed class TicketConversationServiceTests
{
    private readonly ITicketConversationStore _store = Substitute.For<ITicketConversationStore>();
    private readonly TicketConversationService _sut;

    public TicketConversationServiceTests()
    {
        _sut = new TicketConversationService(
            new AddReplyRequestValidator(),
            new UpdateTicketStatusRequestValidator(),
            new ReopenTicketRequestValidator(),
            _store);
    }

    [Fact]
    public async Task AddInternalNoteAsync_ShouldForbidCustomer()
    {
        var act = () => _sut.AddInternalNoteAsync(
            Guid.NewGuid(),
            [RoleNames.Customer],
            Guid.NewGuid(),
            new AddReplyRequest("Trying to post internal note"),
            CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenAppException>();
    }

    [Theory]
    [InlineData("malware.exe", "application/octet-stream", 128)]
    [InlineData("script.js", "text/javascript", 128)]
    [InlineData("notes.txt", "application/pdf", 128)]
    [InlineData("empty.txt", "text/plain", 0)]
    [InlineData("huge.pdf", "application/pdf", 6 * 1024 * 1024)]
    public async Task AddAttachmentAsync_ShouldRejectInvalidFiles(
        string fileName,
        string contentType,
        long sizeBytes)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("test"));
        var input = new AttachmentUploadInput(fileName, contentType, sizeBytes, stream);

        var act = () => _sut.AddAttachmentAsync(
            Guid.NewGuid(),
            [RoleNames.Customer],
            Guid.NewGuid(),
            null,
            input,
            CancellationToken.None);

        await act.Should().ThrowAsync<ValidationAppException>();
        await _store.DidNotReceiveWithAnyArgs().AddAttachmentAsync(default, default!, default, default, default!, default);
    }
}
