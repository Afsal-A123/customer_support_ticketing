using FluentValidation;
using HelpDesk360.Contracts.Knowledge;

namespace HelpDesk360.Application.Validators;

public sealed class CreateKnowledgeArticleRequestValidator : AbstractValidator<CreateKnowledgeArticleRequest>
{
    public CreateKnowledgeArticleRequestValidator()
    {
        RuleFor(x => x.Title).NotEmpty().MinimumLength(3).MaximumLength(200);
        RuleFor(x => x.Content).NotEmpty().MinimumLength(20).MaximumLength(32000);
        RuleFor(x => x.Category).NotEmpty().MinimumLength(2).MaximumLength(80);
    }
}

public sealed class UpdateKnowledgeArticleRequestValidator : AbstractValidator<UpdateKnowledgeArticleRequest>
{
    public UpdateKnowledgeArticleRequestValidator()
    {
        RuleFor(x => x.Title).NotEmpty().MinimumLength(3).MaximumLength(200);
        RuleFor(x => x.Content).NotEmpty().MinimumLength(20).MaximumLength(32000);
        RuleFor(x => x.Category).NotEmpty().MinimumLength(2).MaximumLength(80);
    }
}
