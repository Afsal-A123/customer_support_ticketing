using FluentValidation;
using HelpDesk360.Contracts.Tickets;
using HelpDesk360.Domain.Enums;

namespace HelpDesk360.Application.Validators;

public sealed class CreateTicketRequestValidator : AbstractValidator<CreateTicketRequest>
{
    public CreateTicketRequestValidator()
    {
        RuleFor(x => x.Subject)
            .NotEmpty()
            .MinimumLength(3)
            .MaximumLength(200);

        RuleFor(x => x.Description)
            .NotEmpty()
            .MinimumLength(10)
            .MaximumLength(8000);

        RuleFor(x => x.Category)
            .NotEmpty()
            .MinimumLength(2)
            .MaximumLength(80);

        RuleFor(x => x.PriorityId)
            .NotEmpty();

        RuleFor(x => x.Channel)
            .NotEmpty()
            .Must(c => Enum.TryParse<TicketChannel>(c, ignoreCase: true, out _))
            .WithMessage("Channel must be one of: Web, Email, Chat.");
    }
}

public sealed class AssignTicketRequestValidator : AbstractValidator<AssignTicketRequest>
{
    public AssignTicketRequestValidator()
    {
        RuleFor(x => x.AgentId)
            .NotEmpty();

        RuleFor(x => x.Reason)
            .NotEmpty()
            .MinimumLength(3)
            .MaximumLength(200);
    }
}
