using FluentValidation;
using HelpDesk360.Contracts.Sla;
using HelpDesk360.Contracts.Tickets;
using HelpDesk360.Domain.Enums;

namespace HelpDesk360.Application.Validators;

public sealed class AddReplyRequestValidator : AbstractValidator<AddReplyRequest>
{
    public AddReplyRequestValidator()
    {
        RuleFor(x => x.Message)
            .NotEmpty()
            .MinimumLength(1)
            .MaximumLength(8000);
    }
}

public sealed class UpdateTicketStatusRequestValidator : AbstractValidator<UpdateTicketStatusRequest>
{
    public UpdateTicketStatusRequestValidator()
    {
        RuleFor(x => x.Status)
            .NotEmpty()
            .Must(s => Enum.TryParse<TicketStatus>(s, ignoreCase: true, out var parsed)
                && parsed is not TicketStatus.Resolved and not TicketStatus.Reopened)
            .WithMessage("Status must be a valid non-resolve lifecycle status (e.g., InProgress, WaitingForCustomer, Closed).");

        RuleFor(x => x.Reason)
            .MaximumLength(300)
            .When(x => !string.IsNullOrWhiteSpace(x.Reason));
    }
}

public sealed class ReopenTicketRequestValidator : AbstractValidator<ReopenTicketRequest>
{
    public ReopenTicketRequestValidator()
    {
        RuleFor(x => x.Reason)
            .NotEmpty()
            .MinimumLength(3)
            .MaximumLength(300);
    }
}

public sealed class CreateSlaPolicyRequestValidator : AbstractValidator<CreateSlaPolicyRequest>
{
    public CreateSlaPolicyRequestValidator()
    {
        RuleFor(x => x.PriorityId).NotEmpty();
        RuleFor(x => x.FirstResponseMinutes).InclusiveBetween(1, 10080);
        RuleFor(x => x.ResolutionMinutes)
            .InclusiveBetween(1, 43200)
            .GreaterThan(x => x.FirstResponseMinutes)
            .WithMessage("Resolution target must be greater than first response target.");
        RuleFor(x => x.WarningThresholdMinutes)
            .InclusiveBetween(1, 10080)
            .LessThan(x => x.ResolutionMinutes)
            .WithMessage("Warning threshold must be smaller than resolution target.");
    }
}

public sealed class UpdateSlaPolicyRequestValidator : AbstractValidator<UpdateSlaPolicyRequest>
{
    public UpdateSlaPolicyRequestValidator()
    {
        RuleFor(x => x.FirstResponseMinutes).InclusiveBetween(1, 10080);
        RuleFor(x => x.ResolutionMinutes)
            .InclusiveBetween(1, 43200)
            .GreaterThan(x => x.FirstResponseMinutes)
            .WithMessage("Resolution target must be greater than first response target.");
        RuleFor(x => x.WarningThresholdMinutes)
            .InclusiveBetween(1, 10080)
            .LessThan(x => x.ResolutionMinutes)
            .WithMessage("Warning threshold must be smaller than resolution target.");
    }
}
