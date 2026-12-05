using FluentValidation;
using HelpDesk360.Contracts.Teams;

namespace HelpDesk360.Application.Validators;

public sealed class CreateTeamRequestValidator : AbstractValidator<CreateTeamRequest>
{
    public CreateTeamRequestValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty()
            .MinimumLength(2)
            .MaximumLength(120);
    }
}

public sealed class ProvisionAgentRequestValidator : AbstractValidator<ProvisionAgentRequest>
{
    public ProvisionAgentRequestValidator()
    {
        RuleFor(x => x.Email)
            .NotEmpty()
            .EmailAddress()
            .MaximumLength(256);

        RuleFor(x => x.Password)
            .NotEmpty()
            .MinimumLength(8)
            .MaximumLength(128)
            .Matches("[A-Z]").WithMessage("Password must contain at least one uppercase letter.")
            .Matches("[a-z]").WithMessage("Password must contain at least one lowercase letter.")
            .Matches("[0-9]").WithMessage("Password must contain at least one digit.");

        RuleFor(x => x.DisplayName)
            .NotEmpty()
            .MinimumLength(2)
            .MaximumLength(120);

        RuleFor(x => x.MaxConcurrentTickets)
            .InclusiveBetween(1, 100);
    }
}

public sealed class UpdateAgentRequestValidator : AbstractValidator<UpdateAgentRequest>
{
    public UpdateAgentRequestValidator()
    {
        RuleFor(x => x.MaxConcurrentTickets)
            .InclusiveBetween(1, 100)
            .When(x => x.MaxConcurrentTickets.HasValue);

        RuleFor(x => x)
            .Must(x => x.IsAvailable.HasValue || x.MaxConcurrentTickets.HasValue)
            .WithMessage("At least one field (IsAvailable or MaxConcurrentTickets) must be provided.");
    }
}
