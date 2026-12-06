using System.Text;
using HelpDesk360.Application.Abstractions;
using HelpDesk360.Domain.Services;

namespace HelpDesk360.Infrastructure.AI;

/// <summary>
/// Local grounded response synthesizer used when Azure OpenAI credentials are not configured.
/// Never invents facts beyond retrieved knowledge excerpts.
/// </summary>
public sealed class LocalGroundedAiDraftGenerator : IAiDraftGenerator
{
    public const string PromptVersionId = "v1-grounded-strict";
    public const string ModelId = "local-grounded-synthesizer";

    public Task<AiDraftGenerationResult> GenerateDraftAsync(
        AiDraftGenerationRequest request,
        CancellationToken cancellationToken)
    {
        if (request.RetrievedChunks.Count == 0)
        {
            var fallback =
                $"Hello,\n\nThank you for contacting support regarding ticket {request.TicketNumber}. " +
                "Our approved knowledge base does not contain sufficient documentation to answer this issue automatically. " +
                "[Agent note: please investigate this ticket manually before replying to the customer.]\n\nBest regards,\nHelpDesk360 Support";

            return Task.FromResult(new AiDraftGenerationResult(
                fallback,
                [],
                ModelId,
                PromptVersionId));
        }

        var distinctSources = request.RetrievedChunks
            .GroupBy(c => c.ArticleId)
            .Select(g => g.OrderByDescending(c => c.Score).First())
            .ToList();

        var body = new StringBuilder();
        body.AppendLine($"Hello,");
        body.AppendLine();
        body.AppendLine($"Thank you for reaching out regarding ticket {request.TicketNumber} ({request.SanitizedSubject}).");
        body.AppendLine("Based on our approved support documentation, please review the following guidance:");
        body.AppendLine();

        foreach (var source in distinctSources)
        {
            var safeExcerpt = AiSafetyGuard.SanitizeUntrustedText(source.Content);
            body.AppendLine($"- {source.ArticleTitle}: {safeExcerpt}");
        }

        body.AppendLine();
        body.AppendLine("If this does not resolve the issue, please reply with any additional details so we can assist further.");
        body.AppendLine();
        body.AppendLine("Best regards,");
        body.Append("HelpDesk360 Support");

        var citedIds = distinctSources.Select(s => s.ArticleId).ToList();

        return Task.FromResult(new AiDraftGenerationResult(
            body.ToString(),
            citedIds,
            ModelId,
            PromptVersionId));
    }
}
