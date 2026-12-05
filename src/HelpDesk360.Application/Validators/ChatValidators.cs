using FluentValidation;
using HelpDesk360.Contracts.Chat;

namespace HelpDesk360.Application.Validators;

public sealed class StartChatSessionRequestValidator : AbstractValidator<StartChatSessionRequest>
{
    public StartChatSessionRequestValidator()
    {
        RuleFor(x => x.Subject)
            .NotEmpty()
            .MinimumLength(3)
            .MaximumLength(200);
    }
}

public sealed class SendChatMessageRequestValidator : AbstractValidator<SendChatMessageRequest>
{
    public SendChatMessageRequestValidator()
    {
        RuleFor(x => x.Message)
            .NotEmpty()
            .MinimumLength(1)
            .MaximumLength(4000);
    }
}

public sealed class ConvertChatToTicketRequestValidator : AbstractValidator<ConvertChatToTicketRequest>
{
    public ConvertChatToTicketRequestValidator()
    {
        RuleFor(x => x.PriorityId).NotEmpty();
        RuleFor(x => x.Category).NotEmpty().MinimumLength(2).MaximumLength(80);
        RuleFor(x => x.Subject).MaximumLength(200).When(x => !string.IsNullOrWhiteSpace(x.Subject));
    }
}

public sealed class AssociateChatTicketRequestValidator : AbstractValidator<AssociateChatTicketRequest>
{
    public AssociateChatTicketRequestValidator()
    {
        RuleFor(x => x.TicketId).NotEmpty();
    }
}
