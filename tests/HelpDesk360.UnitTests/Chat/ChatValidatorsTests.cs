using FluentAssertions;
using HelpDesk360.Application.Validators;
using HelpDesk360.Contracts.Chat;

namespace HelpDesk360.UnitTests.Chat;

public sealed class ChatValidatorsTests
{
    private readonly StartChatSessionRequestValidator _startValidator = new();
    private readonly SendChatMessageRequestValidator _messageValidator = new();
    private readonly ConvertChatToTicketRequestValidator _convertValidator = new();

    [Fact]
    public void StartValidator_ShouldFail_WhenSubjectTooShort()
    {
        var result = _startValidator.Validate(new StartChatSessionRequest("Hi"));
        result.IsValid.Should().BeFalse();
    }

    [Fact]
    public void SendMessageValidator_ShouldFail_WhenMessageEmpty()
    {
        var result = _messageValidator.Validate(new SendChatMessageRequest("   "));
        result.IsValid.Should().BeFalse();
    }

    [Fact]
    public void ConvertValidator_ShouldPass_WhenValid()
    {
        var result = _convertValidator.Validate(
            new ConvertChatToTicketRequest(Guid.NewGuid(), "Billing & Payments"));
        result.IsValid.Should().BeTrue();
    }
}
